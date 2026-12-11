using System.Globalization;
using System.IO;
using Clickra.Core.Rendering;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace Clickra.Core.Tests;

internal static class JpegEncoderComparison
{
    public static int Run()
    {
        Console.WriteLine("=== SkiaSharp JPEG Encoder Options Inspection ===");
        var downsampleType = typeof(SKJpegEncoderOptions).Assembly.GetType("SkiaSharp.SKJpegEncoderDownsample");
        Console.WriteLine($"SKJpegEncoderDownsample: {downsampleType?.FullName ?? "(none)"}");
        if (downsampleType is not null)
            Console.WriteLine($"  Values: {string.Join(", ", Enum.GetNames(downsampleType))}");

        var testImages = BuildTestImages();
        var skia = SkiaBitmapService.Instance;
#if WINDOWS
        var win = WindowsBitmapService.Instance;
#endif

        foreach (var (name, width, height, channels, rawPixels) in testImages)
        {
            Console.WriteLine();
            Console.WriteLine($"--- Image: {name} ({width}x{height}, ch={channels}, raw={rawPixels.Length:N0} B) ---");
            foreach (int q in new[] { 82, 92 })
            {
#if WINDOWS
                ReportEncoder("WIC", win, width, height, channels, rawPixels, q, null);
#endif
                ReportEncoder("Skia-default", skia, width, height, channels, rawPixels, q, null);
                if (channels == 3)
                {
                    ReportEncoder("Skia-4:4:4", skia, width, height, channels, rawPixels, q, SKJpegEncoderDownsample.Downsample444);
                    ReportEncoder("Skia-4:2:2", skia, width, height, channels, rawPixels, q, SKJpegEncoderDownsample.Downsample422);
                    ReportEncoder("Skia-4:2:0", skia, width, height, channels, rawPixels, q, SKJpegEncoderDownsample.Downsample420);
                }
            }
        }
        return 0;
    }

    private static void ReportEncoder(
        string label,
        IBitmapService service,
        int width,
        int height,
        int channels,
        byte[] rawPixels,
        int quality,
        SKJpegEncoderDownsample? skiaDownsample)
    {
        try
        {
            using IBitmapImage img = service.LoadFromRawPixels(width, height, channels, rawPixels);
            byte[] jpg = skiaDownsample.HasValue
                ? EncodeSkiaWithDownsample(rawPixels, width, height, quality, skiaDownsample.Value)
                : service.EncodeJpeg(img, channels, quality);

            using IBitmapImage decoded = service.LoadFromBytes(jpg);
            byte[] testPixels = service.EncodeRawPixels(decoded, channels);
            ComputeMetrics(rawPixels, testPixels, out double psnr, out double ssim);
            string subsampling = DescribeJpegSubsampling(jpg);
            bool passes = psnr >= 30.0 && ssim >= 0.985;
            Console.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "  q={0} {1,-13}: size={2,9:N0} B  sub={3,-5}  PSNR={4,6:F2} dB  SSIM={5,7:F4}  floor={6}",
                quality, label, jpg.Length, subsampling, psnr, ssim, passes ? "PASS" : "FAIL"));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  q={quality} {label,-13}: ERROR {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static byte[] EncodeSkiaWithDownsample(byte[] rgb, int width, int height, int quality, SKJpegEncoderDownsample downsample)
    {
        using var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        IntPtr dst = bmp.GetPixels();
        byte[] row = new byte[width * 4];
        for (int y = 0; y < height; y++)
        {
            int srcRow = y * width * 3;
            for (int x = 0; x < width; x++)
            {
                int s = srcRow + x * 3;
                int d = x * 4;
                row[d] = rgb[s + 2];
                row[d + 1] = rgb[s + 1];
                row[d + 2] = rgb[s];
                row[d + 3] = 255;
            }
            System.Runtime.InteropServices.Marshal.Copy(row, 0, IntPtr.Add(dst, y * bmp.RowBytes), row.Length);
        }
        using var pixmap = bmp.PeekPixels();
        using var ms = new MemoryStream();
        using var wstream = new SKManagedWStream(ms);
        var opts = new SKJpegEncoderOptions(quality, downsample, SKJpegEncoderAlphaOption.Ignore);
        if (!pixmap.Encode(wstream, opts))
            throw new InvalidOperationException("SKPixmap.Encode(SKJpegEncoderOptions) failed.");
        return ms.ToArray();
    }

    private static List<(string Name, int Width, int Height, int Channels, byte[] Raw)> BuildTestImages()
    {
        var list = new List<(string, int, int, int, byte[])>();
        foreach (int amp in new[] { 18, 8, 2 })
        {
            list.Add(($"synthetic_2000x2000_noise_{amp}_clamped", 2000, 2000, 3, GenerateSyntheticGradient(2000, 2000, amp)));
        }

        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        string wordPdf = Path.Combine(repoRoot, "tmp", "pdf-public-samples", "real_02_word_report.pdf");
        if (File.Exists(wordPdf))
        {
            var photo = ExtractLargestImage(wordPdf, preferColor: true);
            if (photo is not null)
                list.Add(("real_02_photo", photo.Value.Width, photo.Value.Height, photo.Value.Channels, photo.Value.Raw));
        }

        string scannedPdf = Path.Combine(repoRoot, "tmp", "pdf-public-samples", "real_03_scanned.pdf");
        if (File.Exists(scannedPdf))
        {
            var scan = ExtractLargestImage(scannedPdf, preferColor: false);
            if (scan is not null)
                list.Add(("real_03_scanned_page", scan.Value.Width, scan.Value.Height, scan.Value.Channels, scan.Value.Raw));
        }
        return list;
    }

    private static byte[] GenerateSyntheticGradient(int width, int height, int noiseAmp)
    {
        var rng = new Random(42);
        byte[] rgb = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int idx = (y * width + x) * 3;
                rgb[idx] = (byte)Math.Clamp((x * 255 / width) + rng.Next(-noiseAmp, noiseAmp + 1), 0, 255);
                rgb[idx + 1] = (byte)Math.Clamp((y * 255 / height) + rng.Next(-noiseAmp, noiseAmp + 1), 0, 255);
                rgb[idx + 2] = (byte)Math.Clamp(((x + y) * 127 / width) + rng.Next(-noiseAmp, noiseAmp + 1), 0, 255);
            }
        }
        return rgb;
    }

    private static (int Width, int Height, int Channels, byte[] Raw)? ExtractLargestImage(string pdfPath, bool preferColor)
    {
        using PdfDocument doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
        var skia = SkiaBitmapService.Instance;
        (int Width, int Height, int Channels, byte[] Raw)? best = null;
        int bestPixels = 0;

        foreach (PdfItem item in doc.Internals.GetAllObjects())
        {
            if (item is not PdfDictionary dict || dict.Stream?.Value is null)
                continue;
            if (dict.Elements.GetName("/Subtype") != "/Image")
                continue;
            int w = dict.Elements.GetInteger("/Width");
            int h = dict.Elements.GetInteger("/Height");
            if (w * h <= bestPixels)
                continue;
            string? filter = dict.Elements.GetName("/Filter");
            if (filter != "/DCTDecode")
                continue;
            try
            {
                using IBitmapImage bmp = skia.LoadFromBytes(dict.Stream.Value);
                int ch = dict.Elements["/ColorSpace"] is PdfName csName && csName.Value == "/DeviceGray" ? 1 : 3;
                if (preferColor && ch != 3)
                    continue;
                byte[] raw = skia.EncodeRawPixels(bmp, ch);
                best = (bmp.Width, bmp.Height, ch, raw);
                bestPixels = w * h;
            }
            catch
            {
                // Skip non-decodable test streams
            }
        }
        return best;
    }

    private static void ComputeMetrics(byte[] refPixels, byte[] testPixels, out double psnr, out double ssim)
    {
        double sumSq = 0, sumX = 0, sumY = 0, sumX2 = 0, sumY2 = 0, sumXY = 0;
        for (int i = 0; i < refPixels.Length; i++)
        {
            double x = refPixels[i];
            double y = testPixels[i];
            double d = x - y;
            sumSq += d * d;
            sumX += x; sumY += y;
            sumX2 += x * x; sumY2 += y * y; sumXY += x * y;
        }
        double mse = sumSq / refPixels.Length;
        psnr = mse > 0 ? 10.0 * Math.Log10((255.0 * 255.0) / mse) : double.PositiveInfinity;
        double n = refPixels.Length;
        double muX = sumX / n, muY = sumY / n;
        double varX = Math.Max(0, sumX2 / n - muX * muX);
        double varY = Math.Max(0, sumY2 / n - muY * muY);
        double covXY = sumXY / n - muX * muY;
        const double c1 = 6.5025;
        const double c2 = 58.5225;
        double den = (muX * muX + muY * muY + c1) * (varX + varY + c2);
        ssim = den > 0 ? ((2 * muX * muY + c1) * (2 * covXY + c2)) / den : 1.0;
    }

    private static string DescribeJpegSubsampling(byte[] jpg)
    {
        int i = 2;
        while (i < jpg.Length - 1)
        {
            if (jpg[i] != 0xFF) { i++; continue; }
            byte marker = jpg[i + 1];
            if (marker is 0xC0 or 0xC1 or 0xC2 && i + 10 < jpg.Length)
            {
                int comps = jpg[i + 9];
                if (comps == 1) return "Gray";
                if (comps == 3 && i + 18 < jpg.Length)
                {
                    byte ySamp = jpg[i + 11];
                    int h = (ySamp >> 4) & 0xF;
                    int v = ySamp & 0xF;
                    return (h, v) switch
                    {
                        (2, 2) => "4:2:0",
                        (2, 1) => "4:2:2",
                        (1, 1) => "4:4:4",
                        _ => $"{h}:{v}"
                    };
                }
            }
            if (marker is 0xD8 or 0xD9 or 0x00) { i += 2; continue; }
            if (i + 3 >= jpg.Length) break;
            int segLen = (jpg[i + 2] << 8) | jpg[i + 3];
            if (segLen < 2) break;
            i += 2 + segLen;
        }
        return "?";
    }
}
