using Clickra.Core.Modules.Pdf.Translation.Model;
using System.Text.RegularExpressions;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfParagraphMathClassifier
{
    public static string CleanFontName(string fontName)
    {
        int plusIdx = fontName.IndexOf('+');
        return plusIdx >= 0 && plusIdx < fontName.Length - 1
            ? fontName.Substring(plusIdx + 1)
            : fontName;
    }

    public static bool IsMathWord(Word word) => word.Letters.Any(IsMathLetter);

    public static bool IsMathCharacter(Letter letter, bool isMathWord, double averageFontSize)
    {
        if (letter.Value == "\u2022") return false;

        return IsMathLetter(letter) ||
               (isMathWord && letter.Value != null && letter.PointSize < averageFontSize * 0.79);
    }

    public static bool IsMathLine(TextLine line)
    {
        string text = line.Text.Trim();
        if (Regex.IsMatch(text, @"\(\d+\)\s*$", RegexOptions.None, TimeSpan.FromSeconds(1))) return true;

        if (Regex.IsMatch(text, @"^\s*(?:[•\-*]|\d+[\.\)]|[a-zA-Z][\.\)]|\[\d+\])\s*$", RegexOptions.None, TimeSpan.FromSeconds(1))) return false;

        return line.Words.Where(IsProseWord).Sum(word => word.Letters.Count) <= 2;
    }

    private static bool IsProseWord(Word word)
    {
        if (word.Letters.Count <= 1) return false;

        int nonAlphaCount = word.Letters.Count(l => l.Value.Length > 0 && !char.IsLetter(l.Value[0]));
        return (double)nonAlphaCount / word.Letters.Count <= 0.3 && !IsMathWord(word);
    }

    /// <summary>A letter from a math font, one the PDF gives no character for, or a math symbol.</summary>
    private static bool IsMathLetter(Letter letter)
    {
        if (letter.FontName != null && PdfParagraph.MathFontRegex.IsMatch(CleanFontName(letter.FontName))) return true;
        if (letter.Value == null) return false;

        return letter.Value.StartsWith("(cid:", StringComparison.OrdinalIgnoreCase) ||
               letter.Value.EnumerateRunes().Any(rune => IsMathCodepoint(rune.Value));
    }

    private static readonly (int First, int Last)[] MathCodepointRanges =
    [
        (0x0370, 0x03FF), // Greek
        (0x1F00, 0x1FFF), // Greek extended
        (0x2100, 0x214F), // Letterlike symbols
        (0x2190, 0x21FF), // Arrows
        (0x2200, 0x22FF), // Mathematical operators
        (0x27C0, 0x27EF), // Miscellaneous mathematical symbols A
        (0x27F0, 0x27FF), // Supplemental arrows A
        (0x2900, 0x297F), // Supplemental arrows B
        (0x2980, 0x29FF), // Miscellaneous mathematical symbols B
        (0x2A00, 0x2AFF), // Supplemental mathematical operators
        (0x1D400, 0x1D7FF) // Mathematical alphanumeric symbols
    ];

    private static bool IsMathCodepoint(int codepoint) =>
        Array.Exists(MathCodepointRanges, range => codepoint >= range.First && codepoint <= range.Last);
}
