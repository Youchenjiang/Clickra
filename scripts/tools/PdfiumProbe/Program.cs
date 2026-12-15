using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Clickra.Core.Rendering;
using Clickra.Core.Tests;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Security;

namespace Clickra.Tools.PdfiumProbe;

internal static partial class Program
{
    private const double ProbeDpi = 150.0;
    private const double PerfDpi = 300.0;
    private static readonly string ProbeSessionToken = Guid.NewGuid().ToString("N")[..16];
    private static readonly string ProbeOwnerToken = Guid.NewGuid().ToString("N")[..16];

    public static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage:");
            Console.Error.WriteLine("  PdfiumProbe render <out-dir>");
            Console.Error.WriteLine("  PdfiumProbe perf <out-dir> [gradient|scan|vector]");
            Console.Error.WriteLine("  PdfiumProbe compare <win-dir> <unix-dir> <out-dir>");
            Console.Error.WriteLine("  PdfiumProbe sizes <out-dir>");
            Console.Error.WriteLine("  PdfiumProbe print-nup <pdf-path> <printer> <pages-per-sheet>");
            Console.Error.WriteLine("  PdfiumProbe print-verify <pdf-path> <expected-pages> <expected-w-pt> <expected-h-pt> [expected-text]");
            Console.Error.WriteLine("  PdfiumProbe print-4up-compare <src-pdf> <cups-4up-pdf> <out-dir>");
            return 2;
        }

        string mode = args[0].ToLowerInvariant();
        return mode switch
        {
            "render" => RunRender(args[1]),
            "perf" => RunPerf(args[1], args.Length >= 3 ? args[2] : "gradient"),
            "compare" when args.Length >= 4 => RunCompare(args[1], args[2], args[3]),
            "sizes" => RunSizes(args[1]),
            "print-nup" when args.Length >= 4 => RunPrintNup(args[1], args[2], int.TryParse(args[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int nup) ? nup : 1),
            "print-verify" when args.Length >= 5 => RunPrintVerify(
                args[1],
                int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cnt) ? cnt : 0,
                double.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double w) ? w : 0.0,
                double.TryParse(args[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double h) ? h : 0.0,
                args.Length >= 6 ? args[5] : null),
            "print-4up-compare" when args.Length >= 4 => RunPrint4UpCompare(args[1], args[2], args[3]),
            _ => 2
        };
    }

    private static int RunSizes(string outDir)
    {
        Directory.CreateDirectory(outDir);
        string inDir = Path.Combine(outDir, "in");
        Directory.CreateDirectory(inDir);

        (string Name, double W, double H)[] specs =
        [
            ("a4_595x842", 595.0, 842.0),
            ("letter_612x792", 612.0, 792.0),
            ("custom_100x100", 100.0, 100.0),
        ];
        int[] dpis = [72, 150, 300];
        string[] formats = ["png", "jpg", "webp"];

        var proc = new Clickra.Core.Modules.Pdf.ToImage.Processing.PdfToImageProcessor();
        var sb = new StringBuilder();
        sb.AppendLine($"=== PdfToImage Size & DPI Probe ({Environment.OSVersion.Platform}, {RuntimeInformation.OSArchitecture}) ===");

        foreach (var (name, w, h) in specs)
        {
            string pdfPath = Path.Combine(inDir, $"{name}.pdf");
            using (var doc = new PdfDocument())
            {
                var p = doc.AddPage();
                p.Width = XUnit.FromPoint(w);
                p.Height = XUnit.FromPoint(h);
                doc.Save(pdfPath);
            }

            foreach (int dpi in dpis)
            {
                foreach (string fmt in formats)
                {
                    string caseDir = Path.Combine(outDir, $"{name}_dpi{dpi}_{fmt}");
                    Directory.CreateDirectory(caseDir);
                    string outFile = Path.Combine(caseDir, $"{name}.{fmt}");
                    proc.Process(
                        [pdfPath],
                        outFile,
                        new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            [Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageOptions.DpiOptionKey] = dpi,
                            [Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageOptions.FormatOptionKey] = fmt,
                            ["language"] = "en-US",
                        });
                    sb.AppendLine($"{name} dpi={dpi} {fmt}: file={outFile}");
                }
            }
        }

        File.WriteAllText(Path.Combine(outDir, "sizes_manifest.txt"), sb.ToString(), Encoding.UTF8);
        Console.WriteLine(sb.ToString());
        return 0;
    }

    private static int RunPrintNup(string pdfPath, string printer, int pagesPerSheet)
    {
        var opts = new Clickra.Core.Modules.Pdf.Print.Application.PrintPdfOptions
        {
            PrinterName = printer,
            PagesPerSheet = pagesPerSheet,
            PageBorder = true,
            PaperSize = "A4",
            Language = "en-US",
        };
        bool ok = Clickra.Core.Modules.Pdf.Print.Processing.PdfPrintProcessor.Print(pdfPath, opts);
        Console.WriteLine($"print-nup({pagesPerSheet}) -> {ok}");
        return ok ? 0 : 1;
    }

    private static int RunPrintVerify(string pdfPath, int expectedPages, double expectedWPt, double expectedHPt, string? expectedText)
    {
        if (!File.Exists(pdfPath))
        {
            Console.Error.WriteLine($"print-verify: missing file '{pdfPath}'");
            return 1;
        }

        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdfPath);
        Console.WriteLine($"print-verify: file={pdfPath} pages={doc.NumberOfPages} (expected={expectedPages})");
        if (doc.NumberOfPages != expectedPages)
        {
            Console.Error.WriteLine($"print-verify: page count mismatch ({doc.NumberOfPages} != {expectedPages})");
            return 1;
        }

        for (int i = 1; i <= doc.NumberOfPages; i++)
        {
            var page = doc.GetPage(i);
            Console.WriteLine($"  page {i}: {page.Width:F2}x{page.Height:F2} pt, textLen={page.Text.Length}");
            if (Math.Abs(page.Width - expectedWPt) > 5.0 || Math.Abs(page.Height - expectedHPt) > 5.0)
            {
                Console.Error.WriteLine($"  page {i} size mismatch: got {page.Width:F2}x{page.Height:F2}, expected {expectedWPt:F2}x{expectedHPt:F2}");
                return 1;
            }
            if (!string.IsNullOrEmpty(expectedText) && !page.Text.Contains(expectedText, StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"  page {i} missing vector text '{expectedText}' (got: '{page.Text}')");
                return 1;
            }
        }

        return 0;
    }

    private static int RunPrint4UpCompare(string srcPdf, string cups4UpPdf, string outDir)
    {
        Directory.CreateDirectory(outDir);
        if (!File.Exists(cups4UpPdf))
        {
            Console.Error.WriteLine($"print-4up-compare: missing CUPS output '{cups4UpPdf}'");
            return 1;
        }

        using (var doc = UglyToad.PdfPig.PdfDocument.Open(cups4UpPdf))
        {
            Console.WriteLine($"print-4up-compare: cups4Up pages={doc.NumberOfPages}");
            if (doc.NumberOfPages != 1)
            {
                Console.Error.WriteLine($"print-4up-compare: expected 1 page, got {doc.NumberOfPages}");
                return 1;
            }

            var p1 = doc.GetPage(1);
            Console.WriteLine($"  page 1: {p1.Width:F2}x{p1.Height:F2} pt, text='{p1.Text.Replace("\n", " ").Replace("\r", " ")}'");
            for (int i = 1; i <= 4; i++)
            {
                if (!p1.Text.Contains($"Page {i}", StringComparison.Ordinal))
                {
                    Console.Error.WriteLine($"  missing vector text 'Page {i}' in 4-up CUPS PDF");
                    return 1;
                }
            }
        }

        using var renderer = CreateRenderer();
        if (!renderer.TryRenderPage(cups4UpPdf, 0, ProbeDpi, null, out var cupsRes, out string? err))
        {
            Console.Error.WriteLine($"print-4up-compare: PDFium render failed: {err}");
            return 1;
        }
        string cupsPng = Path.Combine(outDir, "print-4up-cups.png");
        SaveBgraAsPng(cupsRes.Bgra, cupsRes.Width, cupsRes.Height, cupsPng);
        Console.WriteLine($"  rendered CUPS 4-up -> {cupsPng} ({cupsRes.Width}x{cupsRes.Height})");

        var opts = new Clickra.Core.Modules.Pdf.Print.Application.PrintPdfOptions
        {
            PagesPerSheet = 4,
            PageBorder = true,
            PaperSize = "A4",
            Language = "en-US",
        };
        var pageSizes = Enumerable.Range(1, 4).Select(i => new Clickra.Core.Modules.Pdf.Print.Application.PrintPageSize(i, 595.28f, 841.89f)).ToList();
        var sheets = Clickra.Core.Modules.Pdf.Print.Application.PrintLayoutPlanner.Plan(pageSizes, 595.28f, 841.89f, opts);
        var previewCells = sheets[0].Cells.Select(c => (c.PageNumber, c.Cell, c.Page)).ToList();
        using var previewBmp = Clickra.Core.Modules.Pdf.Print.Application.PrintPreviewQuery.RenderSheetImage(
            new Clickra.Core.Modules.Pdf.Print.Application.PrintPreviewQuery.PrintSheetRenderRequest(
                previewCells,
                595.28f,
                841.89f,
                cupsRes.Width,
                srcPdf,
                Darken: false,
                Grayscale: false,
                PageBorder: true),
            out _);
        string previewPng = Path.Combine(outDir, "print-4up-preview.png");
        if (previewBmp is not null)
        {
            using var fs = File.Create(previewPng);
            BitmapServiceProvider.Current.SaveToStream(previewBmp, fs, ClickraImageFormat.Png);
            Console.WriteLine($"  rendered PrintPreviewQuery 4-up -> {previewPng} ({previewBmp.Width}x{previewBmp.Height})");
        }
        else
        {
            Console.Error.WriteLine("print-4up-compare: PrintPreviewQuery.RenderSheetPreview returned null");
            return 1;
        }

        return 0;
    }

    private static bool RenderSampleAndRecord(IProbeRenderer renderer, string pdfPath, string pngDir, StringBuilder report)
    {
        bool ok = true;
        string name = Path.GetFileNameWithoutExtension(pdfPath);
        string? password = name == "11_encrypted" ? ProbeSessionToken : null;

        if (name == "11_encrypted")
        {
            bool wrongRejected = !renderer.TryRenderPage(pdfPath, 0, ProbeDpi, ProbeSessionToken + "-bad", out _, out string? err);
            report.AppendLine($"[{name}] wrong-password rejected={wrongRejected} ({err})");
            if (!wrongRejected) ok = false;
        }

        var sw = Stopwatch.StartNew();
        if (!renderer.TryRenderPage(pdfPath, 0, ProbeDpi, password, out var renderRes, out string? renderErr))
        {
            report.AppendLine($"[{name}] FAILED: {renderErr}");
            return false;
        }
        sw.Stop();

        string pngPath = Path.Combine(pngDir, $"{name}.png");
        SaveBgraAsPng(renderRes.Bgra, renderRes.Width, renderRes.Height, pngPath);
        report.AppendLine($"[{name}] OK {renderRes.Width}x{renderRes.Height} ({sw.ElapsedMilliseconds} ms) -> {pngPath}");

        if (name is "08_cjk_embedded" or "09_cjk_nonembedded")
        {
            (bool glyphOk, string glyphDetail) = CheckCjkGlyphsDeterministic(renderRes.Bgra, renderRes.Width, renderRes.Height);
            report.AppendLine($"  CJK-glyph-check ({name}): {(glyphOk ? "PASS" : "FAIL")} | {glyphDetail}");
            if (!glyphOk && name == "08_cjk_embedded")
            {
                ok = false;
            }
        }
        return ok;
    }

    private static int RunRender(string outDir)
    {
        string samplesDir = Path.Combine(outDir, "samples");
        string pngDir = Path.Combine(outDir, "png");
        Directory.CreateDirectory(samplesDir);
        Directory.CreateDirectory(pngDir);

        List<string> pdfs = GenerateCorpus(samplesDir);
        var report = new StringBuilder();
        string backend = OperatingSystem.IsWindows() ? "Windows.Data.Pdf" : "PDFium";
        report.AppendLine($"=== PdfiumProbe Render ({Environment.OSVersion.Platform}, {RuntimeInformation.OSArchitecture}, {backend}) ===");

        using var renderer = CreateRenderer();
        bool allOk = true;

        foreach (string pdfPath in pdfs)
        {
            allOk &= RenderSampleAndRecord(renderer, pdfPath, pngDir, report);
        }

        string reportPath = Path.Combine(outDir, "render_report.txt");
        File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8);
        Console.WriteLine(report.ToString());
        return allOk ? 0 : 1;
    }

    private static int RunPerf(string outDir, string kind)
    {
        Directory.CreateDirectory(outDir);
        string normalizedKind = kind.ToLowerInvariant();
        string pdfPath = Path.Combine(outDir, $"perf_50p_{normalizedKind}.pdf");
        switch (normalizedKind)
        {
            case "gradient":
                CreatePerf50PagePdf(pdfPath);
                break;
            case "scan":
                CreatePerf50PageScanPdf(pdfPath);
                break;
            case "vector":
                CreatePerf50PageVectorDensePdf(pdfPath);
                break;
            default:
                Console.Error.WriteLine($"Unknown perf kind: {kind}");
                return 2;
        }

        using var renderer = CreateRenderer();
        var sw = Stopwatch.StartNew();
        int pagesRendered = 0;
        long totalBytes = 0;

        for (int p = 0; p < 50; p++)
        {
            if (!renderer.TryRenderPage(pdfPath, p, PerfDpi, null, out var perfRes, out string? err))
            {
                Console.Error.WriteLine($"Perf ({normalizedKind}) page {p} failed: {err}");
                return 1;
            }
            byte[] bgra = perfRes.Bgra;
            int w = perfRes.Width;
            int h = perfRes.Height;
            pagesRendered++;
            totalBytes += bgra.Length;
            if (p == 0)
            {
                Console.WriteLine($"[{normalizedKind}] Page 0 size at {PerfDpi} DPI: {w}x{h}");
            }
        }

        sw.Stop();
        long peakWsMb = Process.GetCurrentProcess().PeakWorkingSet64 / (1024 * 1024);
        string summary =
            $"=== PdfiumProbe Perf [{normalizedKind}] ({Environment.OSVersion.Platform}, {RuntimeInformation.OSArchitecture}) ===\n" +
            $"Pages: {pagesRendered}, DPI: {PerfDpi}, Elapsed: {sw.Elapsed.TotalSeconds:F2} s ({sw.Elapsed.TotalMilliseconds / pagesRendered:F1} ms/page)\n" +
            $"PeakWorkingSet: {peakWsMb} MiB, TotalPixelBuffers: {totalBytes / (1024.0 * 1024.0):F1} MiB\n";

        File.WriteAllText(Path.Combine(outDir, $"perf_report_{normalizedKind}.txt"), summary, Encoding.UTF8);
        Console.WriteLine(summary);
        return 0;
    }

    private static int RunCompare(string winDir, string unixDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string sideBySideDir = Path.Combine(outDir, "side_by_side");
        Directory.CreateDirectory(sideBySideDir);

        IBitmapService bmp = BitmapServiceProvider.Current;
        var sb = new StringBuilder();
        sb.AppendLine("| Sample | Win Size | Unix Size | PSNR (dB) | SSIM | MeanAbsDiff (/255) | Diff>5 (%) |");
        sb.AppendLine("| :--- | :--- | :--- | ---: | ---: | ---: | ---: |");

        foreach (string winPng in Directory.GetFiles(winDir, "*.png").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            string fileName = Path.GetFileName(winPng);
            string unixPng = Path.Combine(unixDir, fileName);
            if (!File.Exists(unixPng))
            {
                sb.AppendLine($"| {fileName} | exists | MISSING | - | - | - | - |");
                continue;
            }

            using IBitmapImage imgW = bmp.LoadFromFile(winPng);
            using IBitmapImage imgU = bmp.LoadFromFile(unixPng);
            IBitmapImage imgUAligned = imgU.Width == imgW.Width && imgU.Height == imgW.Height
                ? imgU
                : bmp.ResizeHighQuality(imgU, imgW.Width, imgW.Height);
            try
            {
                byte[] rgbW = bmp.EncodeRawPixels(imgW, 3);
                byte[] rgbU = bmp.EncodeRawPixels(imgUAligned, 3);
                (double psnr, double ssim, double meanDiff, double pctOver5) = ComputeRgbMetrics(rgbW, rgbU);
                string psnrStr = double.IsInfinity(psnr) ? "inf" : psnr.ToString("F2", CultureInfo.InvariantCulture);

                sb.AppendLine($"| {fileName} | {imgW.Width}x{imgW.Height} | {imgU.Width}x{imgU.Height} | {psnrStr} | {ssim:F4} | {meanDiff:F2} | {pctOver5:F2}% |");
                SaveSideBySide(bmp, imgW, imgUAligned, Path.Combine(sideBySideDir, fileName));
            }
            finally
            {
                if (!ReferenceEquals(imgUAligned, imgU)) imgUAligned.Dispose();
            }
        }

        string report = sb.ToString();
        File.WriteAllText(Path.Combine(outDir, "compare_report.md"), report, Encoding.UTF8);
        Console.WriteLine(report);
        return 0;
    }

    private static (double Psnr, double Ssim, double MeanAbsDiff, double PctOver5) ComputeRgbMetrics(byte[] a, byte[] b)
    {
        int len = Math.Min(a.Length, b.Length);
        int pixels = len / 3;
        if (pixels == 0) return (double.PositiveInfinity, 1.0, 0, 0);

        double sumSq = 0, sumX = 0, sumY = 0, sumX2 = 0, sumY2 = 0, sumXY = 0;
        long sumAbs = 0;
        long over5 = 0;

        for (int i = 0; i < pixels; i++)
        {
            int o = i * 3;
            int dMax = Math.Max(Math.Abs(a[o] - b[o]), Math.Max(Math.Abs(a[o + 1] - b[o + 1]), Math.Abs(a[o + 2] - b[o + 2])));
            sumAbs += dMax;
            if (dMax > 5) over5++;

            for (int c = 0; c < 3; c++)
            {
                double x = a[o + c];
                double y = b[o + c];
                double d = x - y;
                sumSq += d * d;
                sumX += x;
                sumY += y;
                sumX2 += x * x;
                sumY2 += y * y;
                sumXY += x * y;
            }
        }

        double n = pixels * 3.0;
        double mse = sumSq / n;
        double psnr = mse > 0 ? 10.0 * Math.Log10((255.0 * 255.0) / mse) : double.PositiveInfinity;
        double muX = sumX / n, muY = sumY / n;
        double varX = Math.Max(0, sumX2 / n - muX * muX);
        double varY = Math.Max(0, sumY2 / n - muY * muY);
        double covXY = sumXY / n - muX * muY;
        const double c1 = 6.5025;  // (0.01 * 255)^2
        const double c2 = 58.5225; // (0.03 * 255)^2
        double ssim = ((2 * muX * muY + c1) * (2 * covXY + c2)) / ((muX * muX + muY * muY + c1) * (varX + varY + c2));
        return (psnr, ssim, sumAbs / (double)pixels, over5 * 100.0 / pixels);
    }

    private static void SaveSideBySide(IBitmapService bmp, IBitmapImage left, IBitmapImage right, string path)
    {
        int gap = 8;
        int w = left.Width + gap + right.Width;
        int h = Math.Max(left.Height, right.Height);
        byte[] rgb = new byte[w * h * 3];
        Array.Fill(rgb, (byte)220);

        byte[] leftRgb = bmp.EncodeRawPixels(left, 3);
        byte[] rightRgb = bmp.EncodeRawPixels(right, 3);
        for (int y = 0; y < left.Height; y++)
        {
            Buffer.BlockCopy(leftRgb, y * left.Width * 3, rgb, y * w * 3, left.Width * 3);
        }
        for (int y = 0; y < right.Height; y++)
        {
            Buffer.BlockCopy(rightRgb, y * right.Width * 3, rgb, y * w * 3 + (left.Width + gap) * 3, right.Width * 3);
        }

        using IBitmapImage combined = bmp.LoadFromRawPixels(w, h, 3, rgb);
        bmp.SaveToFile(combined, path, ClickraImageFormat.Png);
    }

    /// <summary>
    /// Deterministic CJK missing-glyph check (no OCR): renders 5 distinct CJK characters in fixed
    /// cells and verifies (1) each cell has ink pixels (not blank) and (2) distinct characters
    /// produce distinct ink patterns (not identical tofu '□' boxes).
    /// </summary>
    private static (bool[] Mask, int Ink) ExtractCellInkMask(
        byte[] bgra, int width, int height, int xPt, int topY, double scale, int cellSize)
    {
        int x0 = Math.Clamp((int)Math.Round(xPt * scale), 0, Math.Max(0, width - cellSize));
        int y0 = Math.Clamp(topY, 0, Math.Max(0, height - cellSize));
        bool[] mask = new bool[cellSize * cellSize];
        int ink = 0;
        for (int dy = 0; dy < cellSize; dy++)
        {
            int row = (y0 + dy) * width * 4;
            for (int dx = 0; dx < cellSize; dx++)
            {
                int idx = row + (x0 + dx) * 4;
                bool isInk = bgra[idx] < 220 || bgra[idx + 1] < 220 || bgra[idx + 2] < 220;
                mask[dy * cellSize + dx] = isInk;
                if (isInk) ink++;
            }
        }
        return (mask, ink);
    }

    private static (bool Ok, string Detail) CheckCjkGlyphsDeterministic(byte[] bgra, int width, int height)
    {
        // Characters are placed at y=80pt from top (page height 842pt), x=60, 110, 160, 210, 260 pt, font size 32pt.
        double scale = width / 595.0;
        int cellSize = Math.Max(16, (int)Math.Round(36 * scale));
        int topY = (int)Math.Round(52 * scale);
        int[] xs = [60, 110, 160, 210, 260];

        var cellMasks = new List<bool[]>();
        var inkCounts = new List<int>();
        foreach (int xPt in xs)
        {
            (bool[] mask, int ink) = ExtractCellInkMask(bgra, width, height, xPt, topY, scale, cellSize);
            cellMasks.Add(mask);
            inkCounts.Add(ink);
        }

        bool allHaveInk = inkCounts.All(c => c > 15);
        int minPairwiseDiff = int.MaxValue;
        for (int i = 0; i < cellMasks.Count; i++)
        {
            for (int j = i + 1; j < cellMasks.Count; j++)
            {
                int diff = 0;
                for (int k = 0; k < cellMasks[i].Length; k++)
                {
                    if (cellMasks[i][k] != cellMasks[j][k]) diff++;
                }
                if (diff < minPairwiseDiff) minPairwiseDiff = diff;
            }
        }

        bool ok = allHaveInk && minPairwiseDiff > 25;
        return (ok, $"ink=[{string.Join(",", inkCounts)}], minPairwiseDiff={minPairwiseDiff}");
    }

    private static List<string> GenerateCorpus(string samplesDir)
    {
        var paths = PdfCompressionSampleCorpus.GenerateAll(samplesDir).ToList();

        string cjkEmbedded = Path.Combine(samplesDir, "08_cjk_embedded.pdf");
        CreateCjkEmbeddedPdf(cjkEmbedded);
        paths.Add(cjkEmbedded);

        string cjkNonEmbedded = Path.Combine(samplesDir, "09_cjk_nonembedded.pdf");
        CreateCjkNonEmbeddedPdf(cjkNonEmbedded);
        paths.Add(cjkNonEmbedded);

        string formsAnnots = Path.Combine(samplesDir, "10_forms_annots.pdf");
        CreateFormsAndAnnotsPdf(formsAnnots);
        paths.Add(formsAnnots);

        string encrypted = Path.Combine(samplesDir, "11_encrypted.pdf");
        CreateEncryptedPdf(encrypted);
        paths.Add(encrypted);

        return paths;
    }

    private const string NotoSansTCProbeFont = "NotoSansTCProbe";
    private static void CreateCjkEmbeddedPdf(string path)
    {
        string? fontPath = FindRepoFont();
        if (fontPath != null && GlobalFontSettings.FontResolver == null)
        {
            GlobalFontSettings.FontResolver = new EmbeddedTtfFontResolver(fontPath);
        }

        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(595);
        page.Height = XUnit.FromPoint(842);

        using var gfx = XGraphics.FromPdfPage(page);
        gfx.DrawRectangle(XBrushes.White, 0, 0, 595, 842);

        if (fontPath != null)
        {
            var fontLarge = new XFont(NotoSansTCProbeFont, 28, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
            string[] glyphs = ["測", "試", "繁", "體", "字"];
            int[] xs = [60, 110, 160, 210, 260];
            for (int i = 0; i < glyphs.Length; i++)
            {
                gfx.DrawString(glyphs[i], fontLarge, XBrushes.Black, new XPoint(xs[i], 80));
            }
            var fontSmall = new XFont(NotoSansTCProbeFont, 14, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
            gfx.DrawString("Clickra CJK Embedded: 繁體中文 / 0123456789", fontSmall, XBrushes.Black, new XPoint(60, 140));
        }

        doc.Save(path);
    }

    private static string? FindRepoFont()
    {
        DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, "src", "Clickra.Desktop", "Assets", "Fonts", "NotoSansTC-Regular.ttf");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }

    private static void CreateCjkNonEmbeddedPdf(string path)
    {
        // Raw PDF with non-embedded Helvetica + non-embedded standard CJK Type0 font (MSung-Light / UniCNS-UTF16-H)
        // placing 5 distinct Traditional Chinese characters at x=60,110,160,210,260 y=80pt from top (762pt in PDF coords).
        string content =
            "BT\n" +
            "/F2 28 Tf 60 762 Td <6E2C> Tj\n" +
            "50 0 Td <8A66> Tj\n" +
            "50 0 Td <7E41> Tj\n" +
            "50 0 Td <9AD4> Tj\n" +
            "50 0 Td <5B57> Tj\n" +
            "ET\n" +
            "BT /F1 14 Tf 60 700 Td (Non-embedded Helvetica: Clickra Probe 12345) Tj ET\n" +
            "BT /F3 14 Tf 60 675 Td <65E5672C8A9E30C630B930C8> Tj ET\n";

        WriteMinimalPdf(path, new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R /F2 5 0 R /F3 7 0 R >> >> /Contents 9 0 R >>",
            [4] = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            [5] = "<< /Type /Font /Subtype /Type0 /BaseFont /MSung-Light /Encoding /UniCNS-UTF16-H /DescendantFonts [6 0 R] >>",
            [6] = "<< /Type /Font /Subtype /CIDFontType0 /BaseFont /MSung-Light /CIDSystemInfo << /Registry (Adobe) /Ordering (CNS1) /Supplement 0 >> >>",
            [7] = "<< /Type /Font /Subtype /Type0 /BaseFont /HeiseiMin-W3 /Encoding /UniJIS-UTF16-H /DescendantFonts [8 0 R] >>",
            [8] = "<< /Type /Font /Subtype /CIDFontType0 /BaseFont /HeiseiMin-W3 /CIDSystemInfo << /Registry (Adobe) /Ordering (Japan1) /Supplement 0 >> >>",
            [9] = $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream"
        });
    }

    private static void CreateFormsAndAnnotsPdf(string path)
    {
        string content = "BT /F1 16 Tf 50 760 Td (Form and Annotation Probe) Tj ET\n";
        string apStream = "q 0.95 0.98 1.0 rg 0 0 240 28 re f 0 0 0 RG 1 w 0 0 240 28 re S 0 0 0 rg BT /F1 12 Tf 6 9 Td (Clickra Form Value) Tj ET Q";

        WriteMinimalPdf(path, new Dictionary<int, string>
        {
            [1] = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] /DR << /Font << /F1 4 0 R >> >> >> >>",
            [2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            [3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R /Annots [6 0 R 8 0 R 9 0 R] >>",
            [4] = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            [5] = $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}endstream",
            [6] = "<< /Type /Annot /Subtype /Widget /FT /Tx /T (ProbeField) /V (Clickra Form Value) /Rect [50 700 290 728] /F 4 /AP << /N 7 0 R >> >>",
            [7] = $"<< /Type /XObject /Subtype /Form /BBox [0 0 240 28] /Resources << /Font << /F1 4 0 R >> >> /Length {Encoding.ASCII.GetByteCount(apStream)} >>\nstream\n{apStream}\nendstream",
            [8] = "<< /Type /Annot /Subtype /Square /Rect [50 620 200 670] /C [0.1 0.5 0.9] /BS << /W 2 >> /F 4 >>",
            [9] = "<< /Type /Annot /Subtype /Highlight /Rect [50 756 260 778] /QuadPoints [50 778 260 778 50 756 260 756] /C [1 1 0] /F 4 >>"
        });
    }

    private static void CreateEncryptedPdf(string path)
    {
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(595);
        page.Height = XUnit.FromPoint(842);
        using (var gfx = XGraphics.FromPdfPage(page))
        {
            gfx.DrawRectangle(XBrushes.White, 0, 0, 595, 842);
            gfx.DrawRectangle(XBrushes.SteelBlue, 60, 100, 200, 120);
            gfx.DrawRectangle(XBrushes.Coral, 140, 160, 200, 120);
        }
        doc.SecuritySettings.UserPassword = ProbeSessionToken;
        doc.SecuritySettings.OwnerPassword = ProbeOwnerToken;
        doc.SecuritySettings.PermitPrint = true;
        doc.Save(path);
    }

    private static void CreatePerf50PageScanPdf(string path)
    {
        using var doc = new PdfDocument();
        int imgW = 2480, imgH = 3508;
        byte[] rgb = new byte[imgW * imgH * 3];
        uint state = 0x12345678u;
        for (int y = 0; y < imgH; y++)
        {
            bool textBand = (y % 48) is >= 14 and <= 24;
            for (int x = 0; x < imgW; x++)
            {
                state = (state * 0x0019_660Du) + 0x3C6E_F35Fu;
                int noise = (int)(state >> 28) - 8;
                bool ink = textBand && ((x / 18 + y / 12) % 7 != 0) && x > 180 && x < imgW - 180;
                int baseVal = ink ? 36 : 244;
                int v = Math.Clamp(baseVal + noise, 0, 255);
                int idx = (y * imgW + x) * 3;
                rgb[idx] = (byte)v;
                rgb[idx + 1] = (byte)v;
                rgb[idx + 2] = (byte)Math.Clamp(v - (ink ? 0 : 4), 0, 255);
            }
        }
        using IBitmapImage img = BitmapServiceProvider.Current.LoadFromRawPixels(imgW, imgH, 3, rgb);
        byte[] jpg = BitmapServiceProvider.Current.EncodeJpeg(img, 3, 82);

        for (int p = 0; p < 50; p++)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            using var ms = new MemoryStream(jpg, writable: false);
            using var ximg = XImage.FromStream(ms);
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawImage(ximg, 0, 0, 595, 842);
        }
        doc.Save(path);
    }

    private static void CreatePerf50PageVectorDensePdf(string path)
    {
        string? fontPath = FindRepoFont();
        if (fontPath != null && GlobalFontSettings.FontResolver == null)
        {
            GlobalFontSettings.FontResolver = new EmbeddedTtfFontResolver(fontPath);
        }

        using var doc = new PdfDocument();
        var gridPen = new XPen(XColor.FromArgb(180, 140, 160, 185), 0.5);
        var curvePen = new XPen(XColor.FromArgb(220, 20, 90, 160), 1.1);
        var fillBrush = new XSolidBrush(XColor.FromArgb(60, 40, 130, 210));
        XFont? font = fontPath != null
            ? new XFont("NotoSansTCProbe", 7.5, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode))
            : null;

        for (int p = 0; p < 50; p++)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawRectangle(XBrushes.White, 0, 0, 595, 842);

            for (int x = 25; x <= 570; x += 15)
                gfx.DrawLine(gridPen, x, 30, x, 812);
            for (int y = 30; y <= 812; y += 15)
                gfx.DrawLine(gridPen, 25, y, 570, y);

            for (int i = 0; i < 60; i++)
            {
                double y0 = 50 + (i * 12) % 740;
                gfx.DrawBezier(curvePen, 30, y0, 180, y0 - 35, 390, y0 + 35, 565, y0);
                gfx.DrawEllipse(fillBrush, 40 + (i * 23) % 440, 50 + (i * 31) % 700, 48, 32);
            }

            if (font != null)
            {
                for (int r = 0; r < 24; r++)
                {
                    gfx.DrawString($"Page {p + 1:D2} Vector Row {r:D2}: 0.123 4.567 8.901 kPa", font, XBrushes.Black, new XPoint(32, 46 + r * 32));
                }
            }
        }
        doc.Save(path);
    }

    private static void CreatePerf50PagePdf(string path)
    {
        using var doc = new PdfDocument();
        int imgW = 600, imgH = 850;
        byte[] rgb = new byte[imgW * imgH * 3];
        for (int y = 0; y < imgH; y++)
        {
            for (int x = 0; x < imgW; x++)
            {
                int idx = (y * imgW + x) * 3;
                rgb[idx] = (byte)((x * 255) / imgW);
                rgb[idx + 1] = (byte)((y * 255) / imgH);
                rgb[idx + 2] = (byte)(((x + y) * 127) / (imgW + imgH));
            }
        }
        using IBitmapImage img = BitmapServiceProvider.Current.LoadFromRawPixels(imgW, imgH, 3, rgb);
        byte[] jpg = BitmapServiceProvider.Current.EncodeJpeg(img, 3, 85);

        for (int p = 0; p < 50; p++)
        {
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(595);
            page.Height = XUnit.FromPoint(842);
            using var ms = new MemoryStream(jpg, writable: false);
            using var ximg = XImage.FromStream(ms);
            using var gfx = XGraphics.FromPdfPage(page);
            gfx.DrawImage(ximg, 40, 40, 515, 762);
        }
        doc.Save(path);
    }

    private static void WriteMinimalPdf(string path, Dictionary<int, string> objects)
    {
        using var ms = new MemoryStream();
        void WriteAscii(string s)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(s);
            ms.Write(bytes, 0, bytes.Length);
        }

        WriteAscii("%PDF-1.4\n");
        var offsets = new SortedDictionary<int, long>();
        foreach (var kv in objects.OrderBy(k => k.Key))
        {
            offsets[kv.Key] = ms.Position;
            WriteAscii($"{kv.Key} 0 obj\n{kv.Value}\nendobj\n");
        }

        long xrefPos = ms.Position;
        int maxId = objects.Keys.Max();
        WriteAscii($"xref\n0 {maxId + 1}\n0000000000 65535 f \n");
        for (int i = 1; i <= maxId; i++)
        {
            long off = offsets.TryGetValue(i, out long v) ? v : 0;
            WriteAscii($"{off:D10} 00000 n \n");
        }
        WriteAscii($"trailer\n<< /Size {maxId + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");
        File.WriteAllBytes(path, ms.ToArray());
    }

    private static void SaveBgraAsPng(byte[] bgra, int width, int height, string path)
    {
        byte[] rgb = new byte[width * height * 3];
        for (int i = 0, j = 0; i < bgra.Length; i += 4, j += 3)
        {
            rgb[j] = bgra[i + 2];
            rgb[j + 1] = bgra[i + 1];
            rgb[j + 2] = bgra[i];
        }
        using IBitmapImage img = BitmapServiceProvider.Current.LoadFromRawPixels(width, height, 3, rgb);
        BitmapServiceProvider.Current.SaveToFile(img, path, ClickraImageFormat.Png);
    }

    private sealed class EmbeddedTtfFontResolver(string ttfPath) : IFontResolver
    {
        private readonly byte[] _fontBytes = File.ReadAllBytes(ttfPath);
        public byte[] GetFont(string faceName) => _fontBytes;
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new FontResolverInfo(NotoSansTCProbeFont);
    }

    private readonly record struct ProbeRenderResult(byte[] Bgra, int Width, int Height);

    private interface IProbeRenderer : IDisposable
    {
        bool TryRenderPage(string filePath, int pageIndex, double dpi, string? password, out ProbeRenderResult result, out string? error);
    }

    private static IProbeRenderer CreateRenderer()
    {
#if WINDOWS
        return new WindowsPdfProbeRenderer();
#else
        return new PdfiumProbeRenderer();
#endif
    }

#if WINDOWS
    private sealed class WindowsPdfProbeRenderer : IProbeRenderer
    {
        public bool TryRenderPage(string filePath, int pageIndex, double dpi, string? password, out ProbeRenderResult result, out string? error)
        {
            result = new ProbeRenderResult(Array.Empty<byte>(), 0, 0);
            int width = 0;
            int height = 0;
            error = null;
            try
            {
                string fullPath = Path.GetFullPath(filePath);
                var file = Windows.Storage.StorageFile.GetFileFromPathAsync(fullPath).AsTask().GetAwaiter().GetResult();
                var doc = string.IsNullOrEmpty(password)
                    ? Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file).AsTask().GetAwaiter().GetResult()
                    : Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file, password).AsTask().GetAwaiter().GetResult();
                if (pageIndex < 0 || pageIndex >= (int)doc.PageCount)
                {
                    error = $"Page {pageIndex} out of range ({doc.PageCount})";
                    return false;
                }
                using var page = doc.GetPage((uint)pageIndex);
                width = Math.Max(1, (int)Math.Round(page.Size.Width * dpi / 96.0));
                height = Math.Max(1, (int)Math.Round(page.Size.Height * dpi / 96.0));
                using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                page.RenderToStreamAsync(stream, new Windows.Data.Pdf.PdfPageRenderOptions
                {
                    DestinationWidth = (uint)width,
                    DestinationHeight = (uint)height,
                    BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255)
                }).AsTask().GetAwaiter().GetResult();

                using var ms = stream.AsStreamForRead();
                byte[] pngBytes = new byte[ms.Length];
                ms.ReadExactly(pngBytes);
                using IBitmapImage img = BitmapServiceProvider.Current.LoadFromBytes(pngBytes);
                width = img.Width;
                height = img.Height;
                byte[] rgb = BitmapServiceProvider.Current.EncodeRawPixels(img, 3);
                byte[] bgra = new byte[width * height * 4];
                for (int i = 0, j = 0; j < rgb.Length; i += 4, j += 3)
                {
                    bgra[i] = rgb[j + 2];
                    bgra[i + 1] = rgb[j + 1];
                    bgra[i + 2] = rgb[j];
                    bgra[i + 3] = 255;
                }
                result = new ProbeRenderResult(bgra, width, height);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public void Dispose() { }
    }
#else
    private sealed class PdfiumProbeRenderer : IProbeRenderer
    {
        private const int FPDFBitmap_BGRA = 4;
        private const int FPDF_ANNOT = 0x01;

        public PdfiumProbeRenderer()
        {
            PdfiumNative.FPDF_InitLibrary();
        }

        public bool TryRenderPage(string filePath, int pageIndex, double dpi, string? password, out ProbeRenderResult result, out string? error)
        {
            result = new ProbeRenderResult(Array.Empty<byte>(), 0, 0);
            int width = 0;
            int height = 0;
            error = null;

            IntPtr doc = PdfiumNative.FPDF_LoadDocument(filePath, password);
            if (doc == IntPtr.Zero)
            {
                error = $"FPDF_LoadDocument failed (err={PdfiumNative.FPDF_GetLastError()})";
                return false;
            }

            IntPtr formInfoPtr = Marshal.AllocHGlobal(512);
            byte[] zeroBytes = new byte[512];
            Marshal.Copy(zeroBytes, 0, formInfoPtr, 512);
            Marshal.WriteInt32(formInfoPtr, 1); // FPDF_FORMFILLINFO.version = 1
            IntPtr formHandle = PdfiumNative.FPDFDOC_InitFormFillEnvironment(doc, formInfoPtr);

            try
            {
                int pageCount = PdfiumNative.FPDF_GetPageCount(doc);
                if (pageIndex < 0 || pageIndex >= pageCount)
                {
                    error = $"Page {pageIndex} out of range ({pageCount})";
                    return false;
                }

                IntPtr page = PdfiumNative.FPDF_LoadPage(doc, pageIndex);
                if (page == IntPtr.Zero)
                {
                    error = $"FPDF_LoadPage failed (err={PdfiumNative.FPDF_GetLastError()})";
                    return false;
                }

                if (formHandle != IntPtr.Zero)
                    PdfiumNative.FORM_OnAfterLoadPage(page, formHandle);

                try
                {
                    float ptsW = PdfiumNative.FPDF_GetPageWidthF(page);
                    float ptsH = PdfiumNative.FPDF_GetPageHeightF(page);
                    width = Math.Max(1, (int)Math.Round(ptsW * dpi / 72.0));
                    height = Math.Max(1, (int)Math.Round(ptsH * dpi / 72.0));
                    int stride = width * 4;
                    byte[] bgra = new byte[height * stride];

                    var handle = GCHandle.Alloc(bgra, GCHandleType.Pinned);
                    try
                    {
                        IntPtr bmp = PdfiumNative.FPDFBitmap_CreateEx(width, height, FPDFBitmap_BGRA, handle.AddrOfPinnedObject(), stride);
                        if (bmp == IntPtr.Zero)
                        {
                            error = "FPDFBitmap_CreateEx returned null";
                            return false;
                        }
                        try
                        {
                            PdfiumNative.FPDFBitmap_FillRect(bmp, 0, 0, width, height, 0xFFFFFFFF);
                            PdfiumNative.FPDF_RenderPageBitmap(bmp, page, 0, 0, width, height, 0, FPDF_ANNOT);
                            if (formHandle != IntPtr.Zero)
                                PdfiumNative.FPDF_FFLDraw(formHandle, bmp, page, 0, 0, width, height, 0, FPDF_ANNOT);
                        }
                        finally
                        {
                            PdfiumNative.FPDFBitmap_Destroy(bmp);
                        }
                    }
                    finally
                    {
                        handle.Free();
                    }
                    result = new ProbeRenderResult(bgra, width, height);
                    return true;
                }
                finally
                {
                    if (formHandle != IntPtr.Zero)
                        PdfiumNative.FORM_OnBeforeClosePage(page, formHandle);
                    PdfiumNative.FPDF_ClosePage(page);
                }
            }
            finally
            {
                if (formHandle != IntPtr.Zero)
                    PdfiumNative.FPDFDOC_ExitFormFillEnvironment(formHandle);
                Marshal.FreeHGlobal(formInfoPtr);
                PdfiumNative.FPDF_CloseDocument(doc);
            }
        }

        public void Dispose()
        {
            PdfiumNative.FPDF_DestroyLibrary();
        }
    }

    private static partial class PdfiumNative
    {
        [LibraryImport("pdfium")]
        internal static partial void FPDF_InitLibrary();

        [LibraryImport("pdfium")]
        internal static partial void FPDF_DestroyLibrary();

        [LibraryImport("pdfium", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial IntPtr FPDF_LoadDocument(string file_path, string? password);

        [LibraryImport("pdfium")]
        internal static partial uint FPDF_GetLastError();

        [LibraryImport("pdfium")]
        internal static partial void FPDF_CloseDocument(IntPtr document);

        [LibraryImport("pdfium")]
        internal static partial int FPDF_GetPageCount(IntPtr document);

        [LibraryImport("pdfium")]
        internal static partial IntPtr FPDF_LoadPage(IntPtr document, int page_index);

        [LibraryImport("pdfium")]
        internal static partial void FPDF_ClosePage(IntPtr page);

        [LibraryImport("pdfium")]
        internal static partial float FPDF_GetPageWidthF(IntPtr page);

        [LibraryImport("pdfium")]
        internal static partial float FPDF_GetPageHeightF(IntPtr page);

        [LibraryImport("pdfium")]
        internal static partial IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr first_scan, int stride);

        [LibraryImport("pdfium")]
        internal static partial void FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

        [LibraryImport("pdfium")]
        internal static partial void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int start_x, int start_y, int size_x, int size_y, int rotate, int flags);

        [LibraryImport("pdfium")]
        internal static partial void FPDFBitmap_Destroy(IntPtr bitmap);

        [LibraryImport("pdfium")]
        internal static partial IntPtr FPDFDOC_InitFormFillEnvironment(IntPtr document, IntPtr formInfo);

        [LibraryImport("pdfium")]
        internal static partial void FPDFDOC_ExitFormFillEnvironment(IntPtr hHandle);

        [LibraryImport("pdfium")]
        internal static partial void FORM_OnAfterLoadPage(IntPtr page, IntPtr hHandle);

        [LibraryImport("pdfium")]
        internal static partial void FORM_OnBeforeClosePage(IntPtr page, IntPtr hHandle);

        [LibraryImport("pdfium")]
        internal static partial void FPDF_FFLDraw(IntPtr hHandle, IntPtr bitmap, IntPtr page, int start_x, int start_y, int size_x, int size_y, int rotate, int flags);
    }
#endif
}
