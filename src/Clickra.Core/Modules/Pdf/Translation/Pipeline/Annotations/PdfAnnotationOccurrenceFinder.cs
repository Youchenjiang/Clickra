using System.Collections.Generic;
using System.Linq;
using Clickra.Core.Modules.Pdf.Translation.Model;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfAnnotationOccurrenceFinder
{
    public static List<List<RenderedChar>> FindSectionRomanOccurrences(
        List<RenderedChar> cleanRendered,
        string roman)
    {
        var occurrences = new List<List<RenderedChar>>();
        if (string.IsNullOrEmpty(roman)) return occurrences;

        for (int i = 0; i < cleanRendered.Count; i++)
        {
            if (cleanRendered[i].Character != '第') continue;

            int numeralStart = SkipWhile(cleanRendered, i + 1, c => c == ' ');
            if (MatchesAt(cleanRendered, numeralStart, roman, ignoreCase: true))
                occurrences.Add(cleanRendered.GetRange(numeralStart, roman.Length));
        }
        if (occurrences.Count > 0) return occurrences;

        occurrences.AddRange(FindTextOccurrences(cleanRendered, roman));
        if (occurrences.Count > 0) return occurrences;

        string chinese = PdfAnnotationPatternBuilder.RomanToChineseSectionNumeral(roman);
        if (string.IsNullOrEmpty(chinese)) return occurrences;

        for (int i = 0; i < cleanRendered.Count; i++)
        {
            if (MatchesAt(cleanRendered, i, chinese, ignoreCase: false))
                occurrences.Add(cleanRendered.GetRange(i, chinese.Length));
        }
        return occurrences;
    }

    public static List<List<RenderedChar>> FindFigureRefOccurrences(
        List<RenderedChar> cleanRendered,
        string digits,
        bool includeClosingParen)
    {
        var occurrences = new List<List<RenderedChar>>();
        if (string.IsNullOrEmpty(digits)) return occurrences;

        for (int i = 0; i < cleanRendered.Count; i++)
        {
            // `Fig. 2`, `Figure 2(c)` and their translated `圖2` forms
            // share the same exact-number span below.
            if (!IsChineseFigurePrefix(cleanRendered, i, out int digitStart) &&
                !IsEnglishFigurePrefix(cleanRendered, i, out digitStart))
            {
                continue;
            }
            if (!MatchesAt(cleanRendered, digitStart, digits, ignoreCase: false)) continue;

            int end = digitStart + digits.Length;
            if (includeClosingParen)
            {
                int closing = cleanRendered.FindIndex(end, c => c.Character == ')');
                if (closing >= 0) end = closing + 1;
            }

            // The source PDF link rectangle normally covers the figure
            // number only (for example the `2` in `Fig. 2(c)`), not the
            // translated label prefix. Returning the prefix here made a
            // tiny source link expand to the whole `圖 2` label after
            // translation and also made reflowed references look like
            // paragraph-wide links. Keep the exact digit/suffix span.
            occurrences.Add(cleanRendered.GetRange(digitStart, end - digitStart));
        }

        return occurrences;
    }

    private static bool IsChineseFigurePrefix(List<RenderedChar> chars, int start, out int digitStart)
    {
        digitStart = start;
        if (!IsChineseFigureSign(chars[start].Character)) return false;

        digitStart = SkipWhile(chars, start + 1, c => c is ':' or '：');
        return true;
    }

    private static bool IsChineseFigureSign(char c) => c is '圖' or '图';

    private static bool IsEnglishFigurePrefix(
        List<RenderedChar> chars,
        int start,
        out int digitStart)
    {
        digitStart = start;
        if (start + 2 >= chars.Count ||
            chars[start].Character != 'F' ||
            char.ToLowerInvariant(chars[start + 1].Character) != 'i' ||
            char.ToLowerInvariant(chars[start + 2].Character) != 'g')
        {
            return false;
        }

        int cursor = start + 3;
        if (cursor < chars.Count && chars[cursor].Character == 'u')
        {
            if (cursor + 2 >= chars.Count ||
                char.ToLowerInvariant(chars[cursor + 1].Character) != 'r' ||
                char.ToLowerInvariant(chars[cursor + 2].Character) != 'e')
            {
                return false;
            }
            cursor += 3;
        }
        if (cursor < chars.Count && chars[cursor].Character == '.') cursor++;
        digitStart = cursor;
        return digitStart < chars.Count && char.IsDigit(chars[digitStart].Character);
    }

    public static List<List<RenderedChar>> FindTextOccurrences(List<RenderedChar> cleanRendered, string cleanSearch)
    {
        var occurrences = new List<List<RenderedChar>>();
        if (string.IsNullOrEmpty(cleanSearch)) return occurrences;

        bool requireDigitBoundary = cleanSearch.All(c => char.IsDigit(c) || c == ')') &&
            cleanSearch.Any(char.IsDigit);
        bool requireRomanBoundary = PdfAnnotationPatternBuilder.IsRomanNumeralPattern(cleanSearch);

        for (int i = 0; i <= cleanRendered.Count - cleanSearch.Length; i++)
        {
            bool standsAlone =
                (!requireDigitBoundary || IsStandaloneDigitOccurrence(cleanRendered, i, cleanSearch.Length)) &&
                (!requireRomanBoundary || IsStandaloneRomanOccurrence(cleanRendered, i, cleanSearch.Length));
            if (standsAlone && MatchesAt(cleanRendered, i, cleanSearch, ignoreCase: true))
                occurrences.Add(cleanRendered.GetRange(i, cleanSearch.Length));
        }

        return occurrences;
    }

    public static List<List<RenderedChar>> FindLooseFigureDigitOccurrences(
        List<RenderedChar> cleanRendered,
        string digits)
    {
        var occurrences = new List<List<RenderedChar>>();
        if (string.IsNullOrEmpty(digits)) return occurrences;

        for (int i = 0; i < cleanRendered.Count; i++)
        {
            if (!char.IsDigit(cleanRendered[i].Character) ||
                !IsStandaloneDigitOccurrence(cleanRendered, i, 1) ||
                !MatchesAt(cleanRendered, i, digits, ignoreCase: false))
            {
                continue;
            }

            int figStart = FindFigureSignBefore(cleanRendered, i);
            occurrences.Add(cleanRendered.GetRange(figStart, i + digits.Length - figStart));
        }

        return occurrences;
    }

    /// <summary>Position of a figure sign shortly before a number, or of the number itself when there is none.</summary>
    private static int FindFigureSignBefore(List<RenderedChar> chars, int digitStart)
    {
        for (int i = digitStart - 1; i >= 0 && i >= digitStart - 6; i--)
        {
            char c = chars[i].Character;
            if (IsChineseFigureSign(c)) return i;
            if (!char.IsPunctuation(c) && c != '即') break;
        }
        return digitStart;
    }

    private static int SkipWhile(List<RenderedChar> chars, int start, Predicate<char> skip)
    {
        while (start < chars.Count && skip(chars[start].Character)) start++;
        return start;
    }

    private static bool MatchesAt(List<RenderedChar> chars, int start, string text, bool ignoreCase)
    {
        if (start + text.Length > chars.Count) return false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = chars[start + i].Character;
            bool same = ignoreCase ? PdfAnnotationPatternBuilder.CharEqualsNormalized(c, text[i]) : c == text[i];
            if (!same) return false;
        }
        return true;
    }

    private static bool IsStandaloneDigitOccurrence(List<RenderedChar> chars, int start, int length)
    {
        if (start > 0 && char.IsDigit(chars[start - 1].Character)) return false;
        int end = start + length;
        if (end < chars.Count && char.IsDigit(chars[end].Character)) return false;
        return true;
    }

    private static bool IsStandaloneRomanOccurrence(List<RenderedChar> chars, int start, int length)
    {
        if (start > 0)
        {
            char prev = chars[start - 1].Character;
            if (char.IsLetter(prev) && prev < 128) return false;
        }
        int end = start + length;
        if (end < chars.Count)
        {
            char next = chars[end].Character;
            if (char.IsLetter(next) && next < 128) return false;
        }
        return true;
    }
}
