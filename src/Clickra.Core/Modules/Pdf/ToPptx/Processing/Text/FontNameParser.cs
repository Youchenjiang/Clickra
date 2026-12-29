using System.Text;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

/// <summary>Reads the family name and style out of PostScript font names such as ABCDEF+NotoSansTC-Bold.</summary>
internal static partial class FontNameParser
{
    private static readonly string[] StyleWords =
    [
        "extrabold", "ultrabold", "semibold", "demibold", "extralight", "ultralight", "bold", "black",
        "heavy", "light", "medium", "regular", "normal", "thin", "italic", "oblique",
    ];

    private static readonly Dictionary<string, string> KnownFamilies = new(StringComparer.Ordinal)
    {
        ["microsoftjhenghei"] = "Microsoft JhengHei",
        ["microsoftjhengheiui"] = "Microsoft JhengHei UI",
        ["microsoftyahei"] = "Microsoft YaHei",
        ["pmingliu"] = "PMingLiU",
        ["mingliu"] = "MingLiU",
        ["dfkaisb"] = "DFKai-SB",
        ["simsun"] = "SimSun",
        ["simhei"] = "SimHei",
        ["kaiti"] = "KaiTi",
        ["msgothic"] = "MS Gothic",
        ["msmincho"] = "MS Mincho",
        ["malgungothic"] = "Malgun Gothic",
        ["yugothic"] = "Yu Gothic",
        ["meiryo"] = "Meiryo",
        ["timesnewroman"] = "Times New Roman",
    };

    [GeneratedRegex("(PSMT|MT|PS)$", RegexOptions.CultureInvariant)]
    private static partial Regex VendorSuffix();

    [GeneratedRegex("^(.*?CJK)(sc|tc|jp|kr|hk)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CjkRegion();

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", RegexOptions.CultureInvariant)]
    private static partial Regex WordStart();

    public static FontFace Parse(string postScriptName)
    {
        string name = postScriptName[(postScriptName.IndexOf('+') + 1)..];
        (string family, string style) = Split(name);
        family = VendorSuffix().Replace(family, "");
        if (style.Length == 0)
            (family, style) = SplitAttachedStyle(family);

        bool bold = ContainsAny(style, "bold", "black", "heavy");
        bool italic = ContainsAny(style, "italic", "oblique");
        return new FontFace(ReadableFamily(family, name), bold, italic);
    }

    /// <summary>Letters and digits in lower case, for comparing names that are spelled differently.</summary>
    public static string Normalize(string name)
    {
        var kept = new StringBuilder(name.Length);
        foreach (char c in name.Where(char.IsLetterOrDigit))
            kept.Append(char.ToLowerInvariant(c));
        return kept.ToString();
    }

    /// <summary>A normalized name without the weight and slant words at its end.</summary>
    public static string StripStyle(string normalized)
    {
        while (Array.Find(StyleWords, word =>
                   normalized.Length > word.Length + 2 && normalized.EndsWith(word, StringComparison.Ordinal)) is { } style)
        {
            normalized = normalized[..^style.Length];
        }
        return normalized;
    }

    private static (string Family, string Style) Split(string name)
    {
        int dash = name.IndexOf('-');
        // The dash can also be part of the name itself, as in DFKai-SB.
        if (dash > 0 && IsStyle(VendorSuffix().Replace(name[(dash + 1)..], "")))
            return (name[..dash], name[(dash + 1)..]);
        int comma = name.IndexOf(',');
        return comma > 0 ? (name[..comma], name[(comma + 1)..]) : (name, "");
    }

    /// <summary>Finds a style that is written straight after the name, as in MicrosoftJhengHeiBold.</summary>
    private static (string Family, string Style) SplitAttachedStyle(string family)
    {
        string normalized = Normalize(family);
        int styleLength = normalized.Length - StripStyle(normalized).Length;
        return styleLength == 0 ? (family, "") : (family[..^styleLength], family[^styleLength..]);
    }

    private static bool IsStyle(string text)
    {
        string rest = Normalize(text);
        while (rest.Length > 0)
        {
            string? word = Array.Find(StyleWords, candidate => rest.StartsWith(candidate, StringComparison.Ordinal));
            if (word is null)
                return false;
            rest = rest[word.Length..];
        }
        return true;
    }

    private static string ReadableFamily(string family, string fullName)
    {
        if (KnownFamilies.TryGetValue(Normalize(family), out string? known))
            return known;
        family = CjkRegion().Replace(family, match => $"{match.Groups[1].Value} {match.Groups[2].Value.ToUpperInvariant()}");
        string readable = WordStart().Replace(family, " ").Trim();
        return readable.Length > 0 ? readable : fullName;
    }

    private static bool ContainsAny(string text, params string[] words) =>
        Array.Exists(words, word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
}
