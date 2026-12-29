using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Clickra.Core.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Clickra.Core.Tests;

internal static class PdfCompressionSampleCorpus
{
    public sealed record SampleDefinition(string FileName, string Category, string SourceNote);

    public static IReadOnlyList<SampleDefinition> Definitions { get; } = new[]
    {
        new SampleDefinition("01_poster_alpha.pdf", "含透明圖海報", "Synthetic deterministic PDF (200 DPI RGB + 8-bit /SMask + vector text)"),
        new SampleDefinition("02_scanned_doc.pdf", "掃描文件", "Synthetic deterministic 2-page 300 DPI scan-style JPEG"),
        new SampleDefinition("03_photo_album.pdf", "照片為主文件", "Synthetic deterministic JPEG photos (480 DPI + 144 DPI Q96)"),
        new SampleDefinition("04_charts_screenshots.pdf", "截圖與圖表", "Synthetic deterministic 8-color crisp UI chart Flate RGB (360 DPI)"),
        new SampleDefinition("05_text_only.pdf", "純文字文件", "Synthetic deterministic 2-page vector text PDF (0 images)"),
        new SampleDefinition("06_repeated_logo.pdf", "每頁重複標誌", "Synthetic deterministic 5-page PDF with per-page duplicate logo + /SMask"),
        new SampleDefinition("07_same_size_grid.pdf", "同頁多張同尺寸圖片", "Synthetic deterministic 1-page PDF with 4 distinct 400x400 photos"),
    };

    public static IReadOnlyList<string> GenerateAll(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var paths = new List<string>(Definitions.Count);
        foreach (string fileName in Definitions.Select(definition => definition.FileName))
        {
            string path = Path.Combine(outputDirectory, fileName);
            GenerateSample(fileName, path);
            paths.Add(path);
        }
        return paths;
    }

    private static void GenerateSample(string fileName, string path)
    {
        switch (fileName)
        {
            case "01_poster_alpha.pdf": CreatePosterAlpha(path); break;
            case "02_scanned_doc.pdf": CreateScannedDoc(path); break;
            case "03_photo_album.pdf": CreatePhotoAlbum(path); break;
            case "04_charts_screenshots.pdf": CreateChartsScreenshots(path); break;
            case "05_text_only.pdf": CreateTextOnly(path); break;
            case "06_repeated_logo.pdf": CreateRepeatedLogo(path); break;
            case "07_same_size_grid.pdf": CreateSameSizeGrid(path); break;
            default: throw new ArgumentOutOfRangeException(nameof(fileName), fileName, null);
        }
    }

    private static void CreatePosterAlpha(string path)
    {
        using var doc = new PdfDocument();
        var page = AddA4Page(doc);

        var xobjs = new PdfDictionary(doc);
        var sb = new StringBuilder();
        sb.AppendLine("q 0.96 0.97 0.99 rg 0 0 595 842 re f Q");

        for (int i = 0; i < 3; i++)
        {
            int w = 500, h = 500;
            byte[] rgb = CreateNoisyRgbBytes(w, h, seed: 100 + i);
            byte[] mask = CreateGradientAlphaBytes(w, h, seed: 200 + i);

            // Use Fastest compression to mimic unoptimized Flate streams from design tools.
            var smask = AddImageXObject(doc, w, h, PdfKey.DeviceGray, PdfKey.FlateDecode, CompressFlate(mask, CompressionLevel.Fastest));
            var img = AddImageXObject(doc, w, h, PdfKey.DeviceRgb, PdfKey.FlateDecode, CompressFlate(rgb, CompressionLevel.Fastest), smask);
            string name = $"/Im{i + 1}";
            xobjs.Elements.SetReference(name, img);

            double x = 35 + i * 185;
            double y = 420;
            sb.AppendLine($"q 180 0 0 180 {x:F2} {y:F2} cm {name} Do Q");
        }

        page.Resources.Elements[PdfKey.XObject] = xobjs;
        SetUncompressedContent(page, sb.ToString());
        doc.Save(path);
    }

    private static void CreateScannedDoc(string path)
    {
        using var doc = new PdfDocument();
        for (int p = 0; p < 2; p++)
        {
            var page = AddA4Page(doc);

            int w = 1500, h = 2100;
            byte[] rgb = CreateScanPageRgb(w, h, seed: 300 + p);
            byte[] jpeg = EncodeRawRgbToJpeg(w, h, rgb, quality: 92);
            var img = AddImageXObject(doc, w, h, PdfKey.DeviceRgb, PdfKey.DctDecode, jpeg);

            var xobjs = new PdfDictionary(doc);
            xobjs.Elements.SetReference("/Scan", img);
            page.Resources.Elements[PdfKey.XObject] = xobjs;
            SetUncompressedContent(page, "q 360 0 0 504 117 169 cm /Scan Do Q");
        }
        doc.Save(path);
    }

    private static void CreatePhotoAlbum(string path)
    {
        using var doc = new PdfDocument();
        var page = AddA4Page(doc);

        byte[] largeJpeg = EncodeRawRgbToJpeg(1600, 1200, CreateNoisyRgbBytes(1600, 1200, seed: 401), quality: 96);
        byte[] smallJpeg = EncodeRawRgbToJpeg(600, 400, CreateNoisyRgbBytes(600, 400, seed: 402), quality: 96);

        var imLarge = AddImageXObject(doc, 1600, 1200, PdfKey.DeviceRgb, PdfKey.DctDecode, largeJpeg);
        var imSmall = AddImageXObject(doc, 600, 400, PdfKey.DeviceRgb, PdfKey.DctDecode, smallJpeg);

        var xobjs = new PdfDictionary(doc);
        xobjs.Elements.SetReference("/Im1", imLarge);
        xobjs.Elements.SetReference("/Im2", imSmall);
        page.Resources.Elements[PdfKey.XObject] = xobjs;

        SetUncompressedContent(page, "q 240 0 0 180 60 560 cm /Im1 Do Q\nq 300 0 0 200 60 280 cm /Im2 Do Q");
        doc.Save(path);
    }

    private static void CreateChartsScreenshots(string path)
    {
        using var doc = new PdfDocument();
        var page = AddA4Page(doc);

        int w = 1200, h = 800;
        byte[] chart1 = CreateCrispChartRgb(w, h, variant: 0);
        byte[] chart2 = CreateCrispChartRgb(w, h, variant: 1);

        var im1 = AddImageXObject(doc, w, h, PdfKey.DeviceRgb, PdfKey.FlateDecode, CompressFlate(chart1, CompressionLevel.Fastest));
        var im2 = AddImageXObject(doc, w, h, PdfKey.DeviceRgb, PdfKey.FlateDecode, CompressFlate(chart2, CompressionLevel.Fastest));

        var xobjs = new PdfDictionary(doc);
        xobjs.Elements.SetReference("/Ch1", im1);
        xobjs.Elements.SetReference("/Ch2", im2);
        page.Resources.Elements[PdfKey.XObject] = xobjs;

        SetUncompressedContent(page, "q 240 0 0 160 60 580 cm /Ch1 Do Q\nq 240 0 0 160 60 360 cm /Ch2 Do Q");
        doc.Save(path);
    }

    private static void CreateTextOnly(string path)
    {
        using var doc = new PdfDocument();
        var sb = new StringBuilder();
        for (int p = 0; p < 2; p++)
        {
            var page = AddA4Page(doc);
            sb.Clear();
            for (int row = 0; row < 40; row++)
            {
                double y = 780 - row * 18;
                sb.AppendLine($"q 0.2 0.25 0.3 rg 50 {y:F1} {300 + (row % 5) * 35} 6 re f Q");
            }
            SetUncompressedContent(page, sb.ToString());
        }
        doc.Save(path);
    }

    private static void CreateRepeatedLogo(string path)
    {
        using var doc = new PdfDocument();
        byte[] logoRgb = CreateCrispChartRgb(400, 400, variant: 2);
        byte[] logoMask = CreateSolidCircleMask(400, 400);

        for (int p = 0; p < 5; p++)
        {
            var page = AddA4Page(doc);

            var smask = AddImageXObject(doc, 400, 400, PdfKey.DeviceGray, PdfKey.FlateDecode, CompressFlate(logoMask, CompressionLevel.Fastest));
            var logo = AddImageXObject(doc, 400, 400, PdfKey.DeviceRgb, PdfKey.FlateDecode, CompressFlate(logoRgb, CompressionLevel.Fastest), smask);

            var xobjs = new PdfDictionary(doc);
            xobjs.Elements.SetReference("/Logo", logo);
            page.Resources.Elements[PdfKey.XObject] = xobjs;
            SetUncompressedContent(page, $"q 80 0 0 80 40 720 cm /Logo Do Q\nq 0.1 0.1 0.1 rg 40 {660 - p * 10} 200 10 re f Q");
        }
        doc.Save(path);
    }

    private static void CreateSameSizeGrid(string path)
    {
        using var doc = new PdfDocument();
        var page = AddA4Page(doc);

        var xobjs = new PdfDictionary(doc);
        var sb = new StringBuilder();
        for (int i = 0; i < 4; i++)
        {
            byte[] jpg = EncodeRawRgbToJpeg(400, 400, CreateNoisyRgbBytes(400, 400, seed: 700 + i), quality: 95);
            var im = AddImageXObject(doc, 400, 400, PdfKey.DeviceRgb, PdfKey.DctDecode, jpg);
            string name = $"/Tile{i + 1}";
            xobjs.Elements.SetReference(name, im);
            double x = 60 + (i % 2) * 240;
            double y = 520 - (i / 2) * 240;
            sb.AppendLine($"q 96 0 0 96 {x:F1} {y:F1} cm {name} Do Q");
        }
        page.Resources.Elements[PdfKey.XObject] = xobjs;
        SetUncompressedContent(page, sb.ToString());
        doc.Save(path);
    }

    private static PdfPage AddA4Page(PdfDocument doc)
    {
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(595);
        page.Height = XUnit.FromPoint(842);
        return page;
    }

    /// <summary>Adds an 8-bit image whose bytes are already encoded with <paramref name="filter"/>.</summary>
    internal static PdfDictionary AddImageXObject(
        PdfDocument doc, int w, int h, string colorSpace, string filter, byte[] encoded, PdfDictionary? smask = null)
    {
        var dict = new PdfDictionary(doc);
        dict.Elements.SetName(PdfKey.Type, PdfKey.XObject);
        dict.Elements.SetName(PdfKey.Subtype, PdfKey.Image);
        dict.Elements.SetInteger(PdfKey.Width, w);
        dict.Elements.SetInteger(PdfKey.Height, h);
        dict.Elements.SetName(PdfKey.ColorSpace, colorSpace);
        dict.Elements.SetInteger(PdfKey.BitsPerComponent, 8);
        dict.Elements.SetName(PdfKey.Filter, filter);
        if (smask != null)
            dict.Elements.SetReference(PdfKey.SMask, smask);
        dict.CreateStream(encoded);
        doc.Internals.AddObject(dict);
        return dict;
    }

    private static void SetUncompressedContent(PdfPage page, string contentText)
    {
        var content = page.Contents.AppendContent();
        byte[] bytes = Encoding.ASCII.GetBytes(contentText);
        if (content.Stream == null)
            content.CreateStream(bytes);
        else
            content.Stream.Value = bytes;
        content.Elements.Remove(PdfKey.Filter);
    }

    private static byte[] CompressFlate(byte[] raw, CompressionLevel level)
    {
        using var ms = new MemoryStream();
        using (var zlib = new ZLibStream(ms, level, leaveOpen: true))
            zlib.Write(raw, 0, raw.Length);
        return ms.ToArray();
    }

    private static byte[] EncodeRawRgbToJpeg(int width, int height, byte[] rgb, int quality)
    {
        // Build an uncompressed 24-bit BMP in memory, load via IBitmapService, and save as JPEG.
        int rowStride = (width * 3 + 3) & ~3;
        int pixelBytes = rowStride * height;
        byte[] bmp = new byte[54 + pixelBytes];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
        BitConverter.GetBytes(54).CopyTo(bmp, 10);
        BitConverter.GetBytes(40).CopyTo(bmp, 14);
        BitConverter.GetBytes(width).CopyTo(bmp, 18);
        BitConverter.GetBytes(-height).CopyTo(bmp, 22); // top-down
        BitConverter.GetBytes((short)1).CopyTo(bmp, 26);
        BitConverter.GetBytes((short)24).CopyTo(bmp, 28);

        for (int y = 0; y < height; y++)
        {
            int dstRow = 54 + y * rowStride;
            int srcRow = y * width * 3;
            for (int x = 0; x < width; x++)
            {
                bmp[dstRow + x * 3 + 0] = rgb[srcRow + x * 3 + 2]; // B
                bmp[dstRow + x * 3 + 1] = rgb[srcRow + x * 3 + 1]; // G
                bmp[dstRow + x * 3 + 2] = rgb[srcRow + x * 3 + 0]; // R
            }
        }

        IBitmapService svc = BitmapServiceProvider.Current;
        using var img = svc.LoadFromBytes(bmp);
        using var ms = new MemoryStream();
        svc.SaveToStream(img, ms, ClickraImageFormat.Jpeg, quality);
        return ms.ToArray();
    }

    private static (int Value, uint NextState) NextJitter(uint state, int minInclusive, int maxInclusive)
    {
        uint s1 = state ^ (state << 13);
        uint s2 = s1 ^ (s1 >> 17);
        uint s3 = s2 ^ (s2 << 5);
        uint span = (uint)(maxInclusive - minInclusive + 1);
        return (minInclusive + (int)(s3 % span), s3);
    }

    private static byte[] CreateNoisyRgbBytes(int width, int height, int seed)
    {
        uint rng = (uint)(seed == 0 ? 1 : seed);
        byte[] buf = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int idx = (y * width + x) * 3;
                int baseR = (x * 255) / Math.Max(1, width) ^ ((y >> 4) * 19);
                int baseG = (y * 255) / Math.Max(1, height);
                int baseB = ((x + y) * 127) / Math.Max(1, width);
                (int jr, rng) = NextJitter(rng, -22, 22);
                (int jg, rng) = NextJitter(rng, -22, 22);
                (int jb, rng) = NextJitter(rng, -22, 22);
                buf[idx] = (byte)Math.Clamp((baseR & 0xFF) + jr, 0, 255);
                buf[idx + 1] = (byte)Math.Clamp(baseG + jg, 0, 255);
                buf[idx + 2] = (byte)Math.Clamp((baseB & 0xFF) + jb, 0, 255);
            }
        }
        return buf;
    }

    private static byte[] CreateGradientAlphaBytes(int width, int height, int seed)
    {
        uint rng = (uint)(seed == 0 ? 1 : seed);
        byte[] buf = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double dx = (x - width / 2.0) / (width / 2.0);
                double dy = (y - height / 2.0) / (height / 2.0);
                double dist = Math.Sqrt(dx * dx + dy * dy);
                (int ja, rng) = NextJitter(rng, -6, 6);
                int alpha = (int)Math.Clamp((1.15 - dist) * 240 + ja, 0, 255);
                buf[y * width + x] = (byte)alpha;
            }
        }
        return buf;
    }

    private static byte[] CreateScanPageRgb(int width, int height, int seed)
    {
        uint rng = (uint)(seed == 0 ? 1 : seed);
        byte[] buf = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        {
            bool textBand = (y % 48) >= 18 && (y % 48) <= 28 && y > 120 && y < height - 120;
            for (int x = 0; x < width; x++)
            {
                int idx = (y * width + x) * 3;
                bool ink = textBand && x > 140 && x < width - 140 && ((x / 12 + y / 4) % 5 != 0);
                (int jv, rng) = NextJitter(rng, ink ? -10 : -8, ink ? 10 : 8);
                int v = (ink ? 35 : 242) + jv;
                byte c = (byte)Math.Clamp(v, 0, 255);
                buf[idx] = c;
                buf[idx + 1] = c;
                buf[idx + 2] = (byte)Math.Clamp(c - 4, 0, 255);
            }
        }
        return buf;
    }

    private static byte[] CreateCrispChartRgb(int width, int height, int variant)
    {
        byte[] buf = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int idx = (y * width + x) * 3;
                (byte r, byte g, byte b) = CrispChartPixel(x, y, width, height, variant);
                buf[idx] = r;
                buf[idx + 1] = g;
                buf[idx + 2] = b;
            }
        }
        return buf;
    }

    private static (byte R, byte G, byte B) CrispChartPixel(int x, int y, int width, int height, int variant)
    {
        bool insidePlot = x > 100 && x < width - 100 && y > 100 && y < height - 100;
        int bar = (x - 100) / 140;
        if (insidePlot && (x - 100) % 140 < 90 && y > height - 120 - ((bar + variant + 1) * 90 % 500))
        {
            return (bar % 3) switch
            {
                0 => (0, 120, 212),
                1 => (16, 124, 65),
                _ => (216, 59, 1),
            };
        }
        return x % 80 == 0 || y % 80 == 0 ? ((byte)210, (byte)216, (byte)224) : ((byte)250, (byte)250, (byte)252);
    }

    private static byte[] CreateSolidCircleMask(int width, int height)
    {
        byte[] buf = new byte[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double dx = (x - width / 2.0) / (width / 2.0);
                double dy = (y - height / 2.0) / (height / 2.0);
                buf[y * width + x] = (dx * dx + dy * dy <= 0.85) ? (byte)255 : (byte)0;
            }
        }
        return buf;
    }
}
