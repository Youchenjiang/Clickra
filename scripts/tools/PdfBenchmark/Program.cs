using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Clickra.Core.Modules.Pdf.Compression.Processing;
using Clickra.Core.Rendering;
using Clickra.Core.Tests;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: PdfBenchmark <output-dir>");
    return 2;
}

string outDir = args[0];
string samplesDir = Path.Combine(outDir, "samples");
string outputsDir = Path.Combine(outDir, "outputs");
Directory.CreateDirectory(samplesDir);
Directory.CreateDirectory(outputsDir);

IReadOnlyList<string> samplePaths = PdfCompressionSampleCorpus.GenerateAll(samplesDir);
var engine = new NativePdfCompressionEngine();
string[] levels = ["small", "balanced", "high"];
IBitmapService bitmapService = BitmapServiceProvider.Current;

var report = new StringBuilder();
report.AppendLine($"=== Cross-Platform PDF Compression Benchmark ({Environment.OSVersion.Platform}, {bitmapService.GetType().Name}) ===");

foreach (string inputPath in samplePaths)
{
    string name = Path.GetFileName(inputPath);
    long inBytes = new FileInfo(inputPath).Length;
    List<DecodedImageInfo> beforeImages = ExtractMainImages(inputPath, bitmapService);

    report.AppendLine();
    report.AppendLine($"[{name}] input={inBytes:N0} B images={beforeImages.Count}");

    try
    {
        foreach (string level in levels)
        {
            string outPath = Path.Combine(outputsDir, $"{Path.GetFileNameWithoutExtension(name)}_{level}.pdf");
            engine.Compress(inputPath, outPath, new Dictionary<string, object> { { "level", level } }, null, CancellationToken.None);
            long outBytes = new FileInfo(outPath).Length;
            double shrinkPct = inBytes > 0 ? (inBytes - outBytes) * 100.0 / inBytes : 0;

            List<DecodedImageInfo> afterImages = ExtractMainImages(outPath, bitmapService);
            (double psnr, double ssim) = CompareImageSets(beforeImages, afterImages, bitmapService);
            string psnrText = beforeImages.Count == 0
                ? "N/A"
                : double.IsPositiveInfinity(psnr) ? "INF" : $"{psnr:F2}dB";
            string ssimText = beforeImages.Count == 0 ? "N/A" : $"{ssim:F4}";

            report.AppendLine($"  {level,-8}: {outBytes,10:N0} B ({shrinkPct,6:F2}%), ImgPSNR={psnrText}, ImgSSIM={ssimText}");
        }
    }
    finally
    {
        foreach (var img in beforeImages)
            img.Image.Dispose();
    }
}

string reportPath = Path.Combine(outDir, "baseline_report.txt");
File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8);
Console.WriteLine(report.ToString());
return 0;

static List<DecodedImageInfo> ExtractMainImages(string pdfPath, IBitmapService bitmapService)
{
    var list = new List<DecodedImageInfo>();
    using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
    var smaskIds = new HashSet<PdfObjectID>();
    foreach (PdfObject obj in doc.Internals.GetAllObjects())
    {
        if (obj is PdfDictionary d && d.Elements.GetName("/Subtype") == "/Image"
            && d.Elements["/SMask"] is PdfReference smRef)
        {
            smaskIds.Add(smRef.ObjectID);
        }
    }

    foreach (PdfPage page in doc.Pages)
    {
        PdfDictionary? xobjects = page.Resources?.Elements.GetDictionary("/XObject");
        if (xobjects == null)
            continue;
        foreach (string key in xobjects.Elements.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            if (xobjects.Elements[key] is not PdfReference xRef || xRef.Value is not PdfDictionary dict)
                continue;
            if (smaskIds.Contains(xRef.ObjectID) || dict.Elements.GetName("/Subtype") != "/Image")
                continue;
            if (TryDecodeImage(dict, bitmapService, out IBitmapImage? decoded, out int channels) && decoded != null)
                list.Add(new DecodedImageInfo(decoded, channels));
        }
    }
    return list;
}

static bool TryDecodeImage(PdfDictionary dict, IBitmapService bitmapService, out IBitmapImage? decoded, out int channels)
{
    decoded = null;
    channels = 0;
    if (dict.Stream?.Value == null)
        return false;

    int w = dict.Elements.GetInteger("/Width");
    int h = dict.Elements.GetInteger("/Height");
    int bpc = dict.Elements.GetInteger("/BitsPerComponent");
    if (w <= 0 || h <= 0 || bpc != 8)
        return false;

    channels = ResolveChannels(dict.Elements["/ColorSpace"]);
    if (channels is not (1 or 3))
        return false;

    string? filter = DescribeSingleFilter(dict.Elements["/Filter"]);
    if (filter == "/DCTDecode" || filter == "/DCT")
    {
        try
        {
            decoded = bitmapService.LoadFromBytes(dict.Stream.Value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    if (filter is null or "/FlateDecode" or "/Fl")
    {
        try
        {
            byte[] raw = filter == null ? dict.Stream.Value : dict.Stream.UnfilteredValue;
            decoded = bitmapService.LoadFromRawPixels(w, h, channels, raw);
            return true;
        }
        catch
        {
            return false;
        }
    }

    return false;
}

static int ResolveChannels(PdfItem? colorSpace)
{
    if (colorSpace is PdfReference csRef)
        colorSpace = csRef.Value;
    if (colorSpace is PdfName name)
    {
        return name.Value switch
        {
            "/DeviceGray" => 1,
            "/DeviceRGB" => 3,
            "/DeviceCMYK" => 4,
            _ => 0,
        };
    }
    if (colorSpace is PdfArray arr && arr.Elements.Count > 0 && arr.Elements[0] is PdfName first)
    {
        return first.Value switch
        {
            "/CalGray" or "/Indexed" => 1,
            "/CalRGB" => 3,
            "/ICCBased" when arr.Elements.Count > 1 && (arr.Elements[1] is PdfReference r ? r.Value : arr.Elements[1]) is PdfDictionary d => d.Elements.GetInteger("/N"),
            _ => 0,
        };
    }
    return 0;
}

static string? DescribeSingleFilter(PdfItem? item)
{
    if (item is PdfName n) return n.Value;
    if (item is PdfArray arr && arr.Elements.Count == 1 && arr.Elements[0] is PdfName single)
        return single.Value;
    return null;
}

static (double Psnr, double Ssim) CompareImageSets(
    List<DecodedImageInfo> before,
    List<DecodedImageInfo> after,
    IBitmapService bitmapService)
{
    try
    {
        int count = Math.Min(before.Count, after.Count);
        if (count == 0)
            return (double.PositiveInfinity, 1.0);

        double sumSq = 0, sumX = 0, sumY = 0, sumX2 = 0, sumY2 = 0, sumXY = 0;
        long totalSamples = 0;
        for (int idx = 0; idx < count; idx++)
        {
            DecodedImageInfo b = before[idx];
            DecodedImageInfo a = after[idx];
            int channels = b.Channels;
            using IBitmapImage? resizedBefore = (b.Image.Width != a.Image.Width || b.Image.Height != a.Image.Height)
                ? bitmapService.ResizeHighQuality(b.Image, a.Image.Width, a.Image.Height)
                : null;
            byte[] refPx = bitmapService.EncodeRawPixels(resizedBefore ?? b.Image, channels);
            byte[] testPx = bitmapService.EncodeRawPixels(a.Image, channels);
            int len = Math.Min(refPx.Length, testPx.Length);
            for (int i = 0; i < len; i++)
            {
                double x = refPx[i];
                double y = testPx[i];
                double d = x - y;
                sumSq += d * d;
                sumX += x; sumY += y;
                sumX2 += x * x; sumY2 += y * y; sumXY += x * y;
            }
            totalSamples += len;
        }

        if (totalSamples == 0)
            return (double.PositiveInfinity, 1.0);

        double mse = sumSq / totalSamples;
        double psnr = mse > 0 ? 10.0 * Math.Log10((255.0 * 255.0) / mse) : double.PositiveInfinity;
        double n = totalSamples;
        double muX = sumX / n, muY = sumY / n;
        double varX = Math.Max(0, sumX2 / n - muX * muX);
        double varY = Math.Max(0, sumY2 / n - muY * muY);
        double covXY = sumXY / n - muX * muY;
        const double c1 = 6.5025;
        const double c2 = 58.5225;
        double den = (muX * muX + muY * muY + c1) * (varX + varY + c2);
        double ssim = den > 0 ? ((2 * muX * muY + c1) * (2 * covXY + c2)) / den : 1.0;
        return (psnr, ssim);
    }
    finally
    {
        foreach (var img in after)
            img.Image.Dispose();
    }
}

internal sealed record DecodedImageInfo(IBitmapImage Image, int Channels);
