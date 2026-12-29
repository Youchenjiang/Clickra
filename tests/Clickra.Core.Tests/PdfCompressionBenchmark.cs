using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Modules.Pdf.Compression.Processing;
using Clickra.Core.Rendering;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace Clickra.Core.Tests;

internal static class PdfCompressionBenchmark
{
    public sealed record StreamBreakdown(
        int PageCount,
        long FileBytes,
        int MainImageCount,
        long MainImageFlateBytes,
        long MainImageJpegBytes,
        long MainImageOtherBytes,
        int SMaskCount,
        long SMaskBytes,
        int FontStreamCount,
        long FontStreamBytes,
        long ContentStreamBytes,
        long OtherStreamBytes,
        IReadOnlyList<ImageAudit> Images);

    public sealed record ImageAudit(
        int ObjectNumber,
        int Width,
        int Height,
        string Filter,
        string ColorSpace,
        long CompressedBytes,
        bool HasSMask,
        double? DrawnDpi,
        string BaselineSkipReason);

    public sealed record VisualDiffMetrics(
        int PagesCompared,
        int MaxChannelDiff,
        double MeanAbsDiff,
        double Rmse,
        double PsnrDb,
        double Ssim,
        double ChangedPixelPct,
        int ImageRegionPixels,
        double ImageRegionPsnrDb,
        double ImageRegionSsim);

    /// <summary>One PDF under test.</summary>
    private sealed record BenchmarkTarget(string Name, string InputPath, bool IsExtra)
    {
        public string Stem { get; } = Path.GetFileNameWithoutExtension(Name);
    }

    /// <summary>Where one benchmark run writes its files, and the two text reports it builds up.</summary>
    private sealed record BenchmarkRun(string OutputsDir, string CompareDir)
    {
        public StringBuilder Report { get; } = new();
        public StringBuilder Index { get; } = new();
    }

    public static int RunCliBenchmark(string outDir, string? extraPdfPath, string? extraDir = null)
    {
        string samplesDir = Path.Combine(outDir, "samples");
        string outputsDir = Path.Combine(outDir, "outputs");
        Directory.CreateDirectory(samplesDir);
        Directory.CreateDirectory(outputsDir);
        Directory.CreateDirectory(outDir);

        var run = new BenchmarkRun(outputsDir, outDir);
        run.Report.AppendLine("=== PDF Compression Baseline Benchmark ===");
        run.Index.AppendLine("CompareImage | Sample | Level | Page | PageMaxDiff | ImgPSNR | ImgSSIM | ImageDecisions");

        foreach (BenchmarkTarget target in CollectBenchmarkTargets(samplesDir, extraPdfPath, extraDir))
            BenchmarkSingleTarget(target, run);

        string reportText = run.Report.ToString();
        string reportFile = Path.Combine(outDir, "baseline_report.txt");
        string indexFile = Path.Combine(outDir, "index.txt");
        File.WriteAllText(reportFile, reportText, Encoding.UTF8);
        File.WriteAllText(indexFile, run.Index.ToString(), Encoding.UTF8);
        Console.WriteLine(reportText);
        Console.WriteLine($"Report written to: {reportFile}");
        Console.WriteLine($"Index written to: {indexFile}");
        return 0;
    }

    private static List<BenchmarkTarget> CollectBenchmarkTargets(
        string samplesDir, string? extraPdfPath, string? extraDir)
    {
        var targets = new List<BenchmarkTarget>();
        foreach (string path in PdfCompressionSampleCorpus.GenerateAll(samplesDir))
            targets.Add(new BenchmarkTarget(Path.GetFileName(path), path, IsExtra: false));

        if (!string.IsNullOrWhiteSpace(extraDir) && Directory.Exists(extraDir))
        {
            foreach (string path in Directory.GetFiles(extraDir, "*.pdf").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                targets.Add(new BenchmarkTarget(Path.GetFileName(path), path, IsExtra: true));
        }

        if (!string.IsNullOrWhiteSpace(extraPdfPath) && File.Exists(extraPdfPath))
            targets.Add(new BenchmarkTarget(Path.GetFileName(extraPdfPath), extraPdfPath, IsExtra: true));

        return targets;
    }

    private static void BenchmarkSingleTarget(BenchmarkTarget target, BenchmarkRun run)
    {
        StreamBreakdown audit = InspectPdf(target.InputPath);
        run.Report.AppendLine();
        run.Report.AppendLine($"[{target.Name}]{(target.IsExtra ? " (EXTRA)" : "")} pages={audit.PageCount} size={audit.FileBytes:N0} B");
        run.Report.AppendLine($"  Streams: mainImages={audit.MainImageCount} (Flate={audit.MainImageFlateBytes:N0} B, JPEG={audit.MainImageJpegBytes:N0} B, Other={audit.MainImageOtherBytes:N0} B), " +
                              $"SMask={audit.SMaskCount} ({audit.SMaskBytes:N0} B), Fonts={audit.FontStreamCount} ({audit.FontStreamBytes:N0} B), " +
                              $"Content={audit.ContentStreamBytes:N0} B, Other={audit.OtherStreamBytes:N0} B");

        string decisionSummary = SummarizeDecisions(CollectBalancedDecisions(target.InputPath, run.Report));
        foreach (string level in new[] { "small", "balanced", "high" })
            BenchmarkCompressionLevel(target, level, decisionSummary, run);

        if (target.Name is "04_charts_screenshots.pdf" or "real_01_presentation.pdf" or "real_04_screenshots.pdf" or "real_05_paper_arxiv.pdf")
            BenchmarkNoResizeGraphics(target, run);
    }

    /// <summary>Copies the pages into a new document, hands it over, and closes both.</summary>
    private static void WithPageCopy(string inputPath, Action<PdfDocument> use)
    {
        using var source = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        using var copy = new PdfDocument();
        for (int p = 0; p < source.PageCount; p++)
            copy.AddPage(source.Pages[p]);
        use(copy);
    }

    private static PdfCompressionSettings ParseLevel(string level) =>
        PdfCompressionSettings.Parse(new Dictionary<string, object> { { "level", level } });

    private static List<ImageProcessDecision> CollectBalancedDecisions(string inputPath, StringBuilder report)
    {
        var decisions = new List<ImageProcessDecision>();
        WithPageCopy(inputPath, copy => PdfImageStreamCodec.OptimizeImages(
            copy, ParseLevel("balanced"), new ImageOptimizationRun { Decisions = decisions }));
        foreach (var d in decisions)
        {
            string dpiStr = d.DrawnDpi.HasValue ? $"{d.DrawnDpi.Value:F1}" : "?";
            report.AppendLine($"    Img #{d.ObjectNumber}: {d.Width}x{d.Height} {d.Filter} ch={d.Channels} " +
                              $"drawnDpi={dpiStr} colors={d.DistinctColors} {d.BeforeBytes:N0}->{d.AfterBytes:N0} action={d.Action}");
        }
        return decisions;
    }

    private static string SummarizeDecisions(List<ImageProcessDecision> decisions) =>
        decisions.Count == 0
            ? "(none)"
            : string.Join("; ", decisions.Take(6).Select(d => $"#{d.ObjectNumber}:{d.Action}({d.BeforeBytes}->{d.AfterBytes})"));

    private static double SavedPercent(long inputBytes, long outputBytes) =>
        inputBytes > 0 ? (inputBytes - outputBytes) * 100.0 / inputBytes : 0;

    private static string DescribeImageRegion(VisualDiffMetrics diff) =>
        diff.ImageRegionPixels > 0
            ? $"imgPSNR={diff.ImageRegionPsnrDb:F2}dB, imgSSIM={diff.ImageRegionSsim:F4}"
            : "imgPSNR=N/A, imgSSIM=N/A";

    private static void BenchmarkCompressionLevel(
        BenchmarkTarget target, string level, string decisionSummary, BenchmarkRun run)
    {
        string outPath = Path.Combine(run.OutputsDir, $"{target.Stem}_{level}.pdf");
        new NativePdfCompressionEngine().Compress(target.InputPath, outPath, new Dictionary<string, object> { { "level", level } });
        long inputBytes = new FileInfo(target.InputPath).Length;
        long outBytes = new FileInfo(outPath).Length;

        int parsedPages = VerifyWithPdfPig(outPath);
        VerifyAllStreamsDecode(outPath);
        string comparePrefix = Path.Combine(run.CompareDir, $"{target.Stem}_{level}");
        VisualDiffMetrics diff = CompareVisuals(target.InputPath, outPath, comparePrefix, out var savedPages);

        foreach (var sp in savedPages)
        {
            string psnrStr = sp.ImgPixels > 0 ? $"{sp.ImgPsnrDb:F2}dB" : "N/A";
            string ssimStr = sp.ImgPixels > 0 ? $"{sp.ImgSsim:F4}" : "N/A";
            run.Index.AppendLine($"{Path.GetFileName(sp.FilePath)} | {target.Name} | {level} | p{sp.PageNumber} | maxDiff={sp.MaxDiff} | {psnrStr} | {ssimStr} | {decisionSummary}");
        }

        string selfNote = level == "high" ? BuildHighQualitySaveOnlyNote(target, outPath, run.OutputsDir, diff.MaxChannelDiff) : "";
        run.Report.AppendLine($"  [{level}] {inputBytes:N0} -> {outBytes:N0} B ({SavedPercent(inputBytes, outBytes):F2}% saved) | " +
                              $"PdfPigPages={parsedPages} | VisualDiff: maxDiff={diff.MaxChannelDiff}, " +
                              $"PSNR={diff.PsnrDb:F2}dB, SSIM={diff.Ssim:F4}, {DescribeImageRegion(diff)}, changed={diff.ChangedPixelPct:F2}%{selfNote}");
    }

    private static string BuildHighQualitySaveOnlyNote(
        BenchmarkTarget target, string outPath, string outputsDir, int maxChannelDiff)
    {
        string saveOnlyPath = Path.Combine(outputsDir, $"{target.Stem}_save_only.pdf");
        WithPageCopy(target.InputPath, copy => copy.Save(saveOnlyPath));
        string note = $" | saveOnlyMaxDiff={CompareVisuals(saveOnlyPath, outPath, null).MaxChannelDiff}";
        return maxChannelDiff > 0
            ? $"{note} | selfRenderMaxDiff={CompareVisuals(target.InputPath, target.InputPath, null).MaxChannelDiff}"
            : note;
    }

    private static void BenchmarkNoResizeGraphics(BenchmarkTarget target, BenchmarkRun run)
    {
        string noResizeOut = Path.Combine(run.OutputsDir, $"{target.Stem}_noresize_balanced.pdf");
        WithPageCopy(target.InputPath, copy =>
        {
            PdfImageStreamCodec.OptimizeImages(
                copy, ParseLevel("balanced"), new ImageOptimizationRun { AllowDownsampleGraphics = false });
            PdfLosslessStreamOptimizer.RecompressFlateStreams(copy);
            copy.Save(noResizeOut);
        });
        VerifyAllStreamsDecode(noResizeOut);
        long inputBytes = new FileInfo(target.InputPath).Length;
        long nrBytes = new FileInfo(noResizeOut).Length;
        if (nrBytes >= inputBytes)
        {
            File.Copy(target.InputPath, noResizeOut, overwrite: true);
            nrBytes = inputBytes;
        }
        string nrPrefix = Path.Combine(run.CompareDir, $"{target.Stem}_noresize_balanced");
        VisualDiffMetrics nrDiff = CompareVisuals(target.InputPath, noResizeOut, nrPrefix, out _);
        run.Report.AppendLine($"  [balanced-no-resize-graphics] {inputBytes:N0} -> {nrBytes:N0} B ({SavedPercent(inputBytes, nrBytes):F2}% saved) | maxDiff={nrDiff.MaxChannelDiff}, {DescribeImageRegion(nrDiff)}");
    }

    public static int VerifyWithPdfPig(string pdfPath)
    {
        using var pig = UglyToad.PdfPig.PdfDocument.Open(pdfPath);
        int count = pig.NumberOfPages;
        for (int p = 1; p <= count; p++)
        {
            var page = pig.GetPage(p);
            _ = page.Text;
            _ = page.GetImages().Count();
        }
        return count;
    }

    public static StreamBreakdown InspectPdf(string pdfPath)
    {
        long fileBytes = new FileInfo(pdfPath).Length;
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);

        PdfObject[] objects = doc.Internals.GetAllObjects();
        HashSet<PdfObjectID> smaskRefs = CollectSMaskIds(objects);
        HashSet<PdfObjectID> fontRefs = CollectFontFileIds(objects);
        HashSet<PdfObjectID> contentRefs = CollectPageContentIds(doc);
        Dictionary<(int W, int H), double?> pigDrawnDpis = CollectPigDrawnDpis(pdfPath);

        var smasks = new StreamTally();
        var fonts = new StreamTally();
        var contents = new StreamTally();
        var others = new StreamTally();
        var images = new List<ImageAudit>();

        foreach (PdfDictionary dict in objects.OfType<PdfDictionary>().Where(d => d.Stream != null))
        {
            long len = dict.Stream.Value?.Length ?? 0;
            PdfObjectID oid = PdfInternals.GetObjectID(dict);

            if (smaskRefs.Contains(oid))
                smasks.Add(len);
            else if (fontRefs.Contains(oid))
                fonts.Add(len);
            else if (contentRefs.Contains(oid))
                contents.Add(len);
            else if (IsImage(dict))
                images.Add(AuditMainImage(dict, oid, len, pigDrawnDpis));
            else
                others.Add(len);
        }

        long flateBytes = images.Where(HasFlateFilter).Sum(image => image.CompressedBytes);
        long jpegBytes = images.Where(image => !HasFlateFilter(image) && HasJpegFilter(image)).Sum(image => image.CompressedBytes);
        return new StreamBreakdown(
            doc.PageCount,
            fileBytes,
            images.Count,
            flateBytes,
            jpegBytes,
            images.Sum(image => image.CompressedBytes) - flateBytes - jpegBytes,
            smasks.Count,
            smasks.Bytes,
            fonts.Count,
            fonts.Bytes,
            contents.Bytes,
            others.Bytes,
            images);
    }

    /// <summary>How many streams of one kind a file holds, and their total size.</summary>
    private sealed class StreamTally
    {
        public int Count { get; private set; }
        public long Bytes { get; private set; }

        public void Add(long length)
        {
            Count++;
            Bytes += length;
        }
    }

    private static bool IsImage(PdfDictionary dict) => dict.Elements.GetString(PdfKey.Subtype) == PdfKey.Image;

    private static bool HasFlateFilter(ImageAudit image) => image.Filter.Contains("Flate", StringComparison.OrdinalIgnoreCase);

    private static bool HasJpegFilter(ImageAudit image) => image.Filter.Contains("DCT", StringComparison.OrdinalIgnoreCase);

    private static ImageAudit AuditMainImage(
        PdfDictionary dict, PdfObjectID oid, long len, Dictionary<(int W, int H), double?> pigDrawnDpis)
    {
        int w = dict.Elements.GetInteger(PdfKey.Width);
        int h = dict.Elements.GetInteger(PdfKey.Height);
        double? drawnDpi = pigDrawnDpis.GetValueOrDefault((w, h));
        return new ImageAudit(
            oid.ObjectNumber,
            w,
            h,
            DescribeFilter(dict.Elements[PdfKey.Filter]),
            DescribeColorSpace(dict.Elements[PdfKey.ColorSpace]),
            len,
            HasSMask: dict.Elements.ContainsKey(PdfKey.SMask),
            drawnDpi,
            ClassifyBaselineSkipReason(w, h, len, drawnDpi, pigDrawnDpis));
    }

    private static HashSet<PdfObjectID> CollectPageContentIds(PdfDocument doc) =>
        doc.Pages.Cast<PdfPage>()
            .SelectMany(page => page.Contents.Elements.OfType<PdfReference>())
            .Where(reference => reference.Value is PdfDictionary)
            .Select(reference => reference.ObjectID)
            .ToHashSet();

    private static HashSet<PdfObjectID> CollectSMaskIds(PdfObject[] objects)
    {
        var ids = new HashSet<PdfObjectID>();
        foreach (PdfDictionary.DictionaryElements entries in
                 objects.OfType<PdfDictionary>().Where(IsImage).Select(image => image.Elements))
        {
            if (entries[PdfKey.SMask] is PdfReference reference)
                ids.Add(reference.ObjectID);
            else if (entries.GetObject(PdfKey.SMask) is PdfDictionary direct)
                ids.Add(PdfInternals.GetObjectID(direct));
        }
        return ids;
    }

    private static readonly string[] FontFileKeys = ["/FontFile", "/FontFile2", "/FontFile3"];

    private static HashSet<PdfObjectID> CollectFontFileIds(PdfObject[] objects) =>
        objects.OfType<PdfDictionary>()
            .SelectMany(dict => FontFileKeys.Select(key => dict.Elements[key]))
            .OfType<PdfReference>()
            .Select(reference => reference.ObjectID)
            .ToHashSet();

    /// <summary>
    /// The DPI each image is drawn at, found by its pixel size. A size that several images share cannot be told
    /// apart this way and maps to -1; an image drawn with no visible size maps to null.
    /// </summary>
    private static Dictionary<(int W, int H), double?> CollectPigDrawnDpis(string pdfPath)
    {
        using var pig = UglyToad.PdfPig.PdfDocument.Open(pdfPath);
        return Enumerable.Range(1, pig.NumberOfPages)
            .SelectMany(number => pig.GetPage(number).GetImages())
            .Select(image => (Size: (W: image.WidthInSamples, H: image.HeightInSamples), Dpi: FindDrawnDpi(image)))
            .GroupBy(image => image.Size, image => image.Dpi)
            .ToDictionary(group => group.Key, group => group.Count() > 1 ? -1 : group.First());
    }

    private static double? FindDrawnDpi(UglyToad.PdfPig.Content.IPdfImage image)
    {
        double wIn = image.BoundingBox.Width / 72.0;
        double hIn = image.BoundingBox.Height / 72.0;
        return wIn > 0.01 && hIn > 0.01
            ? Math.Max(image.WidthInSamples / wIn, image.HeightInSamples / hIn)
            : null;
    }

    private static string ClassifyBaselineSkipReason(
        int w, int h, long compressedBytes, double? drawnDpi, Dictionary<(int W, int H), double?> pigMap)
    {
        if (w <= 0 || h <= 0)
            return "invalid_dimensions";
        if ((long)w * h < 300_000)
            return "skipped:<300k_px";
        if (compressedBytes < 100_000)
            return "skipped:<100KB";
        if (!pigMap.ContainsKey((w, h)))
            return "skipped:not_found_by_PdfPig";
        if (drawnDpi.HasValue && drawnDpi.Value < 0)
            return "skipped:ambiguous_duplicate_WxH";
        if (!drawnDpi.HasValue)
            return "skipped:no_drawn_bounds";
        if (drawnDpi.Value <= 150.0)
            return "skipped:dpi<=150";
        return "processed_at_balanced";
    }

    private static string DescribeFilter(PdfItem? item)
    {
        if (item is PdfName n) return n.Value;
        if (item is PdfArray arr && arr.Elements.Count > 0)
            return string.Join("+", arr.Elements.OfType<PdfName>().Select(x => x.Value));
        return "(none)";
    }

    private static string DescribeColorSpace(PdfItem? item)
    {
        if (item is PdfName n) return n.Value;
        if (item is PdfReference r && r.Value is PdfArray ra) return DescribeColorSpace(ra);
        if (item is PdfArray arr && arr.Elements.Count > 0 && arr.Elements[0] is PdfName first)
            return first.Value;
        return "(other)";
    }

    public sealed record PageCompareRecord(int PageNumber, string FilePath, int MaxDiff, int ImgPixels, double ImgPsnrDb, double ImgSsim);

    public static void VerifyAllStreamsDecode(string pdfPath)
    {
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
        foreach (PdfDictionary dict in doc.Internals.GetAllObjects().OfType<PdfDictionary>().Where(d => d.Stream?.Value != null))
        {
            switch (SingleFilterName(dict.Elements[PdfKey.Filter]))
            {
                case PdfKey.FlateDecode or "/Fl":
                    VerifyPredictorLength(dict, InflateFully(dict.Stream.Value));
                    break;
                case PdfKey.DctDecode or "/DCT" when !HasJpegStartAndEnd(dict.Stream.Value):
                    throw new InvalidDataException($"Object #{PdfInternals.GetObjectID(dict).ObjectNumber} JPEG stream lacks valid SOI/EOI markers.");
                default:
                    // Compression writes only these two kinds; any other stream was copied unread.
                    break;
            }
        }
    }

    private static string? SingleFilterName(PdfItem? filter) => filter switch
    {
        PdfName name => name.Value,
        PdfArray array when array.Elements.Count == 1 && array.Elements[0] is PdfName only => only.Value,
        _ => null
    };

    private static byte[] InflateFully(byte[] encoded)
    {
        using var input = new MemoryStream(encoded);
        using var zlib = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    private static bool HasJpegStartAndEnd(byte[] encoded) =>
        encoded.Length >= 4 && encoded[0] == 0xFF && encoded[1] == 0xD8 && encoded[^2] == 0xFF && encoded[^1] == 0xD9;

    /// <summary>An 8-bit image that says it uses PNG row filters must decode to exactly one filter byte plus one row, per row.</summary>
    private static void VerifyPredictorLength(PdfDictionary dict, byte[] decoded)
    {
        if (dict.Elements.GetName(PdfKey.Subtype) != PdfKey.Image || dict.Elements.GetInteger(PdfKey.BitsPerComponent) != 8)
            return;
        if (dict.Elements[PdfKey.DecodeParms] is not PdfDictionary parms || parms.Elements.GetInteger("/Predictor") < 10)
            return;

        int width = dict.Elements.GetInteger(PdfKey.Width);
        int height = dict.Elements.GetInteger(PdfKey.Height);
        int rowBytes = parms.Elements.GetInteger("/Columns") * parms.Elements.GetInteger("/Colors");
        int expected = height * (rowBytes + 1);
        if (width > 0 && height > 0 && rowBytes > 0 && decoded.Length != expected)
            throw new InvalidDataException($"Object #{PdfInternals.GetObjectID(dict).ObjectNumber} predictor stream length {decoded.Length} != expected {expected}.");
    }

    public static VisualDiffMetrics CompareVisuals(string beforePdf, string afterPdf, string? sideBySideOutPath)
        => CompareVisuals(beforePdf, afterPdf, sideBySideOutPath, out _);

    public static VisualDiffMetrics CompareVisuals(string beforePdf, string afterPdf, string? sideBySidePrefix, out List<PageCompareRecord> savedPages)
    {
        using var pig = UglyToad.PdfPig.PdfDocument.Open(beforePdf);
        int pageCount = Math.Min(pig.NumberOfPages, 30);
        bool keepPages = !string.IsNullOrEmpty(sideBySidePrefix);

        var total = new DiffStats();
        var pages = new List<PageDiff>();
        int compared = 0;
        try
        {
            for (int p = 1; p <= pageCount; p++)
            {
                using Bitmap? before = PdfPageThumbnailRenderer.RenderPageFromFile(beforePdf, p, 900, "Segoe UI");
                using Bitmap? after = PdfPageThumbnailRenderer.RenderPageFromFile(afterPdf, p, 900, "Segoe UI");
                if (before == null || after == null || before.Width != after.Width || before.Height != after.Height)
                    continue;

                compared++;
                var pageStats = new DiffStats();
                bool[] imageMask = BuildImageRegionMask(pig.GetPage(p), before.Width, before.Height);
                var differing = ComparePixels(before, after, imageMask, pageStats, total);
                if (keepPages)
                {
                    var centers = PickTwoDistinctCropCenters(differing, before.Width, before.Height);
                    pages.Add(new PageDiff(p, new Bitmap(before), new Bitmap(after), pageStats, centers));
                }
            }
            savedPages = keepPages ? SaveMostChangedPages(pages, sideBySidePrefix!) : [];
        }
        finally
        {
            foreach (PageDiff page in pages)
                page.Dispose();
        }
        return total.ToMetrics(compared);
    }

    /// <summary>A pixel that changed: its largest channel difference, where it is, and whether an image covers it.</summary>
    private readonly record struct DifferingPixel(int Diff, int X, int Y, bool InImage);

    private sealed record PageDiff(int Number, Bitmap Before, Bitmap After, DiffStats Stats, List<Point> CropCenters) : IDisposable
    {
        public void Dispose()
        {
            Before.Dispose();
            After.Dispose();
        }
    }

    /// <summary>Sums over a set of pixels that give the error (PSNR) and the structural similarity (SSIM).</summary>
    private sealed class PixelSums
    {
        private double _sumX, _sumY, _sumX2, _sumY2, _sumXY;

        public long Pixels { get; private set; }
        public double SquaredError { get; private set; }
        public double Rmse => Pixels > 0 ? Math.Sqrt(SquaredError / (Pixels * 3.0)) : 0;
        public double Psnr => Rmse > 0 ? 20.0 * Math.Log10(255.0 / Rmse) : double.PositiveInfinity;
        public double Ssim => ComputeSsim(Pixels, _sumX, _sumY, _sumX2, _sumY2, _sumXY);

        public void Add(double squaredError, double lumaBefore, double lumaAfter)
        {
            Pixels++;
            SquaredError += squaredError;
            _sumX += lumaBefore;
            _sumY += lumaAfter;
            _sumX2 += lumaBefore * lumaBefore;
            _sumY2 += lumaAfter * lumaAfter;
            _sumXY += lumaBefore * lumaAfter;
        }

        private static double ComputeSsim(long n, double sumX, double sumY, double sumX2, double sumY2, double sumXY)
        {
            if (n <= 1) return 1.0;
            const double c1 = 6.5025;    // (0.01 * 255)^2
            const double c2 = 58.5225;   // (0.03 * 255)^2
            double muX = sumX / n;
            double muY = sumY / n;
            double varX = Math.Max(0, sumX2 / n - muX * muX);
            double varY = Math.Max(0, sumY2 / n - muY * muY);
            double covXY = sumXY / n - muX * muY;
            double num = (2 * muX * muY + c1) * (2 * covXY + c2);
            double den = (muX * muX + muY * muY + c1) * (varX + varY + c2);
            return den > 0 ? num / den : 1.0;
        }
    }

    /// <summary>The differences found on one page, or on the whole document.</summary>
    private sealed class DiffStats
    {
        private long _changedPixels;
        private long _absoluteError;

        public int MaxDiff { get; private set; }
        public PixelSums All { get; } = new();
        public PixelSums Images { get; } = new();
        public double ImagePsnr => Images.Pixels > 0 ? Images.Psnr : 0;

        public void Add(bool inImage, in PixelDiff diff)
        {
            MaxDiff = Math.Max(MaxDiff, diff.Max);
            _absoluteError += diff.Sum;
            if (diff.Max > 0)
                _changedPixels++;
            All.Add(diff.SquareSum, diff.LumaBefore, diff.LumaAfter);
            if (inImage)
                Images.Add(diff.SquareSum, diff.LumaBefore, diff.LumaAfter);
        }

        public VisualDiffMetrics ToMetrics(int pagesCompared)
        {
            double meanAbs = All.Pixels > 0 ? (double)_absoluteError / (All.Pixels * 3) : 0;
            double changedPct = All.Pixels > 0 ? _changedPixels * 100.0 / All.Pixels : 0;
            return new VisualDiffMetrics(
                pagesCompared, MaxDiff, meanAbs, All.Rmse, All.Psnr, All.Ssim, changedPct,
                (int)Images.Pixels, ImagePsnr, Images.Ssim);
        }
    }

    private readonly record struct PixelDiff(int Max, int Sum, int SquareSum, double LumaBefore, double LumaAfter)
    {
        /// <summary>Compares one pixel; both spans start at its blue byte.</summary>
        public static PixelDiff Of(ReadOnlySpan<byte> before, ReadOnlySpan<byte> after)
        {
            int blue = Math.Abs(before[0] - after[0]);
            int green = Math.Abs(before[1] - after[1]);
            int red = Math.Abs(before[2] - after[2]);
            return new PixelDiff(
                Math.Max(blue, Math.Max(green, red)),
                blue + green + red,
                blue * blue + green * green + red * red,
                Luma(before),
                Luma(after));
        }

        private static double Luma(ReadOnlySpan<byte> bgr) => 0.114 * bgr[0] + 0.587 * bgr[1] + 0.299 * bgr[2];
    }

    private static List<DifferingPixel> ComparePixels(
        Bitmap before, Bitmap after, bool[] imageMask, DiffStats page, DiffStats total)
    {
        byte[] beforePixels = ReadPixels(before, out int stride);
        byte[] afterPixels = ReadPixels(after, out _);
        var differing = new List<DifferingPixel>();
        for (int y = 0; y < before.Height; y++)
        {
            for (int x = 0; x < before.Width; x++)
            {
                int offset = y * stride + x * 4;
                bool inImage = imageMask[y * before.Width + x];
                PixelDiff diff = PixelDiff.Of(beforePixels.AsSpan(offset, 3), afterPixels.AsSpan(offset, 3));
                page.Add(inImage, diff);
                total.Add(inImage, diff);
                if (diff.Max > 0)
                    differing.Add(new DifferingPixel(diff.Max, x, y, inImage));
            }
        }
        return differing;
    }

    private static byte[] ReadPixels(Bitmap bitmap, out int stride)
    {
        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            stride = Math.Abs(data.Stride);
            byte[] pixels = new byte[stride * bitmap.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static List<PageCompareRecord> SaveMostChangedPages(List<PageDiff> pages, string prefix)
    {
        var saved = new List<PageCompareRecord>();
        IEnumerable<PageDiff> mostChanged = pages
            .OrderByDescending(page => page.Stats.Images.SquaredError > 0 ? page.Stats.Images.SquaredError : -1)
            .ThenByDescending(page => page.Stats.All.SquaredError)
            .ThenBy(page => page.Number)
            .Take(3);
        foreach (PageDiff page in mostChanged)
        {
            string outPath = $"{prefix}_p{page.Number}.png";
            SaveSideBySideWithZoom(page.Before, page.After, page.CropCenters, outPath);
            PixelSums images = page.Stats.Images;
            saved.Add(new PageCompareRecord(
                page.Number, outPath, page.Stats.MaxDiff, (int)images.Pixels, page.Stats.ImagePsnr, images.Ssim));
        }
        return saved;
    }

    private static bool[] BuildImageRegionMask(UglyToad.PdfPig.Content.Page page, int bmpW, int bmpH)
    {
        bool[] mask = new bool[bmpW * bmpH];
        double pW = page.Width > 0 ? page.Width : 595;
        double pH = page.Height > 0 ? page.Height : 842;
        foreach (var box in page.GetImages().Select(img => img.BoundingBox))
        {
            int x0 = Math.Clamp((int)Math.Floor(box.Left / pW * bmpW), 0, bmpW);
            int x1 = Math.Clamp((int)Math.Ceiling(box.Right / pW * bmpW), 0, bmpW);
            int y0 = Math.Clamp((int)Math.Floor((pH - box.Top) / pH * bmpH), 0, bmpH);
            int y1 = Math.Clamp((int)Math.Ceiling((pH - box.Bottom) / pH * bmpH), 0, bmpH);
            for (int y = y0; y < y1; y++)
            {
                int row = y * bmpW;
                for (int x = x0; x < x1; x++)
                    mask[row + x] = true;
            }
        }
        return mask;
    }

    private static List<Point> PickTwoDistinctCropCenters(List<DifferingPixel> candidates, int w, int h)
    {
        var result = new List<Point>(2);
        var ordered = candidates
            .OrderByDescending(c => c.InImage ? 1 : 0)
            .ThenByDescending(c => c.Diff);
        foreach (var c in ordered)
        {
            if (result.Count == 0)
            {
                result.Add(new Point(c.X, c.Y));
            }
            else if (Math.Abs(c.X - result[0].X) >= 80 || Math.Abs(c.Y - result[0].Y) >= 80)
            {
                result.Add(new Point(c.X, c.Y));
                break;
            }
        }
        while (result.Count < 2)
        {
            result.Add(result.Count == 0 ? new Point(w / 2, h / 3) : new Point(w / 2, (h * 2) / 3));
        }
        return result;
    }

    private static void SaveSideBySideWithZoom(Bitmap before, Bitmap after, List<Point> centers, string outPath)
    {
        int w = before.Width;
        int h = before.Height;
        int cropSize = Math.Min(140, Math.Min(w, h) / 3);
        int zoomSize = cropSize * 2;
        int pad = 12;

        using var canvas = new Bitmap(w * 2 + pad * 3, h + zoomSize * 2 + pad * 4);
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.FromArgb(240, 240, 240));
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.DrawImage(before, pad, pad, w, h);
            g.DrawImage(after, pad * 2 + w, pad, w, h);

            Pen[] pens = { new Pen(Color.Red, 2), new Pen(Color.Blue, 2) };
            try
            {
                for (int i = 0; i < Math.Min(2, centers.Count); i++)
                {
                    int cx = Math.Clamp(centers[i].X - cropSize / 2, 0, Math.Max(0, w - cropSize));
                    int cy = Math.Clamp(centers[i].Y - cropSize / 2, 0, Math.Max(0, h - cropSize));
                    var srcRect = new Rectangle(cx, cy, cropSize, cropSize);
                    int dstY = pad * (2 + i) + h + i * zoomSize;
                    g.DrawImage(before, new Rectangle(pad, dstY, zoomSize, zoomSize), srcRect, GraphicsUnit.Pixel);
                    g.DrawImage(after, new Rectangle(pad * 2 + w, dstY, zoomSize, zoomSize), srcRect, GraphicsUnit.Pixel);
                    g.DrawRectangle(pens[i], pad + cx, pad + cy, cropSize, cropSize);
                    g.DrawRectangle(pens[i], pad * 2 + w + cx, pad + cy, cropSize, cropSize);
                }
            }
            finally
            {
                foreach (var p in pens) p.Dispose();
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        canvas.Save(outPath, ImageFormat.Png);
    }
}
