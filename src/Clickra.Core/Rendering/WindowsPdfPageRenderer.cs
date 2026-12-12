using System;
using System.Drawing;
using System.Globalization;
using System.IO;

#pragma warning disable CA1416 // Validate platform compatibility

namespace Clickra.Core.Rendering;

/// <summary>
/// Windows PDF page renderer wrapping <c>Windows.Data.Pdf</c> with a PdfPig
/// vector/raster overlay fallback when the built-in engine cannot open the file.
/// </summary>
internal sealed class WindowsPdfPageRenderer : IPdfPageRenderer
{
    public static WindowsPdfPageRenderer Instance { get; } = new();

    private WindowsPdfPageRenderer()
    {
    }

    public IBitmapImage? RenderPageToWidth(
        string filePath,
        int pageNumber1Based,
        int targetWidth,
        string fontName,
        string? password = null)
    {
        Bitmap? winBmp = TryRenderWithWindowsPdfByWidth(filePath, pageNumber1Based, targetWidth, password);
        if (winBmp != null)
        {
            return new WindowsBitmapImage(winBmp);
        }

        Bitmap? pigBmp = PdfPageThumbnailRenderer.RenderWithPdfPig(
            filePath,
            pageNumber1Based,
            targetWidth,
            fontName,
            password);
        return pigBmp != null ? new WindowsBitmapImage(pigBmp) : null;
    }

    public IBitmapImage? RenderPageAtDpi(
        string filePath,
        int pageNumber1Based,
        int dpi,
        string? password = null)
    {
        Bitmap? winBmp = TryRenderWithWindowsPdfByDpi(filePath, pageNumber1Based, dpi, password);
        if (winBmp != null)
        {
            return new WindowsBitmapImage(winBmp);
        }

        int targetWidth = (int)Math.Max(120, Math.Round(595.0 * dpi / 72.0));
        string fontName = PdfPageThumbnailRenderer.GetTextFontName(CultureInfo.CurrentUICulture.Name);
        return RenderPageToWidth(filePath, pageNumber1Based, targetWidth, fontName, password);
    }

    private static Bitmap? TryRenderWithWindowsPdfByWidth(
        string filePath,
        int pageNumber1Based,
        int targetWidth,
        string? password)
    {
#if WINDOWS
        try
        {
            string fullPath = Path.GetFullPath(filePath);
            var file = Windows.Storage.StorageFile.GetFileFromPathAsync(fullPath).AsTask().GetAwaiter().GetResult();
            var doc = string.IsNullOrEmpty(password)
                ? Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file).AsTask().GetAwaiter().GetResult()
                : Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file, password).AsTask().GetAwaiter().GetResult();
            if (pageNumber1Based < 1 || pageNumber1Based > (int)doc.PageCount) return null;

            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            doc.GetPage((uint)(pageNumber1Based - 1))
               .RenderToStreamAsync(stream, new Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth = (uint)targetWidth })
               .AsTask().GetAwaiter().GetResult();

            using var ms = stream.AsStreamForRead();
            using var temp = new Bitmap(ms);
            return new Bitmap(temp);
        }
        catch (Exception) // skipcq: CS-R1008
        {
            return null;
        }
#else
        _ = filePath;
        _ = pageNumber1Based;
        _ = targetWidth;
        _ = password;
        return null;
#endif
    }

    private static Bitmap? TryRenderWithWindowsPdfByDpi(
        string filePath,
        int pageNumber1Based,
        int dpi,
        string? password)
    {
#if WINDOWS
        try
        {
            var file = Windows.Storage.StorageFile.GetFileFromPathAsync(filePath).AsTask().GetAwaiter().GetResult();
            var doc = string.IsNullOrEmpty(password)
                ? Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file).AsTask().GetAwaiter().GetResult()
                : Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file, password).AsTask().GetAwaiter().GetResult();

            if (pageNumber1Based < 1 || pageNumber1Based > (int)doc.PageCount) return null;

            using var page = doc.GetPage((uint)(pageNumber1Based - 1));
            uint destWidth = (uint)Math.Max(1, Math.Round(page.Size.Width * (dpi / 72.0)));
            uint destHeight = (uint)Math.Max(1, Math.Round(page.Size.Height * (dpi / 72.0)));

            var renderOptions = new Windows.Data.Pdf.PdfPageRenderOptions
            {
                DestinationWidth = destWidth,
                DestinationHeight = destHeight,
                BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255)
            };

            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            page.RenderToStreamAsync(stream, renderOptions).AsTask().GetAwaiter().GetResult();

            using var ms = stream.AsStreamForRead();
            using var temp = new Bitmap(ms);
            return new Bitmap(temp);
        }
        catch (Exception) // skipcq: CS-R1008
        {
            return null;
        }
#else
        _ = filePath;
        _ = pageNumber1Based;
        _ = dpi;
        _ = password;
        return null;
#endif
    }
}
