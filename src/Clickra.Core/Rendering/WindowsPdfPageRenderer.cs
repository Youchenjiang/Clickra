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

        int targetWidth = (int)Math.Max(1, Math.Round(595.0 * dpi / 72.0));
        string fontName = PdfPageThumbnailRenderer.GetTextFontName(CultureInfo.CurrentUICulture.Name);
        IBitmapImage? fallback = RenderPageToWidth(filePath, pageNumber1Based, targetWidth, fontName, password);
        if (fallback is WindowsBitmapImage winFallback)
        {
            winFallback.Bitmap.SetResolution(dpi, dpi);
        }
        return fallback;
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
            // PdfPage.Size is in device-independent pixels (1/96 inch), so convert via dpi / 96.0
            // to match round(pt * dpi / 72.0) across all platforms.
            int targetWidth = Math.Max(1, (int)Math.Round(page.Size.Width * (dpi / 96.0)));
            int targetHeight = Math.Max(1, (int)Math.Round(page.Size.Height * (dpi / 96.0)));

            var renderOptions = new Windows.Data.Pdf.PdfPageRenderOptions
            {
                DestinationWidth = (uint)targetWidth,
                DestinationHeight = (uint)targetHeight,
                BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255)
            };

            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            page.RenderToStreamAsync(stream, renderOptions).AsTask().GetAwaiter().GetResult();

            using var ms = stream.AsStreamForRead();
            using var temp = new Bitmap(ms);
            Bitmap result;
            if (temp.Width == targetWidth && temp.Height == targetHeight)
            {
                result = new Bitmap(temp);
            }
            else
            {
                // On high-DPI displays (e.g. 125% / 140% / 150%), WinRT RenderToStreamAsync scales
                // DestinationWidth/Height by the display scale factor; normalize back to exact pixels.
                result = new Bitmap(targetWidth, targetHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var g = Graphics.FromImage(result);
                g.Clear(Color.White);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                g.DrawImage(temp, new Rectangle(0, 0, targetWidth, targetHeight), 0, 0, temp.Width, temp.Height, GraphicsUnit.Pixel);
            }

            result.SetResolution(dpi, dpi);
            return result;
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
