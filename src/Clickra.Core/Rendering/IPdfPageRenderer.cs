namespace Clickra.Core.Rendering;

/// <summary>
/// Platform-neutral PDF page rasterization interface used by pdf2img, split thumbnails,
/// print preview, and print streaming.
/// </summary>
public interface IPdfPageRenderer
{
    /// <summary>
    /// Renders a single 1-based page at the requested target pixel width, preserving aspect ratio.
    /// Returns null when the document or page cannot be rendered.
    /// </summary>
    IBitmapImage? RenderPageToWidth(
        string filePath,
        int pageNumber1Based,
        int targetWidth,
        string fontName,
        string? password = null);

    /// <summary>
    /// Renders a single 1-based page at the requested DPI (points * dpi / 72).
    /// Returns null when the document or page cannot be rendered.
    /// </summary>
    IBitmapImage? RenderPageAtDpi(
        string filePath,
        int pageNumber1Based,
        int dpi,
        string? password = null);
}
