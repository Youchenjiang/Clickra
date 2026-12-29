using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Clickra.Core.Modules.Pdf.Translation.Model;
using PdfSharp.Drawing;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfBypassedParagraphRenderer
{
    public static void Render(XGraphics gfx, PdfParagraph para, string targetFontName)
    {
        // AllLetters is the authoritative source-positioned glyph stream
        // for bypassed paragraphs and already includes formula glyphs.
        // Repainting Formulas as well duplicates equations when embedded
        // font control characters prevent exact formula-letter matching.
        if (para.AllLetters.Count == 0)
        {
            DrawFormulas(gfx, para);
            return;
        }

        var formulaLetterKeys = BuildFormulaLetterKeys(para);
        double paragraphRotation = GetRotation(para);
        foreach (var letter in para.AllLetters)
        {
            if (string.IsNullOrWhiteSpace(letter.Value)) continue;
            if (formulaLetterKeys.Contains(FormulaLetterKey(letter))) continue;

            DrawLetter(gfx, para, letter, targetFontName, paragraphRotation);
        }
    }

    private static double GetRotation(PdfParagraph para) => para.TextDirection?.ToString() switch
    {
        "Rotate90" => 90,
        "Rotate180" => 180,
        "Rotate270" => -90,
        _ => 0
    };

    private static void DrawLetter(
        XGraphics gfx, PdfParagraph para, PdfLetter letter, string targetFontName, double paragraphRotation)
    {
        double tableFontSize = para.AverageFontSize > 0 ? para.AverageFontSize : 10;
        double fontSize = para.IsTable ? tableFontSize : letter.FontSize;
        bool cjk = letter.Value.Any(FontUtilities.IsCjkCharacter);
        string drawVal = FontUtilities.NormalizeRenderValue(letter.Value);
        XFont font = SelectGlyphFont(drawVal, cjk
            ? new XFont(targetFontName, fontSize, XFontStyleEx.Regular)
            : FontUtilities.GetMathFont(letter.FontName, fontSize));

        double x = letter.X;
        double y = gfx.PageSize.Height - letter.Y;
        double rotation = Math.Abs(letter.Rotation) > 0.1 ? letter.Rotation : paragraphRotation;
        if (rotation == 0)
        {
            DrawGlyph(new GlyphDrawOptions(gfx, drawVal, font, x, y, letter.IsBold && cjk));
            return;
        }

        // PdfPig reports rotated table labels as individual glyph
        // positions. Draw each glyph around its source baseline;
        // otherwise Java SE/EE labels become upright stacked text
        // and appear to move outside their table cells.
        var state = gfx.Save();
        gfx.TranslateTransform(x, y);
        gfx.RotateTransform(rotation);
        DrawGlyph(new GlyphDrawOptions(gfx, drawVal, font, 0, 0, letter.IsBold && cjk));
        gfx.Restore(state);
    }

    /// <summary>Math symbols and reference marks need a symbol font; everything else keeps its own.</summary>
    private static XFont SelectGlyphFont(string drawVal, XFont font)
    {
        bool isSymbol = drawVal.Length == 1 &&
            (FontUtilities.IsMathOrGreekCharacter(drawVal[0]) || drawVal[0] is '*' or '†' or '‡');
        return isSymbol ? new XFont("Segoe UI Symbol", font.Size, font.Style) : font;
    }

    private readonly record struct GlyphDrawOptions(
        XGraphics Gfx,
        string Text,
        XFont Font,
        double X,
        double Y,
        bool SyntheticBold);

    private static void DrawGlyph(GlyphDrawOptions opts)
    {
        opts.Gfx.DrawString(opts.Text, opts.Font, XBrushes.Black, opts.X, opts.Y);

        // Latin/math source faces use an actual bold XFont. CJK fallback
        // faces are regular-only; duplicate only those glyphs to preserve
        // the source weight without changing their metrics.
        if (opts.SyntheticBold)
            opts.Gfx.DrawString(opts.Text, opts.Font, XBrushes.Black, opts.X + 0.18, opts.Y);
    }

    private static string FormulaLetterKey(PdfLetter letter)
    {
        return $"{letter.X:F2}|{letter.Y:F2}|{letter.Value}";
    }

    internal static int FindFormulaSubsequence(IReadOnlyList<PdfLetter> allLetters, IReadOnlyList<MathLetter> formulaLetters)
    {
        int formulaLength = formulaLetters.Count;
        if (formulaLength == 0) return -1;

        for (int i = 0; i <= allLetters.Count - formulaLength; i++)
        {
            int start = i;
            if (!formulaLetters.Where((letter, j) => allLetters[start + j].Value != letter.Value).Any()) return i;
        }
        return -1;
    }

    private static HashSet<string> BuildFormulaLetterKeys(PdfParagraph para)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var letters in para.Formulas.Select(formula => formula.Letters))
        {
            int startIdx = FindFormulaSubsequence(para.AllLetters, letters);
            if (startIdx >= 0)
                keys.UnionWith(para.AllLetters.Skip(startIdx).Take(letters.Count).Select(FormulaLetterKey));
        }
        return keys;
    }

    private static void DrawFormulas(XGraphics gfx, PdfParagraph para)
    {
        double pageHeight = gfx.PageSize.Height;
        foreach (var letter in para.Formulas.SelectMany(formula => formula.Letters))
        {
            string drawVal = FontUtilities.NormalizeRenderValue(letter.Value);
            XFont font = SelectGlyphFont(drawVal, FontUtilities.GetMathFont(letter.FontName, letter.FontSize));
            gfx.DrawString(drawVal, font, XBrushes.Black, letter.X, pageHeight - letter.Y);
        }
    }
}
