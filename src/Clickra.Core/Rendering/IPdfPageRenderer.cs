using System;
using System.Collections.Generic;

namespace Clickra.Core.Rendering;

/// <summary>Script families identified when PDF text lacks a glyph in both system and bundled fonts.</summary>
public enum MissingGlyphScript
{
    SimplifiedChinese,
    TraditionalChinese,
    Japanese,
    Korean,
    Other,
}

/// <summary>Outcome status of a single PDF page render call.</summary>
public enum PdfRenderStatus
{
    Success,
    Failed,
    PasswordRequiredOrInvalid,
    RendererUnavailable,
}

/// <summary>Diagnostic result returned by <see cref="IPdfPageRenderer"/> render-with-diagnostics calls.</summary>
public sealed record PdfPageRenderOutcome(
    IBitmapImage? Image,
    PdfRenderStatus Status,
    IReadOnlySet<MissingGlyphScript> MissingScripts,
    int MissingCharacterCount = 0,
    string? ErrorMessage = null)
{
    public bool HasMissingGlyphs => MissingScripts.Count > 0;
}

/// <summary>
/// Platform-neutral PDF page rasterization interface used by pdf2img, split thumbnails,
/// print preview, and print streaming.
/// </summary>
public interface IPdfPageRenderer
{
    /// <summary>Whether the underlying native rendering engine is available on this machine.</summary>
    bool IsAvailable => true;

    /// <summary>Human-readable reason when <see cref="IsAvailable"/> is false.</summary>
    string? UnavailableReason => null;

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

    /// <summary>
    /// Renders a page to the requested pixel width and returns missing-glyph diagnostics.
    /// </summary>
    PdfPageRenderOutcome RenderPageToWidthWithDiagnostics(
        string filePath,
        int pageNumber1Based,
        int targetWidth,
        string fontName,
        string? password = null)
    {
        IBitmapImage? img = RenderPageToWidth(filePath, pageNumber1Based, targetWidth, fontName, password);
        return new PdfPageRenderOutcome(
            img,
            img is not null ? PdfRenderStatus.Success : PdfRenderStatus.Failed,
            EmptyScripts);
    }

    /// <summary>
    /// Renders a page at the requested DPI and returns missing-glyph diagnostics.
    /// </summary>
    PdfPageRenderOutcome RenderPageAtDpiWithDiagnostics(
        string filePath,
        int pageNumber1Based,
        int dpi,
        string? password = null)
    {
        IBitmapImage? img = RenderPageAtDpi(filePath, pageNumber1Based, dpi, password);
        return new PdfPageRenderOutcome(
            img,
            img is not null ? PdfRenderStatus.Success : PdfRenderStatus.Failed,
            EmptyScripts);
    }

    private static readonly IReadOnlySet<MissingGlyphScript> EmptyScripts = new HashSet<MissingGlyphScript>();
}
