using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Imazen.WebP;
using Clickra.Core.Modules.Pdf.Split.Processing;
using Clickra.Core.Modules.Pdf.ToImage.Application;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

#pragma warning disable CA1416 // Validate platform compatibility

namespace Clickra.Core.Modules.Pdf.ToImage.Processing;

/// <summary>
/// Processor that renders PDF pages into raster images (PNG, JPG, WEBP),
/// supporting per-page export and vertical long-image stitching.
/// </summary>
public class PdfToImageProcessor : SingleFileProcessorBase
{
    private const int MaxStitchedHeight = 32767;

    private sealed record ParsedOptions(
        string Format,
        int Dpi,
        string PagesSpec,
        bool Stitch,
        string? Password);

    private sealed record RenderContext(
        string FullPath,
        List<int> Pages,
        int Dpi,
        string Format,
        string? Password,
        string BaseDir,
        string BaseFileName,
        string TargetOutputPath,
        int ProgressBase,
        int TotalProgressMax,
        Action<int, int, string>? OnProgress,
        string Language,
        CancellationToken CancellationToken);

    protected override string GetOutputSuffix() => ".png";

    protected override void ProcessSingleFile(
        string fullPath,
        string targetOutputPath,
        int fileIndex,
        int totalFiles,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        var parsed = ParseOptions(options);
        string language = ExecutionLocalizationOptions.ReadLanguage(options);

        int progressBase = ProgressCalculator.GetProgressBase(fileIndex);
        int totalProgressMax = ProgressCalculator.GetProgressMax(totalFiles);

        onProgress?.Invoke(progressBase + 10, totalProgressMax, ExecutionLocalizationOptions.Text(language, "core_progress_reading_pdf"));
        cancellationToken.ThrowIfCancellationRequested();

        using var inDoc = OpenInputDocument(fullPath, parsed.Password);
        int pageCount = inDoc.PageCount;
        if (pageCount == 0)
        {
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(language, "core_pdf_no_pages"));
        }

        List<int> targetPages = ResolveTargetPages(parsed.PagesSpec, pageCount, language);

        string baseDir = Path.GetDirectoryName(Path.GetFullPath(targetOutputPath)) ??
                         Path.GetDirectoryName(fullPath) ??
                         ".";
        if (!Directory.Exists(baseDir))
        {
            Directory.CreateDirectory(baseDir);
        }

        string baseFileName = Path.GetFileNameWithoutExtension(fullPath);
        var ctx = new RenderContext(
            fullPath,
            targetPages,
            parsed.Dpi,
            parsed.Format,
            parsed.Password,
            baseDir,
            baseFileName,
            targetOutputPath,
            progressBase,
            totalProgressMax,
            onProgress,
            language,
            cancellationToken);

        var missingScripts = new HashSet<MissingGlyphScript>();
        if (parsed.Stitch)
        {
            ProcessStitchMode(ctx, missingScripts);
        }
        else
        {
            ProcessPerPageMode(ctx, missingScripts);
        }

        string completionText = missingScripts.Count > 0
            ? MissingGlyphWarningFormatter.FormatToImageCompletionWarning(language, missingScripts)
            : ExecutionLocalizationOptions.Text(language, "core_to_image_done");
        onProgress?.Invoke(progressBase + 100, totalProgressMax, completionText);
    }

    private static ParsedOptions ParseOptions(Dictionary<string, object>? options)
    {
        string format = PdfToImageOptions.NormalizeFormat(
            options?.TryGetValue(PdfToImageOptions.FormatOptionKey, out var fVal) == true ? fVal as string : null);

        int rawDpi = PdfToImageOptions.DefaultDpi;
        if (options is not null && options.TryGetValue(PdfToImageOptions.DpiOptionKey, out var dVal))
        {
            if (dVal is int dInt)
            {
                rawDpi = dInt;
            }
            else if (int.TryParse(dVal?.ToString(), out int parsedDpi))
            {
                rawDpi = parsedDpi;
            }
        }
        int dpi = PdfToImageOptions.NormalizeDpi(rawDpi);

        string pagesSpec = options?.TryGetValue(PdfToImageOptions.PagesOptionKey, out var pVal) == true && pVal is string pStr && !string.IsNullOrWhiteSpace(pStr)
            ? pStr.Trim()
            : PdfToImageOptions.DefaultPages;

        bool stitch = false;
        if (options is not null && options.TryGetValue(PdfToImageOptions.StitchOptionKey, out var sVal))
        {
            if (sVal is bool sBool)
            {
                stitch = sBool;
            }
            else if (bool.TryParse(sVal?.ToString(), out bool pBool))
            {
                stitch = pBool;
            }
        }

        string? password = options?.TryGetValue(PdfToImageOptions.PasswordOptionKey, out var pwdVal) == true
            ? pwdVal as string
            : null;

        return new ParsedOptions(format, dpi, pagesSpec, stitch, password);
    }

    private static List<int> ResolveTargetPages(string pagesSpec, int pageCount, string language)
    {
        List<int> targetPages = pagesSpec.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                                pagesSpec.Equals("each", StringComparison.OrdinalIgnoreCase)
            ? Enumerable.Range(1, pageCount).ToList()
            : PdfSplitProcessor.ParsePageRange(pagesSpec, pageCount);

        if (targetPages.Count == 0)
        {
            throw new ArgumentException(ExecutionLocalizationOptions.Text(language, "core_pages_invalid", ("pages", pagesSpec), ("count", pageCount)));
        }
        return targetPages;
    }

    private static void ProcessStitchMode(RenderContext ctx, HashSet<MissingGlyphScript> missingScripts)
    {
#if WINDOWS
        _ = missingScripts;
        var bitmaps = new List<Bitmap>();
        try
        {
            for (int i = 0; i < ctx.Pages.Count; i++)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                int pageNum = ctx.Pages[i];
                int prog = ctx.ProgressBase + 10 + (int)((i + 1) * 70.0 / ctx.Pages.Count);
                ctx.OnProgress?.Invoke(prog, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_progress_page", ("page", pageNum), ("current", i + 1), ("total", ctx.Pages.Count)));

                Bitmap bmp = RenderPageToBitmap(ctx.FullPath, pageNum, ctx.Dpi, ctx.Password)
                    ?? throw new InvalidOperationException(ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_page_failed", ("page", pageNum)));
                bitmaps.Add(bmp);
            }

            ctx.CancellationToken.ThrowIfCancellationRequested();
            ctx.OnProgress?.Invoke(ctx.ProgressBase + 85, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_progress_stitching"));

            using var stitched = StitchBitmaps(bitmaps);
            string finalOutputPath = ResolveStitchedOutputPath(ctx.TargetOutputPath, ctx.BaseDir, ctx.BaseFileName, ctx.Format);
            SaveImage(stitched, finalOutputPath, ctx.Format);
        }
        finally
        {
            foreach (var b in bitmaps)
            {
                try
                {
                    b.Dispose();
                }
                catch (Exception) // skipcq: CS-R1008
                {
                    // Best-effort bitmap disposal during cleanup
                }
            }
        }
#else
        var images = new List<IBitmapImage>();
        try
        {
            for (int i = 0; i < ctx.Pages.Count; i++)
            {
                ctx.CancellationToken.ThrowIfCancellationRequested();
                int pageNum = ctx.Pages[i];
                int prog = ctx.ProgressBase + 10 + (int)((i + 1) * 70.0 / ctx.Pages.Count);
                ctx.OnProgress?.Invoke(prog, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_progress_page", ("page", pageNum), ("current", i + 1), ("total", ctx.Pages.Count)));

                PdfPageRenderOutcome outcome = PdfPageRendererProvider.Current.RenderPageAtDpiWithDiagnostics(
                    ctx.FullPath,
                    pageNum,
                    ctx.Dpi,
                    ctx.Password);
                if (outcome.Status == PdfRenderStatus.RendererUnavailable)
                {
                    throw new InvalidOperationException(outcome.ErrorMessage ?? ExecutionLocalizationOptions.Text(ctx.Language, "ui_pdf_renderer_unavailable"));
                }

                IBitmapImage img = outcome.Image
                    ?? throw new InvalidOperationException(ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_page_failed", ("page", pageNum)));
                foreach (MissingGlyphScript script in outcome.MissingScripts)
                {
                    missingScripts.Add(script);
                }
                images.Add(img);
            }

            ctx.CancellationToken.ThrowIfCancellationRequested();
            ctx.OnProgress?.Invoke(ctx.ProgressBase + 85, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_progress_stitching"));

            using IBitmapImage stitched = StitchImagesCrossPlatform(images);
            string finalOutputPath = ResolveStitchedOutputPath(ctx.TargetOutputPath, ctx.BaseDir, ctx.BaseFileName, ctx.Format);
            BitmapServiceProvider.Current.SaveToFile(stitched, finalOutputPath, ResolveClickraImageFormat(ctx.Format), 90, ctx.Language);
        }
        finally
        {
            foreach (IBitmapImage img in images)
            {
                try
                {
                    img.Dispose();
                }
                catch (Exception) // skipcq: CS-R1008
                {
                    // Best-effort bitmap disposal during cleanup
                }
            }
        }
#endif
    }

    private static void ProcessPerPageMode(RenderContext ctx, HashSet<MissingGlyphScript> missingScripts)
    {
        string ext = "." + ctx.Format;
        bool singlePage = ctx.Pages.Count == 1;

        for (int i = 0; i < ctx.Pages.Count; i++)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            int pageNum = ctx.Pages[i];
            int prog = ctx.ProgressBase + 10 + (int)((i + 1) * 85.0 / ctx.Pages.Count);
            ctx.OnProgress?.Invoke(prog, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_progress_saving_page", ("page", pageNum), ("current", i + 1), ("total", ctx.Pages.Count)));

            string outPath = singlePage
                ? ResolveSinglePageOutputPath(ctx, ext)
                : Path.Combine(ctx.BaseDir, $"{ctx.BaseFileName}_page_{pageNum:D3}{ext}");

#if WINDOWS
            _ = missingScripts;
            using Bitmap bmp = RenderPageToBitmap(ctx.FullPath, pageNum, ctx.Dpi, ctx.Password)
                ?? throw new InvalidOperationException(ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_page_failed", ("page", pageNum)));
            SaveImage(bmp, outPath, ctx.Format);
#else
            PdfPageRenderOutcome outcome = PdfPageRendererProvider.Current.RenderPageAtDpiWithDiagnostics(
                ctx.FullPath,
                pageNum,
                ctx.Dpi,
                ctx.Password);
            if (outcome.Status == PdfRenderStatus.RendererUnavailable)
            {
                throw new InvalidOperationException(outcome.ErrorMessage ?? ExecutionLocalizationOptions.Text(ctx.Language, "ui_pdf_renderer_unavailable"));
            }

            using IBitmapImage img = outcome.Image
                ?? throw new InvalidOperationException(ExecutionLocalizationOptions.Text(ctx.Language, "core_to_image_page_failed", ("page", pageNum)));
            foreach (MissingGlyphScript script in outcome.MissingScripts)
            {
                missingScripts.Add(script);
            }
            BitmapServiceProvider.Current.SaveToFile(img, outPath, ResolveClickraImageFormat(ctx.Format), 90, ctx.Language);
#endif
        }
    }

#if !WINDOWS
    private static IBitmapImage StitchImagesCrossPlatform(IReadOnlyList<IBitmapImage> images)
    {
        long totalHeight = images.Sum(static img => (long)img.Height);
        if (totalHeight <= MaxStitchedHeight)
        {
            return BitmapServiceProvider.Current.StitchVertical(images);
        }

        double scale = (double)MaxStitchedHeight / totalHeight;
        var scaled = new List<IBitmapImage>(images.Count);
        try
        {
            foreach (IBitmapImage img in images)
            {
                int w = Math.Max(1, (int)Math.Round(img.Width * scale));
                int h = Math.Max(1, (int)Math.Round(img.Height * scale));
                scaled.Add(BitmapServiceProvider.Current.ResizeHighQuality(img, w, h, preserveDpi: true));
            }
            return BitmapServiceProvider.Current.StitchVertical(scaled);
        }
        finally
        {
            foreach (IBitmapImage s in scaled)
            {
                s.Dispose();
            }
        }
    }

    private static ClickraImageFormat ResolveClickraImageFormat(string format) =>
        PdfToImageOptions.NormalizeFormat(format) switch
        {
            "jpg" => ClickraImageFormat.Jpeg,
            "webp" => ClickraImageFormat.Webp,
            _ => ClickraImageFormat.Png,
        };
#endif

    private static string ResolveSinglePageOutputPath(RenderContext ctx, string ext)
    {
        if (ctx.TargetOutputPath.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
        {
            return ctx.TargetOutputPath;
        }
        return Path.Combine(ctx.BaseDir, $"{ctx.BaseFileName}{ext}");
    }

    private static string ResolveStitchedOutputPath(string targetOutputPath, string baseDir, string baseFileName, string format)
    {
        string ext = "." + format;
        if (targetOutputPath.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
        {
            return targetOutputPath;
        }
        return Path.Combine(baseDir, $"{baseFileName}_stitched{ext}");
    }

    /// <summary>
    /// Renders a single 1-based page of a PDF document to a Bitmap at the requested DPI.
    /// Delegates to the active <see cref="IPdfPageRenderer"/> (<see cref="PdfPageRendererProvider.Current"/>).
    /// </summary>
    public static Bitmap? RenderPageToBitmap(string filePath, int pageNumber1Based, int dpi, string? password = null)
    {
        using IBitmapImage? rendered = PdfPageRendererProvider.Current.RenderPageAtDpi(
            filePath,
            pageNumber1Based,
            dpi,
            password);
        return PdfPageThumbnailRenderer.ToSystemBitmap(rendered);
    }

    /// <summary>Stitches multiple page bitmaps vertically into a single bitmap.</summary>
    public static Bitmap StitchBitmaps(IReadOnlyList<Bitmap> bitmaps)
    {
        if (bitmaps == null || bitmaps.Count == 0)
        {
            throw new ArgumentException("No images provided for stitching.", nameof(bitmaps));
        }
        if (bitmaps.Count == 1)
        {
            var single = new Bitmap(bitmaps[0]);
            if (bitmaps[0].HorizontalResolution > 0 && bitmaps[0].VerticalResolution > 0)
            {
                single.SetResolution(bitmaps[0].HorizontalResolution, bitmaps[0].VerticalResolution);
            }
            return single;
        }

        int maxWidth = bitmaps.Max(b => b.Width);
        long totalHeight = bitmaps.Sum(b => (long)b.Height);
        double scale = totalHeight > MaxStitchedHeight ? (double)MaxStitchedHeight / totalHeight : 1.0;
        int targetWidth = scale < 1.0 ? Math.Max(1, (int)Math.Round(maxWidth * scale)) : maxWidth;
        int targetHeight = scale < 1.0 ? MaxStitchedHeight : (int)totalHeight;

        var stitched = new Bitmap(targetWidth, targetHeight);
        if (bitmaps[0].HorizontalResolution > 0 && bitmaps[0].VerticalResolution > 0)
        {
            stitched.SetResolution(bitmaps[0].HorizontalResolution, bitmaps[0].VerticalResolution);
        }
        using var g = Graphics.FromImage(stitched);
        g.Clear(Color.White);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int currentY = 0;
        foreach (var bmp in bitmaps)
        {
            int h = scale < 1.0 ? (int)Math.Round(bmp.Height * scale) : bmp.Height;
            int w = scale < 1.0 ? (int)Math.Round(bmp.Width * scale) : bmp.Width;
            int x = (targetWidth - w) / 2;
            g.DrawImage(bmp, x, currentY, w, h);
            currentY += h;
        }
        return stitched;
    }

    /// <summary>Saves a Bitmap to the target path according to the resolved format.</summary>
    public static void SaveImage(Bitmap bmp, string outputPath, string format)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(outputPath)) ?? ".";
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string normalized = PdfToImageOptions.NormalizeFormat(format);
        switch (normalized)
        {
            case "jpg":
                SaveJpegWithQuality(bmp, outputPath, 90L);
                break;
            case "webp":
                SaveWebpWithQuality(bmp, outputPath, 90);
                break;
            default:
                bmp.Save(outputPath, ImageFormat.Png);
                break;
        }
    }

    private static void SaveWebpWithQuality(Bitmap image, string outputPath, int quality)
    {
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var ms = new MemoryStream();
        var encoder = new SimpleEncoder();
        encoder.Encode(image, ms, Math.Clamp(quality, 1, 100));
        byte[] bytes = ms.ToArray();
        if (image.HorizontalResolution > 0 && image.VerticalResolution > 0)
        {
            bytes = ImageDpiMetadataHelper.ApplyDpiMetadata(bytes, ClickraImageFormat.Webp, image.HorizontalResolution, image.VerticalResolution);
        }
        System.IO.File.WriteAllBytes(outputPath, bytes);
    }

    private static void SaveJpegWithQuality(Bitmap bmp, string outputPath, long quality)
    {
        ImageCodecInfo? encoder = ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);

        if (encoder == null)
        {
            bmp.Save(outputPath, ImageFormat.Jpeg);
            return;
        }

        using var encoderParams = new EncoderParameters(1);
        encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, quality);
        bmp.Save(outputPath, encoder, encoderParams);
    }

    private static PdfDocument OpenInputDocument(string fullPath, string? password) =>
        string.IsNullOrEmpty(password)
            ? PdfReader.Open(fullPath, PdfDocumentOpenMode.Import)
            : PdfReader.Open(fullPath, password, PdfDocumentOpenMode.Import);
}
