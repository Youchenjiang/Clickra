using System.Drawing;
using Clickra.Core;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Pdf.Print.Application;

public sealed record PrintPageSizesResult(IReadOnlyList<PrintPageSize> SelectedPages, int TotalDocPages)
{
    public void Deconstruct(out IReadOnlyList<PrintPageSize> selectedPages, out int totalDocPages)
    {
        selectedPages = SelectedPages;
        totalDocPages = TotalDocPages;
    }
}

/// <summary>
/// Application query boundary for print preview layout and page rendering.
/// Keeps UI and presentation decoupled from Processing internals.
/// </summary>
public static class PrintPreviewQuery
{
    public static PrintPageSizesResult ReadPageSizes(string file, string? pageRange)
    {
        var allPages = ReadAllPageSizes(file);
        if (allPages.Count == 0)
        {
            return new PrintPageSizesResult(Array.Empty<PrintPageSize>(), 0);
        }

        List<int> pages = PrintLayoutPlanner.ResolvePageNumbers(pageRange, allPages.Count);
        var list = new List<PrintPageSize>(pages.Count);
        foreach (int pageNum in pages)
        {
            if (pageNum >= 1 && pageNum <= allPages.Count)
            {
                list.Add(allPages[pageNum - 1]);
            }
            else
            {
                list.Add(new PrintPageSize(pageNum, 595.28f, 841.89f));
            }
        }

        return new PrintPageSizesResult(list, allPages.Count);
    }

    public static IReadOnlyList<PrintPageSize> ReadAllPageSizes(string file)
    {
        if (string.IsNullOrWhiteSpace(file) || !System.IO.File.Exists(file))
        {
            return Array.Empty<PrintPageSize>();
        }

        int totalDocPages = PdfPageCountQuery.Get(file);
        if (totalDocPages <= 0)
        {
            return Array.Empty<PrintPageSize>();
        }

        var allPageIndices = new List<int>(totalDocPages);
        for (int i = 1; i <= totalDocPages; i++) allPageIndices.Add(i);

        var dimensions = Processing.PdfPrintProcessor.ReadPageDimensions(file, allPageIndices);
        var list = new List<PrintPageSize>(totalDocPages);
        for (int i = 1; i <= totalDocPages; i++)
        {
            if (dimensions.TryGetValue(i, out var dim) && dim.widthPt > 0 && dim.heightPt > 0)
            {
                list.Add(new PrintPageSize(i, dim.widthPt, dim.heightPt));
            }
            else
            {
                list.Add(new PrintPageSize(i, 595.28f, 841.89f));
            }
        }

        return list;
    }

    public static Bitmap? RenderPage(
        string file,
        int pageNumber,
        int widthPx,
        bool darken = false,
        bool grayscale = false,
        string? language = null)
    {
        if (string.IsNullOrWhiteSpace(file) || !System.IO.File.Exists(file) || pageNumber < 1)
        {
            return null;
        }

        string effectiveLang = !string.IsNullOrWhiteSpace(language)
            ? language
            : SettingsController.Language;
        string fontName = LocalizedUiFontSelector.GetTextFontName(effectiveLang);

        Bitmap? bmp = PdfPageThumbnailRenderer.RenderPageFromFile(file, pageNumber, Math.Max(50, widthPx), fontName);
        if (bmp == null)
        {
            return null;
        }

        if (darken)
        {
            PdfContrastEnhancer.Enhance(bmp, PdfContrastEnhancer.DefaultGamma);
        }

        if (grayscale)
        {
            PdfContrastEnhancer.ConvertToGrayscale(bmp);
        }

        return bmp;
    }

    public static PdfPageRenderOutcome RenderPageWithDiagnostics(
        string file,
        int pageNumber,
        int widthPx,
        bool darken = false,
        bool grayscale = false,
        string? language = null)
    {
        if (string.IsNullOrWhiteSpace(file) || !System.IO.File.Exists(file) || pageNumber < 1)
        {
            return new PdfPageRenderOutcome(
                null,
                PdfRenderStatus.Failed,
                new HashSet<MissingGlyphScript>());
        }

        string effectiveLang = !string.IsNullOrWhiteSpace(language)
            ? language
            : SettingsController.Language;
        string fontName = LocalizedUiFontSelector.GetTextFontName(effectiveLang);

        PdfPageRenderOutcome outcome = PdfPageRendererProvider.Current.RenderPageToWidthWithDiagnostics(
            file,
            pageNumber,
            Math.Max(50, widthPx),
            fontName);
        if (outcome.Image is null)
        {
            return outcome;
        }

        if (darken)
        {
            PdfContrastEnhancer.Enhance(outcome.Image, PdfContrastEnhancer.DefaultGamma);
        }

        if (grayscale)
        {
            PdfContrastEnhancer.ConvertToGrayscale(outcome.Image);
        }

        return outcome;
    }

    public sealed record PrintSheetRenderRequest(
        IReadOnlyList<(int PageNumber, PrintRect Cell, PrintRect Page)> Cells,
        float SheetWidthPt,
        float SheetHeightPt,
        int TargetWidthPx,
        string FilePath,
        bool Darken,
        bool Grayscale,
        bool PageBorder);

    public static IBitmapImage? RenderSheetImage(
        PrintSheetRenderRequest request,
        out IReadOnlySet<MissingGlyphScript> missingScripts)
    {
        var (cells, sheetWidthPt, sheetHeightPt, targetWidthPx, filePath, darken, grayscale, pageBorder) = request;
        var missing = new HashSet<MissingGlyphScript>();
        missingScripts = missing;
        if (sheetWidthPt <= 0 || sheetHeightPt <= 0 || targetWidthPx <= 0)
        {
            return null;
        }

        double aspect = sheetHeightPt / sheetWidthPt;
        int w = targetWidthPx;
        int h = Math.Max(1, (int)Math.Round(w * aspect));

#if !WINDOWS
        var info = new SkiaSharp.SKImageInfo(w, h, SkiaSharp.SKColorType.Bgra8888, SkiaSharp.SKAlphaType.Unpremul);
        var canvasBmp = new SkiaSharp.SKBitmap(info);
        using (var canvas = new SkiaSharp.SKCanvas(canvasBmp))
        {
            canvas.Clear(SkiaSharp.SKColors.White);
            using var borderPaint = new SkiaSharp.SKPaint
            {
                Color = new SkiaSharp.SKColor(211, 211, 211),
                Style = SkiaSharp.SKPaintStyle.Stroke,
                StrokeWidth = 1f,
                IsAntialias = true,
            };

            foreach (var (pageNumber, cell, page) in cells)
            {
                double x = page.X / sheetWidthPt * w;
                double y = page.Y / sheetHeightPt * h;
                double pw = page.Width / sheetWidthPt * w;
                double ph = page.Height / sheetHeightPt * h;

                PdfPageRenderOutcome outcome = RenderPageWithDiagnostics(
                    filePath,
                    pageNumber,
                    (int)Math.Max(100, Math.Round(pw)),
                    darken,
                    grayscale);

                foreach (MissingGlyphScript s in outcome.MissingScripts)
                {
                    missing.Add(s);
                }

                using IBitmapImage? pageImg = outcome.Image;
                if (pageImg is SkiaBitmapImage skPage)
                {
                    var destRect = new SkiaSharp.SKRect((float)x, (float)y, (float)(x + pw), (float)(y + ph));
                    using var paint = new SkiaSharp.SKPaint { IsAntialias = true };
                    canvas.DrawBitmap(skPage.Bitmap, destRect, paint);
                }

                if (pageBorder)
                {
                    double cx = cell.X / sheetWidthPt * w;
                    double cy = cell.Y / sheetHeightPt * h;
                    double cw = cell.Width / sheetWidthPt * w;
                    double ch = cell.Height / sheetHeightPt * h;
                    canvas.DrawRect((float)cx, (float)cy, (float)cw, (float)ch, borderPaint);
                }
            }
        }
        return new SkiaBitmapImage(canvasBmp);
#else
        var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            foreach (var (pageNumber, cell, page) in cells)
            {
                double x = page.X / sheetWidthPt * w;
                double y = page.Y / sheetHeightPt * h;
                double pw = page.Width / sheetWidthPt * w;
                double ph = page.Height / sheetHeightPt * h;

                PdfPageRenderOutcome outcome = RenderPageWithDiagnostics(
                    filePath,
                    pageNumber,
                    (int)Math.Max(100, Math.Round(pw)),
                    darken,
                    grayscale);

                foreach (MissingGlyphScript s in outcome.MissingScripts)
                {
                    missing.Add(s);
                }

                using IBitmapImage? pageImg = outcome.Image;
                if (pageImg is WindowsBitmapImage winPage)
                {
                    g.DrawImage(winPage.Bitmap, (float)x, (float)y, (float)pw, (float)ph);
                }
                if (pageBorder)
                {
                    double cx = cell.X / sheetWidthPt * w;
                    double cy = cell.Y / sheetHeightPt * h;
                    double cw = cell.Width / sheetWidthPt * w;
                    double ch = cell.Height / sheetHeightPt * h;
                    using var pen = new Pen(Color.LightGray, 1f);
                    g.DrawRectangle(pen, (float)cx, (float)cy, (float)cw, (float)ch);
                }
            }
        }
        return new WindowsBitmapImage(bmp);
#endif
    }
}
