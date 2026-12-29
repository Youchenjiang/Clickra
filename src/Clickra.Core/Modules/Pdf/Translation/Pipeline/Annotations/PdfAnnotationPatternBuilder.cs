using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfAnnotationPatternBuilder
{
    public static List<string> BuildAnnotationSearchPatterns(string searchText)
    {
        var patterns = new List<string>();
        if (string.IsNullOrWhiteSpace(searchText)) return patterns;

        string cleanSearch = new string(searchText.Where(c => !char.IsWhiteSpace(c)).ToArray());

        void AddPattern(string pattern)
        {
            if (!string.IsNullOrEmpty(pattern) && !patterns.Contains(pattern))
            {
                patterns.Add(pattern);
            }
        }

        AddCitationPattern(AddPattern, cleanSearch);
        AddRomanNumeralPatterns(AddPattern, cleanSearch);
        AddListingPatterns(AddPattern, cleanSearch);
        AddSectionLetterPattern(AddPattern, cleanSearch);
        AddNumberOrTextPatterns(AddPattern, cleanSearch);
        return patterns;
    }

    /// <summary>`[12]` out of a longer citation text.</summary>
    private static void AddCitationPattern(Action<string> addPattern, string cleanSearch)
    {
        int openBracket = cleanSearch.IndexOf('[');
        int closeBracket = cleanSearch.IndexOf(']');
        if (openBracket >= 0 && closeBracket > openBracket)
        {
            addPattern(cleanSearch.Substring(openBracket, closeBracket - openBracket + 1));
        }
    }

    private static void AddRomanNumeralPatterns(Action<string> addPattern, string cleanSearch)
    {
        string[] romanPatterns = [@"(?:Section\s*)?([IVXLCDM]{2,})\)?", @"^([IVXLCDM]{1,4})[,.]?$"];
        foreach (string romanPattern in romanPatterns)
        {
            var match = Regex.Match(cleanSearch, romanPattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
            if (match.Success) AddRomanSectionPatterns(addPattern, match.Groups[1].Value.ToUpperInvariant());
        }
    }

    /// <summary>`3)`, a reference to a numbered listing.</summary>
    private static void AddListingPatterns(Action<string> addPattern, string cleanSearch)
    {
        if (!IsNumberWithParenthesis(cleanSearch)) return;

        string listingNum = new string(cleanSearch.Where(char.IsDigit).ToArray());
        addPattern(cleanSearch);
        addPattern($"{listingNum})");
        addPattern($"第{listingNum}");
        addPattern($"清單{listingNum}");
        addPattern($"清單 {listingNum}");
    }

    /// <summary>`IV-B`, alone or inside a longer text.</summary>
    private static void AddSectionLetterPattern(Action<string> addPattern, string cleanSearch)
    {
        var section = Regex.Match(
            cleanSearch, @"^([IVXLCDM]+)-([A-Z])\)?[,;.:]?$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        if (!section.Success)
        {
            section = Regex.Match(
                cleanSearch, @"([IVXLCDM]+)-([A-Z])\)?", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        }
        if (section.Success) addPattern($"{section.Groups[1].Value}-{section.Groups[2].Value}");
    }

    private static void AddNumberOrTextPatterns(Action<string> addPattern, string cleanSearch)
    {
        string trimmed = cleanSearch.TrimEnd(')', ',', '.', ';', ':');
        string digitsOnly = new string(cleanSearch.Where(char.IsDigit).ToArray());
        if (digitsOnly.Length is 1 or 2 && trimmed.All(char.IsDigit))
        {
            foreach (string prefix in new[] { "圖", ":圖", "即圖", "表", "Fig.", "Figure", "Table" })
            {
                addPattern(prefix + digitsOnly);
                addPattern(prefix + digitsOnly + ")");
            }
            if (cleanSearch.Contains(')')) addPattern(digitsOnly + ")");
            return;
        }

        addPattern(trimmed);
        addPattern(cleanSearch);

        string romanOrDigits = new string(
            cleanSearch.Where(c => char.IsDigit(c) || "IVXLCDMivxlcdm".Contains(c)).ToArray());
        bool isBareNumber = cleanSearch.Length <= 3 &&
            romanOrDigits.Length == cleanSearch.TrimEnd(')', ',', '.').Length;
        if (romanOrDigits.Length >= 2 || isBareNumber) addPattern(romanOrDigits);
    }

    private static bool IsNumberWithParenthesis(string text) =>
        Regex.IsMatch(text, @"^\d+\)$", RegexOptions.None, TimeSpan.FromSeconds(1));

    public static bool CharEqualsNormalized(char c1, char c2)
    {
        if (c1 == c2) return true;
        if (char.ToUpperInvariant(c1) == char.ToUpperInvariant(c2)) return true;
        return false;
    }

    public static bool IsRomanNumeralPattern(string pattern)
    {
        if (string.IsNullOrEmpty(pattern)) return false;
        string stripped = pattern.TrimStart('第').Trim();
        return stripped.Length >= 1 && stripped.Length <= 6 &&
            stripped.All("IVXLCDMivxlcdm".Contains);
    }

    public static bool PrefersVerticalAlignment(string pattern)
    {
        return pattern.StartsWith("圖", StringComparison.Ordinal) ||
            pattern.StartsWith(":圖", StringComparison.Ordinal) ||
            pattern.StartsWith("即圖", StringComparison.Ordinal) ||
            pattern.StartsWith("表", StringComparison.Ordinal) ||
            IsRomanNumeralPattern(pattern);
    }

    public static string ExtractRomanSectionNumeral(string searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText)) return "";

        string clean = new string(searchText.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (clean.Length == 0) return "";

        var sectionRoman = Regex.Match(
            clean,
            @"Section\s*([IVXLCDM]+)\)?",
            RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1));
        if (sectionRoman.Success)
        {
            return sectionRoman.Groups[1].Value.ToUpperInvariant();
        }

        var embeddedRoman = Regex.Match(
            clean,
            @"([IVXLCDM]{2,})\)?",
            RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1));
        if (embeddedRoman.Success && clean.Length <= 12)
        {
            return embeddedRoman.Groups[1].Value.ToUpperInvariant();
        }

        return "";
    }

    public static string NormalizeAnnotationSearchText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;

        string clean = new string(raw.Where(c => !char.IsWhiteSpace(c)).ToArray());
        bool isShort = clean.Length <= 8;

        var citation = Regex.Match(clean, @"\[\d+\]", RegexOptions.None, TimeSpan.FromSeconds(1));
        if (citation.Success) return citation.Value;

        return ExtractRomanNumeral(clean, @"Table\s*([IVXLCDM]+)") ??
            ExtractRomanNumeral(clean, @"Section\s*([IVXLCDM]+)\)?") ??
            (isShort ? ExtractShortRomanNumeral(clean) : null) ??
            ExtractSectionLetter(clean) ??
            ExtractFigureNumber(clean) ??
            (IsNumberWithParenthesis(clean) ? clean : null) ??
            (isShort ? ExtractLoneDigit(clean) : null) ??
            raw.Trim();
    }

    private static string? ExtractRomanNumeral(string clean, string pattern)
    {
        var match = Regex.Match(clean, pattern, RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    private static string? ExtractShortRomanNumeral(string clean) =>
        ExtractRomanNumeral(clean, @"([IVXLCDM]{2,})\)?") ??
        ExtractRomanNumeral(clean, @"^([IVXLCDM]{1,4})(?![IVXLCDM])");

    private static string? ExtractSectionLetter(string clean)
    {
        var section = Regex.Match(
            clean, @"([IVXLCDM]+)-([A-Z])\)?\.?", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        if (!section.Success) return null;

        string core = $"{section.Groups[1].Value}-{section.Groups[2].Value}";
        return clean.Contains(core + ")", StringComparison.OrdinalIgnoreCase) ? core + ")" : core;
    }

    private static string? ExtractFigureNumber(string clean)
    {
        var figure = Regex.Match(
            clean, @"(?:Figure|Fig\.?|圖)(\d+)\)?", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));
        if (!figure.Success) return null;

        string number = figure.Groups[1].Value;
        return clean.Contains(number + ")", StringComparison.Ordinal) ? number + ")" : number;
    }

    private static string? ExtractLoneDigit(string clean)
    {
        var digit = Regex.Match(clean, @"(?<!\d)(\d)\)?(?!\d)", RegexOptions.None, TimeSpan.FromSeconds(1));
        return digit.Success ? digit.Value : null;
    }

    public static string RomanToChineseSectionNumeral(string roman)
    {
        if (string.IsNullOrEmpty(roman)) return "";
        return roman.ToUpperInvariant() switch
        {
            "I" => "一",
            "II" => "二",
            "III" => "三",
            "IV" => "四",
            "V" => "五",
            "VI" => "六",
            "VII" => "七",
            "VIII" => "八",
            "IX" => "九",
            "X" => "十",
            _ => ""
        };
    }

    private static void AddRomanSectionPatterns(Action<string> addPattern, string roman)
    {
        addPattern(roman);
        addPattern($"第{roman}");
        addPattern($"第 {roman}");
        addPattern($"表{roman}");
        addPattern($"表 {roman}");

        string chinese = RomanToChineseSectionNumeral(roman);
        if (!string.IsNullOrEmpty(chinese))
        {
            addPattern($"第{chinese}");
            addPattern(chinese);
            addPattern($"表{chinese}");
        }
    }
}
