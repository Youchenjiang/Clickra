using System.Text;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.Shared.Layout;
using UglyToad.PdfPig.Content;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>Takes the letters of a page with what their fonts tell about them.</summary>
internal static class GlyphReader
{
    private const double SmallestSize = 1;
    private const char FirstBracketPiece = '\uF8EB';
    private const string BracketPieces = "⎛⎜⎝⎡⎢⎣⎧⎨⎩⎪⎮⎞⎟⎠⎤⎥⎦⎫⎬⎭";
    private const double SamePlace = 0.6;

    private static readonly Regex ItalicName = new(
        "ital|obli|slant|cmti|cmsl|cmmi|cmbxti|[a-z]-it$|(?:bold|cond|md)it$|ti\\d+$|^lin(?:libertine|biolinum)t[bz]?i$|^advot\\w+\\.i$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Bold fonts that don't say so, such as the ones that ACM papers are set in.</summary>
    private static readonly Regex BoldName = new(
        "demi$|demiitalic|heavy|black|^cmb\\d|^lin(?:libertine|biolinum)t[bz]i?$|^advot\\w+\\.b$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex FormulaName = new(
        "^(?:cmmi|cmsy|cmex|cmib|cmbsy|lmmath|lasy|rsfs|eurm|eufm|eusm|msam|msbm|txsy|txex|txmi|pxsy|pxex|pxmi|wasy|stmary|mtmi|mtsy|mtex|mt2)|math|symbol|^esint|^bbm|^dsrom",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex LargeSignName = new(
        "^(?:cmex|txex|pxex|mtex|lmex|esint)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex VectorFontName = new("^(?:cmmi|cmmib|lmmathitalic)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Fonts for program code that the shared rules also take for formulas, or the other way round.</summary>
    private static readonly Regex CodeSignName = new("symbol|math", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static (List<Glyph> Upright, List<Box> Turned) Read(Page page)
    {
        var upright = new List<Glyph>();
        var turned = new List<Box>();
        var styles = new Dictionary<string, GlyphStyles>(StringComparer.Ordinal);
        bool followsSpace = false;
        foreach (Letter letter in page.Letters)
        {
            Box ink = PageGeometry.ToBox(letter.BoundingBox, page.Height);
            string text = ReplaceControlCode(letter.Value, ink);
            if (string.IsNullOrWhiteSpace(text))
            {
                followsSpace = true;
                continue;
            }
            if (letter.TextOrientation != TextOrientation.Horizontal)
                turned.Add(ink);
            else if (letter.PointSize >= SmallestSize && CreateGlyph(letter, text, ink, page, styles, followsSpace) is { } glyph && !IsRepeated(glyph, upright))
                upright.Add(glyph);
            followsSpace = false;
        }
        return (AccentJoiner.Join(upright), turned);
    }

    private static Glyph? CreateGlyph(Letter letter, string value, Box ink, Page page, Dictionary<string, GlyphStyles> styles, bool followsSpace)
    {
        string text = CleanText(value);
        double left = Math.Min(letter.StartBaseLine.X, letter.EndBaseLine.X), right = Math.Max(letter.StartBaseLine.X, letter.EndBaseLine.X);
        double baseline = page.Height - letter.StartBaseLine.Y;
        bool isOnPage = right > 0 && left < page.Width && baseline > 0 && baseline < page.Height + letter.PointSize;
        if (text.Length == 0 || !isOnPage) return null;

        string font = FontUtilities.GetCleanFontName(letter.FontName ?? "");
        if (!styles.TryGetValue(font, out GlyphStyles style))
            styles[font] = style = ReadStyles(font, letter);
        if (DrawingReader.IsWhite(letter.FillColor)) style |= GlyphStyles.White;
        // The arrow over a letter has the place of "~" in the fonts of TeX.
        if (text == "~" && VectorFontName.IsMatch(font)) text = "⃗";
        if (right - left < SmallestSize) right = Math.Max(right, ink.Right);
        return new Glyph(text, left, right, baseline, letter.PointSize, ink, font, style, followsSpace);
    }

    /// <summary>Some PDFs made with TeX name no letter for joined ones and dashes, so their place in the font is all there is.</summary>
    private static string ReplaceControlCode(string value, Box ink)
    {
        if (value.Length != 1 || value[0] >= ' ' || ink.Width < SmallestSize) return value;
        return (int)value[0] switch
        {
            0x0B or 0x1B => "ff",
            0x0C or 0x1C => "fi",
            0x0D or 0x1D => "fl",
            0x0E or 0x1E => "ffi",
            0x0F or 0x1F => "ffl",
            0x15 => "–",
            0x16 => "—",
            _ => value
        };
    }

    /// <summary>Joined letters such as "ﬁ" become separate ones; letters of formulas become plain ones.</summary>
    private static string CleanText(string value)
    {
        bool isPlain = value.All(ch => ch is < '\u00A0' or (> '\u00AD' and < '\uD800'));
        if (isPlain) return FontUtilities.NormalizeMathValue(value).Trim();
        string text = value.Any(ch => ch is >= '\uFB00' and <= '\uFB06' or '\u00A0' or '\uD835') ? value.Normalize(NormalizationForm.FormKC) : value;
        var signs = new StringBuilder(text.Length);
        foreach (char sign in text)
        {
            if (sign is not (>= '\uFE00' and <= '\uFE0F')) signs.Append(ReplacePrivateSign(sign));
        }
        return FontUtilities.NormalizeMathValue(signs.ToString()).Replace('\u00AD', '-').Trim();
    }

    /// <summary>Pieces of tall brackets in fonts that are older than their places in Unicode.</summary>
    private static char ReplacePrivateSign(char sign) =>
        sign is >= FirstBracketPiece and < (char)(FirstBracketPiece + 20) ? BracketPieces[sign - FirstBracketPiece] : sign;

    private static GlyphStyles ReadStyles(string font, Letter letter)
    {
        GlyphStyles styles = GlyphStyles.None;
        if (FontUtilities.IsSourceFontBold(font) || BoldName.IsMatch(font) || letter.FontDetails.IsBold) styles |= GlyphStyles.Bold;
        if (ItalicName.IsMatch(font) || letter.FontDetails.IsItalic) styles |= GlyphStyles.Italic;
        if (FontUtilities.IsMonospaceFont(font) && !CodeSignName.IsMatch(font)) styles |= GlyphStyles.Fixed;
        else if (FormulaName.IsMatch(font)) styles |= GlyphStyles.Formula;
        if (LargeSignName.IsMatch(font)) styles |= GlyphStyles.LargeSigns;
        return styles;
    }

    /// <summary>Some programs draw a letter twice, slightly moved, to make it look bold.</summary>
    private static bool IsRepeated(Glyph glyph, List<Glyph> before)
    {
        for (int i = before.Count - 1; i >= Math.Max(0, before.Count - 2); i--)
        {
            Glyph other = before[i];
            if (other.Text == glyph.Text && Math.Abs(other.Left - glyph.Left) < SamePlace && Math.Abs(other.Baseline - glyph.Baseline) < SamePlace)
                return true;
        }
        return false;
    }
}
