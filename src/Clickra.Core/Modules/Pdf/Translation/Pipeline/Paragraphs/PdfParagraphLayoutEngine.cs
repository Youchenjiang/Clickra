using System;
using System.Collections.Generic;
using Clickra.Core.Modules.Pdf.Translation.Model;
using PdfSharp.Drawing;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfParagraphLayoutEngine
{
    public static List<string> TokenizeTranslatedText(string text)
    {
        var tokens = new List<string>();
        int wordStart = 0;
        int i = 0;
        while (i < text.Length)
        {
            int length = GetSeparateTokenLength(text, i);
            if (length == 0)
            {
                i++;
                continue;
            }

            if (i > wordStart) tokens.Add(text[wordStart..i]);
            tokens.Add(text[i] is '\n' or '\r' ? "\n" : text.Substring(i, length));
            i += length;
            wordStart = i;
        }
        if (text.Length > wordStart) tokens.Add(text[wordStart..]);
        return tokens;
    }

    /// <summary>Length of a token that never joins its neighbors: a style tag, a formula mark, a line
    /// break, a space or a CJK character. Zero when the character is part of an ordinary word.</summary>
    private static int GetSeparateTokenLength(string text, int index)
    {
        ReadOnlySpan<char> rest = text.AsSpan(index);
        if (rest.StartsWith("{b}")) return 3;
        if (rest.StartsWith("{/b}")) return 4;
        if (rest.StartsWith("{v") && rest.Length > 2)
        {
            int end = rest.IndexOf('}');
            if (end >= 0) return end + 1;
        }
        if (rest.StartsWith("\r\n")) return 2;

        char c = rest[0];
        bool standsAlone = c is '\n' or '\r' or ' ' ||
            FontUtilities.IsCjkCharacter(c) || FontUtilities.IsLatinExtendedOrSymbol(c);
        return standsAlone ? 1 : 0;
    }

    public static List<PdfLayoutRow> LayoutParagraph(List<string> tokens, XFont font, List<MathFormula> formulas, double maxWidth, double fontSize, double averageFontSize, XGraphics gfx)
    {
        var builder = new RowBuilder(maxWidth);
        foreach (var token in tokens)
        {
            if (token == "\n")
            {
                builder.StartRow();
            }
            else if (token is "{b}" or "{/b}")
            {
                builder.AddStyleMarker(token);
            }
            else
            {
                var measured = MeasureTokenWidth(new TokenMeasureOptions(token, font, formulas, fontSize, averageFontSize, gfx));
                AddMeasuredToken(builder, token, measured, font, gfx);
            }
        }
        return builder.Finish();
    }

    private static void AddMeasuredToken(
        RowBuilder builder, string token, MeasuredTokenInfo measured, XFont font, XGraphics gfx)
    {
        if (measured.Width > builder.MaxWidth && !measured.IsFormula)
        {
            var parts = SplitAfterBreakCharacters(token);
            if (parts.Count > 1)
            {
                foreach (string part in parts)
                {
                    double width = gfx.MeasureString(FontUtilities.NormalizeMathValue(part), font).Width;
                    builder.Add(new PdfLayoutElement { Text = part, IsFormula = false, FormulaId = -1, Width = width });
                }
                return;
            }
        }

        // A space that would open a new row is left out.
        if (token == " " && builder.NeedsNewRowFor(measured.Width))
        {
            builder.StartRow();
            return;
        }

        builder.Add(new PdfLayoutElement
        {
            Text = token,
            IsFormula = measured.IsFormula,
            FormulaId = measured.FormulaId,
            Width = measured.Width
        });
    }

    /// <summary>Fills rows from left to right and opens a new one when the next element does not fit.</summary>
    private sealed class RowBuilder(double maxWidth)
    {
        private readonly List<PdfLayoutRow> _rows = [];
        private PdfLayoutRow _current = new();
        private double _x;

        public double MaxWidth { get; } = maxWidth;

        public bool NeedsNewRowFor(double width) => _x + width > MaxWidth && _current.Elements.Count > 0;

        public void StartRow()
        {
            _rows.Add(_current);
            _current = new PdfLayoutRow();
            _x = 0;
        }

        public void AddStyleMarker(string token) => _current.Elements.Add(new PdfLayoutElement
        {
            Text = token,
            IsStyleMarker = true,
            StyleBold = token == "{b}",
            Width = 0
        });

        public void Add(PdfLayoutElement element)
        {
            if (NeedsNewRowFor(element.Width)) StartRow();
            _current.Elements.Add(element);
            _x += element.Width;
        }

        public List<PdfLayoutRow> Finish()
        {
            if (_current.Elements.Count > 0) _rows.Add(_current);
            return _rows;
        }
    }

    private readonly record struct TokenMeasureOptions(
        string Token,
        XFont Font,
        List<MathFormula> Formulas,
        double FontSize,
        double AverageFontSize,
        XGraphics Gfx);

    private readonly record struct MeasuredTokenInfo(
        bool IsFormula,
        int FormulaId,
        double Width);

    private static MeasuredTokenInfo MeasureTokenWidth(TokenMeasureOptions opts)
    {
        bool isFormula = opts.Token.StartsWith("{v") && opts.Token.EndsWith('}');
        if (isFormula)
        {
            if (int.TryParse(opts.Token.Substring(2, opts.Token.Length - 3), out int formulaId) && formulaId >= 0 && formulaId < opts.Formulas.Count)
            {
                var formula = opts.Formulas[formulaId];
                double formulaScale = opts.FontSize / opts.AverageFontSize;
                return new MeasuredTokenInfo(true, formulaId, formula.Width * formulaScale);
            }
            return new MeasuredTokenInfo(false, -1, opts.Gfx.MeasureString(FontUtilities.NormalizeMathValue(opts.Token), opts.Font).Width);
        }

        if (opts.Token == " ")
        {
            return new MeasuredTokenInfo(false, -1, opts.Gfx.MeasureString(" ", opts.Font).Width);
        }

        if (opts.Token.Length == 1 && FontUtilities.IsLatinExtendedOrSymbol(opts.Token[0]))
        {
            char c = opts.Token[0];
            string fontName;
            if (c >= 0x0080 && c <= 0x024F)
            {
                fontName = opts.Font.FontFamily.Name.Contains("Courier") ? "Courier New" : "Arial";
            }
            else
            {
                fontName = "Segoe UI Symbol";
            }
            XFont fallbackFont = new(fontName, opts.Font.Size, opts.Font.Style);
            return new MeasuredTokenInfo(false, -1, opts.Gfx.MeasureString(FontUtilities.NormalizeMathValue(opts.Token), fallbackFont).Width);
        }

        return new MeasuredTokenInfo(false, -1, opts.Gfx.MeasureString(FontUtilities.NormalizeMathValue(opts.Token), opts.Font).Width);
    }

    /// <summary>Splits a long address or name after each character a line may break at.</summary>
    private static List<string> SplitAfterBreakCharacters(string token)
    {
        var parts = new List<string>();
        int start = 0;
        for (int i = 0; i < token.Length; i++)
        {
            if (token[i] is not ('/' or '-' or '.' or '_' or '=')) continue;

            parts.Add(token[start..(i + 1)]);
            start = i + 1;
        }
        if (start < token.Length) parts.Add(token[start..]);
        return parts;
    }
}
