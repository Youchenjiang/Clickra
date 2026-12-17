using System;
using System.Collections.Generic;
using Clickra.Core.Processors;

namespace Clickra.Core.Rendering;

/// <summary>
/// Formats localized user-facing warnings when a rendered PDF contains characters
/// whose glyphs are missing from both system fonts and the bundled fallback font.
/// </summary>
public static class MissingGlyphWarningFormatter
{
    public static string FormatFontRecommendationList(string language, IReadOnlySet<MissingGlyphScript> scripts)
    {
        if (scripts is null || scripts.Count == 0)
        {
            return ExecutionLocalizationOptions.Text(language, "core_pdf_missing_glyphs_fonts_other");
        }

        var parts = new List<string>(scripts.Count);
        if (scripts.Contains(MissingGlyphScript.TraditionalChinese))
            parts.Add(ExecutionLocalizationOptions.Text(language, "core_pdf_missing_glyphs_fonts_tc"));
        if (scripts.Contains(MissingGlyphScript.SimplifiedChinese))
            parts.Add(ExecutionLocalizationOptions.Text(language, "core_pdf_missing_glyphs_fonts_sc"));
        if (scripts.Contains(MissingGlyphScript.Japanese))
            parts.Add(ExecutionLocalizationOptions.Text(language, "core_pdf_missing_glyphs_fonts_ja"));
        if (scripts.Contains(MissingGlyphScript.Korean))
            parts.Add(ExecutionLocalizationOptions.Text(language, "core_pdf_missing_glyphs_fonts_ko"));
        if (scripts.Contains(MissingGlyphScript.Other) || parts.Count == 0)
            parts.Add(ExecutionLocalizationOptions.Text(language, "core_pdf_missing_glyphs_fonts_other"));

        string sep = ExecutionLocalizationOptions.Text(language, "ui_list_separator");
        if (string.IsNullOrEmpty(sep) || sep == "ui_list_separator")
        {
            sep = ", ";
        }
        return string.Join(sep, parts);
    }

    public static string FormatToImageCompletionWarning(string language, IReadOnlySet<MissingGlyphScript> scripts)
    {
        string fonts = FormatFontRecommendationList(language, scripts);
        return ExecutionLocalizationOptions.Text(language, "core_to_image_done_missing_glyphs", ("fonts", fonts));
    }

    public static string FormatUiWarning(string language, IReadOnlySet<MissingGlyphScript> scripts)
    {
        string fonts = FormatFontRecommendationList(language, scripts);
        return ExecutionLocalizationOptions.Text(language, "ui_pdf_missing_glyphs_warning", ("fonts", fonts));
    }
}
