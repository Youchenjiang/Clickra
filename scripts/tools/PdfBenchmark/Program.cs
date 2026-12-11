using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Modules.Pdf.Compression.Processing;
using Clickra.Core.Rendering;
using Clickra.Core.Tests;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace Clickra.Tools.PdfBenchmark;

internal sealed record DecodedImageInfo(IBitmapImage Image, int Channels);

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            await Console.Error.WriteLineAsync("Usage: PdfBenchmark <output-dir> [--extra-dir <dir>]").ConfigureAwait(false);
            return 2;
        }

        string outDir = args[0];
        string? extraDir = ParseArgValue(args, "--extra-dir");
        string samplesDir = Path.Combine(outDir, "samples");
        string outputsDir = Path.Combine(outDir, "outputs");
        Directory.CreateDirectory(samplesDir);
        Directory.CreateDirectory(outputsDir);

        List<string> samplePaths = CollectTargets(samplesDir, extraDir);
        var engine = new NativePdfCompressionEngine();
        string[] levels = ["small", "balanced", "high"];
        IBitmapService bitmapService = BitmapServiceProvider.Current;

        var report = new StringBuilder();
        report.AppendLine($"=== Cross-Platform PDF Compression Benchmark ({Environment.OSVersion.Platform}, {bitmapService.GetType().Name}) ===");

        foreach (string inputPath in samplePaths)
        {
            BenchmarkSample(inputPath, outputsDir, engine, levels, bitmapService, report);
        }

        string reportPath = Path.Combine(outDir, "baseline_report.txt");
        string text = report.ToString();
        await File.WriteAllTextAsync(reportPath, text, Encoding.UTF8).ConfigureAwait(false);
        await Console.Out.WriteLineAsync(text).ConfigureAwait(false);
        return 0;
    }

    private static string? ParseArgValue(string[] args, string flag)
    {
        int idx = Array.IndexOf(args, flag);
        return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : null;
    }

    private static List<string> CollectTargets(string samplesDir, string? extraDir)
    {
        if (!string.IsNullOrWhiteSpace(extraDir) && Directory.Exists(extraDir))
        {
            return Directory.GetFiles(extraDir, "*.pdf")
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        return PdfCompressionSampleCorpus.GenerateAll(samplesDir).ToList();
    }

    private static void BenchmarkSample(
        string inputPath,
        string outputsDir,
        NativePdfCompressionEngine engine,
        string[] levels,
        IBitmapService bitmapService,
        StringBuilder report)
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
                string psnrText = FormatPsnr(beforeImages.Count, psnr);
                string ssimText = FormatSsim(beforeImages.Count, ssim);

                report.AppendLine($"  {level,-8}: {outBytes,10:N0} B ({shrinkPct,6:F2}%), ImgPSNR={psnrText}, ImgSSIM={ssimText}");
            }
        }
        finally
        {
            foreach (DecodedImageInfo img in beforeImages)
                img.Image.Dispose();
        }
    }

    private static string FormatPsnr(int imageCount, double psnr)
    {
        if (imageCount == 0)
            return "N/A";
        return double.IsPositiveInfinity(psnr) ? "INF" : $"{psnr:F2}dB";
    }

    private static string FormatSsim(int imageCount, double ssim)
        => imageCount == 0 ? "N/A" : $"{ssim:F4}";

    private static List<DecodedImageInfo> ExtractMainImages(string pdfPath, IBitmapService bitmapService)
    {
        var list = new List<DecodedImageInfo>();
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
        HashSet<PdfObjectID> smaskIds = CollectSMaskIds(doc);

        foreach (PdfPage page in doc.Pages)
            ExtractPageImages(page, smaskIds, bitmapService, list);
        return list;
    }

    private static void ExtractPageImages(
        PdfPage page,
        HashSet<PdfObjectID> smaskIds,
        IBitmapService bitmapService,
        List<DecodedImageInfo> list)
    {
        PdfDictionary? xobjects = page.Resources?.Elements.GetDictionary("/XObject");
        if (xobjects == null)
            return;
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

    private static HashSet<PdfObjectID> CollectSMaskIds(PdfDocument doc)
    {
        var smaskIds = new HashSet<PdfObjectID>();
        foreach (PdfObject obj in doc.Internals.GetAllObjects())
        {
            if (obj is PdfDictionary d && d.Elements.GetName("/Subtype") == "/Image"
                && d.Elements["/SMask"] is PdfReference smRef)
            {
                smaskIds.Add(smRef.ObjectID);
            }
        }
        return smaskIds;
    }

    private static bool TryDecodeImage(PdfDictionary dict, IBitmapService bitmapService, out IBitmapImage? decoded, out int channels)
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
        if (filter is "/DCTDecode" or "/DCT")
            return TryLoadJpeg(dict.Stream.Value, bitmapService, out decoded);
        if (filter is null or "/FlateDecode" or "/Fl")
            return TryLoadFlate(dict, filter, w, h, channels, bitmapService, out decoded);

        return false;
    }

    private static bool TryLoadJpeg(byte[] data, IBitmapService bitmapService, out IBitmapImage? decoded)
    {
        try
        {
            decoded = bitmapService.LoadFromBytes(data);
            return true;
        }
        catch
        {
            decoded = null;
            return false;
        }
    }

    private static bool TryLoadFlate(
        PdfDictionary dict,
        string? filter,
        int w,
        int h,
        int channels,
        IBitmapService bitmapService,
        out IBitmapImage? decoded)
    {
        try
        {
            PdfDictionary.PdfStream? stream = dict.Stream;
            if (stream == null)
            {
                decoded = null;
                return false;
            }
            byte[] raw = filter == null ? stream.Value : stream.UnfilteredValue;
            decoded = bitmapService.LoadFromRawPixels(w, h, channels, raw);
            return true;
        }
        catch
        {
            decoded = null;
            return false;
        }
    }

    private static int ResolveChannels(PdfItem? colorSpace)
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
                "/ICCBased" when arr.Elements.Count > 1
                    && (arr.Elements[1] is PdfReference r ? r.Value : arr.Elements[1]) is PdfDictionary d => d.Elements.GetInteger("/N"),
                _ => 0,
            };
        }
        return 0;
    }

    private static string? DescribeSingleFilter(PdfItem? item)
    {
        if (item is PdfName n) return n.Value;
        if (item is PdfArray arr && arr.Elements.Count == 1 && arr.Elements[0] is PdfName single)
            return single.Value;
        return null;
    }

    private static (double Psnr, double Ssim) CompareImageSets(
        List<DecodedImageInfo> before,
        List<DecodedImageInfo> after,
        IBitmapService bitmapService)
    {
        try
        {
            int count = Math.Min(before.Count, after.Count);
            if (count == 0)
                return (double.PositiveInfinity, 1.0);

            var acc = new QualityAccumulator();
            for (int idx = 0; idx < count; idx++)
                AccumulatePair(before[idx], after[idx], bitmapService, acc);

            return acc.ComputeMetrics();
        }
        finally
        {
            foreach (DecodedImageInfo img in after)
                img.Image.Dispose();
        }
    }

    private sealed class QualityAccumulator
    {
        public double SumSq, SumX, SumY, SumX2, SumY2, SumXY;
        public long TotalSamples;

        public (double Psnr, double Ssim) ComputeMetrics()
        {
            if (TotalSamples == 0)
                return (double.PositiveInfinity, 1.0);

            double mse = SumSq / TotalSamples;
            double psnr = mse > 0 ? 10.0 * Math.Log10((255.0 * 255.0) / mse) : double.PositiveInfinity;
            double n = TotalSamples;
            double muX = SumX / n, muY = SumY / n;
            double varX = Math.Max(0, SumX2 / n - muX * muX);
            double varY = Math.Max(0, SumY2 / n - muY * muY);
            double covXY = SumXY / n - muX * muY;
            const double c1 = 6.5025;
            const double c2 = 58.5225;
            double den = (muX * muX + muY * muY + c1) * (varX + varY + c2);
            double ssim = den > 0 ? ((2 * muX * muY + c1) * (2 * covXY + c2)) / den : 1.0;
            return (psnr, ssim);
        }
    }

    private static void AccumulatePair(
        DecodedImageInfo b,
        DecodedImageInfo a,
        IBitmapService bitmapService,
        QualityAccumulator acc)
    {
        int channels = b.Channels;
        byte[] refPx = bitmapService.EncodeRawPixels(b.Image, channels);
        byte[] afterRaw = bitmapService.EncodeRawPixels(a.Image, channels);
        byte[] testPx = (a.Image.Width == b.Image.Width && a.Image.Height == b.Image.Height)
            ? afterRaw
            : ResizeBilinear(afterRaw, a.Image.Width, a.Image.Height, b.Image.Width, b.Image.Height, channels);

        int len = Math.Min(refPx.Length, testPx.Length);
        for (int i = 0; i < len; i++)
        {
            double x = refPx[i];
            double y = testPx[i];
            double d = x - y;
            acc.SumSq += d * d;
            acc.SumX += x; acc.SumY += y;
            acc.SumX2 += x * x; acc.SumY2 += y * y; acc.SumXY += x * y;
        }
        acc.TotalSamples += len;
    }

    private static byte[] ResizeBilinear(byte[] src, int srcW, int srcH, int dstW, int dstH, int channels)
    {
        var dst = new byte[checked(dstW * dstH * channels)];
        double scaleX = srcW > 1 && dstW > 1 ? (double)(srcW - 1) / (dstW - 1) : 0;
        double scaleY = srcH > 1 && dstH > 1 ? (double)(srcH - 1) / (dstH - 1) : 0;

        for (int dy = 0; dy < dstH; dy++)
        {
            double sy = dy * scaleY;
            int y0 = (int)Math.Floor(sy);
            int y1 = Math.Min(srcH - 1, y0 + 1);
            double fy = sy - y0;

            for (int dx = 0; dx < dstW; dx++)
            {
                double sx = dx * scaleX;
                int x0 = (int)Math.Floor(sx);
                int x1 = Math.Min(srcW - 1, x0 + 1);
                double fx = sx - x0;

                int i00 = (y0 * srcW + x0) * channels;
                int i10 = (y0 * srcW + x1) * channels;
                int i01 = (y1 * srcW + x0) * channels;
                int i11 = (y1 * srcW + x1) * channels;
                int dstIdx = (dy * dstW + dx) * channels;

                for (int c = 0; c < channels; c++)
                {
                    double top = src[i00 + c] * (1 - fx) + src[i10 + c] * fx;
                    double bot = src[i01 + c] * (1 - fx) + src[i11 + c] * fx;
                    dst[dstIdx + c] = (byte)Math.Clamp((int)Math.Round(top * (1 - fy) + bot * fy), 0, 255);
                }
            }
        }
        return dst;
    }
}
