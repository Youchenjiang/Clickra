using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>Rough proportions of common fonts, as shares of the font size.</summary>
internal static class TextMetrics
{
    private const string TallLetters = "bdfhklt([{|/\\!?$%&#@";
    private const string LowLetters = "gjpqy";
    private const string NarrowLetters = "il.,:;'|!";

    /// <summary>The font size and baseline that fit letters whose ink reaches from top to bottom.</summary>
    public static (double Size, double Baseline)? Measure(string text, double inkTop, double inkBottom, double inkWidth)
    {
        double height = Math.Max(inkBottom - inkTop, 1);
        if (text.Any(CharacterFixer.IsEastAsian))
        {
            // Flat characters such as the Chinese "one" are as wide as the others, but not as high.
            double size = Math.Max(height, text.Length == 1 ? inkWidth : 0) / 0.90;
            return (size, (inkTop + inkBottom) / 2 + 0.37 * size);
        }
        if (text.All(c => !char.IsLetterOrDigit(c)))
            return null;
        double above = text.Any(c => char.IsUpper(c) || char.IsDigit(c) || TallLetters.Contains(c)) ? 0.72 : 0.53;
        double below = text.Any(LowLetters.Contains) ? 0.21 : 0;
        double fontSize = height / (above + below);
        return (fontSize, inkBottom - below * fontSize);
    }

    /// <summary>The usual width of the text.</summary>
    public static double Width(string text) => text.Sum(Width);

    private static double Width(char c)
    {
        if (CharacterFixer.IsEastAsian(c))
            return 1;
        if (c == ' ' || NarrowLetters.Contains(c))
            return 0.28;
        return char.IsUpper(c) || c is 'm' or 'w' or '@' or '%' ? 0.72 : 0.56;
    }
}
