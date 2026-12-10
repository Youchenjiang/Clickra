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

    public static int RunCliBenchmark(string outDir, string? extraPdfPath, string? extraDir = null)
    {
        string samplesDir = Path.Combine(outDir, "samples");
        string outputsDir = Path.Combine(outDir, "outputs");
        string compareDir = outDir;
        Directory.CreateDirectory(samplesDir);
        Directory.CreateDirectory(outputsDir);
        Directory.CreateDirectory(compareDir);

        var targets = new List<(string Name, string Path, bool IsExtra)>();
        foreach (string path in PdfCompressionSampleCorpus.GenerateAll(samplesDir))
            targets.Add((Path.GetFileName(path), path, false));

        if (!string.IsNullOrWhiteSpace(extraDir) && Directory.Exists(extraDir))
        {
            foreach (string path in Directory.GetFiles(extraDir, "*.pdf").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                targets.Add((Path.GetFileName(path), path, true));
        }

        if (!string.IsNullOrWhiteSpace(extraPdfPath) && File.Exists(extraPdfPath))
            targets.Add((Path.GetFileName(extraPdfPath), extraPdfPath, true));

        var report = new StringBuilder();
        report.AppendLine("=== PDF Compression Baseline Benchmark ===");

        foreach (var (name, inputPath, isExtra) in targets)
        {
            StreamBreakdown audit = InspectPdf(inputPath);
            report.AppendLine();
            report.AppendLine($"[{name}]{(isExtra ? " (EXTRA)" : "")} pages={audit.PageCount} size={audit.FileBytes:N0} B");
            report.AppendLine($"  Streams: mainImages={audit.MainImageCount} (Flate={audit.MainImageFlateBytes:N0} B, JPEG={audit.MainImageJpegBytes:N0} B, Other={audit.MainImageOtherBytes:N0} B), " +
                              $"SMask={audit.SMaskCount} ({audit.SMaskBytes:N0} B), Fonts={audit.FontStreamCount} ({audit.FontStreamBytes:N0} B), " +
                              $"Content={audit.ContentStreamBytes:N0} B, Other={audit.OtherStreamBytes:N0} B");

            var decisions = new List<ImageProcessDecision>();
            using (var docClone = PdfReader.Open(inputPath, PdfDocumentOpenMode.Import))
            {
                using var tempDoc = new PdfDocument();
                for (int p = 0; p < docClone.PageCount; p++)
                    tempDoc.AddPage(docClone.Pages[p]);
                var balancedSettings = PdfCompressionSettings.Parse(new Dictionary<string, object> { { "level", "balanced" } });
                PdfImageStreamCodec.OptimizeImages(tempDoc, balancedSettings, decisions);
            }
            foreach (var d in decisions)
            {
                string dpiStr = d.DrawnDpi.HasValue ? $"{d.DrawnDpi.Value:F1}" : "?";
                report.AppendLine($"    Img #{d.ObjectNumber}: {d.Width}x{d.Height} {d.Filter} ch={d.Channels} " +
                                  $"drawnDpi={dpiStr} colors={d.DistinctColors} {d.BeforeBytes:N0}->{d.AfterBytes:N0} action={d.Action}");
            }

            foreach (string level in new[] { "small", "balanced", "high" })
            {
                string outPath = Path.Combine(outputsDir, $"{Path.GetFileNameWithoutExtension(name)}_{level}.pdf");
                var engine = new NativePdfCompressionEngine();
                engine.Compress(inputPath, outPath, new Dictionary<string, object> { { "level", level } });
                long outBytes = new FileInfo(outPath).Length;
                double pct = audit.FileBytes > 0 ? (audit.FileBytes - outBytes) * 100.0 / audit.FileBytes : 0;

                int parsedPages = VerifyWithPdfPig(outPath);
                string comparePath = Path.Combine(compareDir, $"{Path.GetFileNameWithoutExtension(name)}_{level}.png");
                VisualDiffMetrics diff = CompareVisuals(inputPath, outPath, comparePath);

                string imgMetrics = diff.ImageRegionPixels > 0
                    ? $"imgPSNR={diff.ImageRegionPsnrDb:F2}dB, imgSSIM={diff.ImageRegionSsim:F4}"
                    : "imgPSNR=N/A, imgSSIM=N/A";
                string selfNote = (level == "high" && diff.MaxChannelDiff > 0)
                    ? $" | selfRenderMaxDiff={CompareVisuals(inputPath, inputPath, null).MaxChannelDiff}"
                    : "";
                report.AppendLine($"  [{level}] {audit.FileBytes:N0} -> {outBytes:N0} B ({pct:F2}% saved) | " +
                                  $"PdfPigPages={parsedPages} | VisualDiff: maxDiff={diff.MaxChannelDiff}, " +
                                  $"PSNR={diff.PsnrDb:F2}dB, SSIM={diff.Ssim:F4}, {imgMetrics}, changed={diff.ChangedPixelPct:F2}%{selfNote}");
            }
        }

        string reportText = report.ToString();
        string reportFile = Path.Combine(outDir, "baseline_report.txt");
        File.WriteAllText(reportFile, reportText, Encoding.UTF8);
        Console.WriteLine(reportText);
        Console.WriteLine($"Report written to: {reportFile}");
        return 0;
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

        var smaskRefs = new HashSet<PdfObjectID>();
        var fontRefs = new HashSet<PdfObjectID>();
        var contentRefs = new HashSet<PdfObjectID>();
        var mainImageRefs = new HashSet<PdfObjectID>();

        foreach (PdfPage page in doc.Pages)
        {
            for (int i = 0; i < page.Contents.Elements.Count; i++)
            {
                if (page.Contents.Elements[i] is PdfReference r && r.Value is PdfDictionary)
                    contentRefs.Add(r.ObjectID);
            }
        }

        // Collect SMask and Font references across all objects.
        foreach (PdfObject obj in doc.Internals.GetAllObjects())
        {
            if (obj is not PdfDictionary dict)
                continue;
            if (dict.Elements.GetString("/Subtype") == "/Image")
            {
                if (dict.Elements["/SMask"] is PdfReference smRef)
                    smaskRefs.Add(smRef.ObjectID);
                else if (dict.Elements.GetObject("/SMask") is PdfDictionary smDict)
                    smaskRefs.Add(PdfInternals.GetObjectID(smDict));
            }
            foreach (string fk in new[] { "/FontFile", "/FontFile2", "/FontFile3" })
            {
                if (dict.Elements[fk] is PdfReference fRef)
                    fontRefs.Add(fRef.ObjectID);
            }
        }

        var pigDrawnDpis = CollectPigDrawnDpis(pdfPath);

        long mainFlate = 0, mainJpeg = 0, mainOther = 0;
        long smaskBytes = 0, fontBytes = 0, contentBytes = 0, otherBytes = 0;
        int smaskCount = 0, fontCount = 0;
        var images = new List<ImageAudit>();

        foreach (PdfObject obj in doc.Internals.GetAllObjects())
        {
            if (obj is not PdfDictionary dict || dict.Stream == null)
                continue;

            long len = dict.Stream.Value?.Length ?? 0;
            PdfObjectID oid = PdfInternals.GetObjectID(dict);

            if (smaskRefs.Contains(oid))
            {
                smaskCount++;
                smaskBytes += len;
                continue;
            }
            if (fontRefs.Contains(oid))
            {
                fontCount++;
                fontBytes += len;
                continue;
            }
            if (contentRefs.Contains(oid))
            {
                contentBytes += len;
                continue;
            }

            if (dict.Elements.GetString("/Subtype") == "/Image")
            {
                mainImageRefs.Add(oid);
                int w = dict.Elements.GetInteger("/Width");
                int h = dict.Elements.GetInteger("/Height");
                string filter = DescribeFilter(dict.Elements["/Filter"]);
                string cs = DescribeColorSpace(dict.Elements["/ColorSpace"]);
                bool hasSmask = dict.Elements.ContainsKey("/SMask");

                if (filter.Contains("Flate", StringComparison.OrdinalIgnoreCase))
                    mainFlate += len;
                else if (filter.Contains("DCT", StringComparison.OrdinalIgnoreCase))
                    mainJpeg += len;
                else
                    mainOther += len;

                double? drawnDpi = pigDrawnDpis.TryGetValue((w, h), out double? dpi) ? dpi : null;
                string skipReason = ClassifyBaselineSkipReason(w, h, len, drawnDpi, pigDrawnDpis);
                images.Add(new ImageAudit(oid.ObjectNumber, w, h, filter, cs, len, hasSmask, drawnDpi, skipReason));
            }
            else
            {
                otherBytes += len;
            }
        }

        return new StreamBreakdown(
            doc.PageCount,
            fileBytes,
            mainImageRefs.Count,
            mainFlate,
            mainJpeg,
            mainOther,
            smaskCount,
            smaskBytes,
            fontCount,
            fontBytes,
            contentBytes,
            otherBytes,
            images);
    }

    private static Dictionary<(int W, int H), double?> CollectPigDrawnDpis(string pdfPath)
    {
        var result = new Dictionary<(int W, int H), double?>();
        var counts = new Dictionary<(int W, int H), int>();
        using var pig = UglyToad.PdfPig.PdfDocument.Open(pdfPath);
        for (int p = 1; p <= pig.NumberOfPages; p++)
        {
            var page = pig.GetPage(p);
            foreach (var img in page.GetImages())
            {
                var key = (img.WidthInSamples, img.HeightInSamples);
                counts[key] = counts.TryGetValue(key, out int c) ? c + 1 : 1;
                double wIn = img.BoundingBox.Width / 72.0;
                double hIn = img.BoundingBox.Height / 72.0;
                double? dpi = (wIn > 0.01 && hIn > 0.01)
                    ? Math.Max(img.WidthInSamples / wIn, img.HeightInSamples / hIn)
                    : null;
                if (!result.TryGetValue(key, out double? existing) || (dpi.HasValue && (!existing.HasValue || dpi.Value > existing.Value)))
                    result[key] = dpi;
            }
        }
        // Mark ambiguous duplicate-dimension keys as null sentinel (-1)
        foreach (var kv in counts)
        {
            if (kv.Value > 1)
                result[kv.Key] = -1;
        }
        return result;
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

    public static VisualDiffMetrics CompareVisuals(string beforePdf, string afterPdf, string? sideBySideOutPath)
    {
        using var pig = UglyToad.PdfPig.PdfDocument.Open(beforePdf);
        int pageCount = Math.Min(pig.NumberOfPages, 5);

        int maxDiff = 0;
        long totalAbs = 0;
        double sumSq = 0;
        long totalChannels = 0;
        long changedPixels = 0;
        long totalPixels = 0;
        int compared = 0;

        double fullSumX = 0, fullSumY = 0, fullSumX2 = 0, fullSumY2 = 0, fullSumXY = 0;
        double imgSumSq = 0, imgSumX = 0, imgSumY = 0, imgSumX2 = 0, imgSumY2 = 0, imgSumXY = 0;
        int imgPixels = 0;

        for (int p = 1; p <= pageCount; p++)
        {
            using Bitmap? b1 = PdfPageThumbnailRenderer.RenderPageFromFile(beforePdf, p, 900, "Segoe UI");
            using Bitmap? b2 = PdfPageThumbnailRenderer.RenderPageFromFile(afterPdf, p, 900, "Segoe UI");
            if (b1 == null || b2 == null || b1.Width != b2.Width || b1.Height != b2.Height)
                continue;

            compared++;
            if (p == 1 && !string.IsNullOrEmpty(sideBySideOutPath))
                SaveSideBySideWithZoom(b1, b2, sideBySideOutPath);

            var pigPage = pig.GetPage(p);
            bool[] imgMask = BuildImageRegionMask(pigPage, b1.Width, b1.Height);

            var rect = new Rectangle(0, 0, b1.Width, b1.Height);
            BitmapData d1 = b1.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData d2 = b2.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int byteLen = Math.Abs(d1.Stride) * b1.Height;
                byte[] buf1 = new byte[byteLen];
                byte[] buf2 = new byte[byteLen];
                System.Runtime.InteropServices.Marshal.Copy(d1.Scan0, buf1, 0, byteLen);
                System.Runtime.InteropServices.Marshal.Copy(d2.Scan0, buf2, 0, byteLen);

                for (int y = 0; y < b1.Height; y++)
                {
                    int row = y * Math.Abs(d1.Stride);
                    int maskRow = y * b1.Width;
                    for (int x = 0; x < b1.Width; x++)
                    {
                        int off = row + x * 4;
                        bool pxChanged = false;
                        bool inImg = imgMask[maskRow + x];
                        for (int c = 0; c < 3; c++)
                        {
                            int diff = Math.Abs(buf1[off + c] - buf2[off + c]);
                            if (diff > maxDiff) maxDiff = diff;
                            if (diff > 0) pxChanged = true;
                            totalAbs += diff;
                            sumSq += (double)diff * diff;
                            totalChannels++;
                            if (inImg) imgSumSq += (double)diff * diff;
                        }
                        double luma1 = 0.114 * buf1[off] + 0.587 * buf1[off + 1] + 0.299 * buf1[off + 2];
                        double luma2 = 0.114 * buf2[off] + 0.587 * buf2[off + 1] + 0.299 * buf2[off + 2];
                        fullSumX += luma1; fullSumY += luma2;
                        fullSumX2 += luma1 * luma1; fullSumY2 += luma2 * luma2; fullSumXY += luma1 * luma2;
                        if (inImg)
                        {
                            imgPixels++;
                            imgSumX += luma1; imgSumY += luma2;
                            imgSumX2 += luma1 * luma1; imgSumY2 += luma2 * luma2; imgSumXY += luma1 * luma2;
                        }
                        if (pxChanged) changedPixels++;
                        totalPixels++;
                    }
                }
            }
            finally
            {
                b1.UnlockBits(d1);
                b2.UnlockBits(d2);
            }
        }

        double meanAbs = totalChannels > 0 ? (double)totalAbs / totalChannels : 0;
        double rmse = totalChannels > 0 ? Math.Sqrt(sumSq / totalChannels) : 0;
        double psnr = rmse > 0 ? 20.0 * Math.Log10(255.0 / rmse) : double.PositiveInfinity;
        double ssim = ComputeSsim(totalPixels, fullSumX, fullSumY, fullSumX2, fullSumY2, fullSumXY);
        double imgRmse = imgPixels > 0 ? Math.Sqrt(imgSumSq / (imgPixels * 3.0)) : 0;
        double imgPsnr = imgPixels > 0 ? (imgRmse > 0 ? 20.0 * Math.Log10(255.0 / imgRmse) : double.PositiveInfinity) : 0;
        double imgSsim = imgPixels > 0 ? ComputeSsim(imgPixels, imgSumX, imgSumY, imgSumX2, imgSumY2, imgSumXY) : 1.0;
        double changedPct = totalPixels > 0 ? changedPixels * 100.0 / totalPixels : 0;
        return new VisualDiffMetrics(compared, maxDiff, meanAbs, rmse, psnr, ssim, changedPct, imgPixels, imgPsnr, imgSsim);
    }

    private static bool[] BuildImageRegionMask(UglyToad.PdfPig.Content.Page page, int bmpW, int bmpH)
    {
        bool[] mask = new bool[bmpW * bmpH];
        double pW = page.Width > 0 ? page.Width : 595;
        double pH = page.Height > 0 ? page.Height : 842;
        foreach (var img in page.GetImages())
        {
            int x0 = Math.Clamp((int)Math.Floor(img.BoundingBox.Left / pW * bmpW), 0, bmpW);
            int x1 = Math.Clamp((int)Math.Ceiling(img.BoundingBox.Right / pW * bmpW), 0, bmpW);
            int y0 = Math.Clamp((int)Math.Floor((pH - img.BoundingBox.Top) / pH * bmpH), 0, bmpH);
            int y1 = Math.Clamp((int)Math.Ceiling((pH - img.BoundingBox.Bottom) / pH * bmpH), 0, bmpH);
            for (int y = y0; y < y1; y++)
            {
                int row = y * bmpW;
                for (int x = x0; x < x1; x++)
                    mask[row + x] = true;
            }
        }
        return mask;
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

    private static void SaveSideBySideWithZoom(Bitmap before, Bitmap after, string outPath)
    {
        int w = before.Width;
        int h = before.Height;
        int cropSize = Math.Min(160, Math.Min(w, h) / 2);
        int cropX = Math.Max(0, (w - cropSize) / 2);
        int cropY = Math.Max(0, (h - cropSize) / 3);
        int zoomH = cropSize * 2;
        int pad = 12;

        using var canvas = new Bitmap(w * 2 + pad * 3, h + zoomH + pad * 3);
        using (var g = Graphics.FromImage(canvas))
        {
            g.Clear(Color.FromArgb(240, 240, 240));
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.DrawImage(before, pad, pad, w, h);
            g.DrawImage(after, pad * 2 + w, pad, w, h);

            var srcRect = new Rectangle(cropX, cropY, cropSize, cropSize);
            g.DrawImage(before, new Rectangle(pad, pad * 2 + h, cropSize * 2, zoomH), srcRect, GraphicsUnit.Pixel);
            g.DrawImage(after, new Rectangle(pad * 2 + w, pad * 2 + h, cropSize * 2, zoomH), srcRect, GraphicsUnit.Pixel);

            using var pen = new Pen(Color.Red, 2);
            g.DrawRectangle(pen, pad + cropX, pad + cropY, cropSize, cropSize);
            g.DrawRectangle(pen, pad * 2 + w + cropX, pad + cropY, cropSize, cropSize);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
        canvas.Save(outPath, ImageFormat.Png);
    }
}
