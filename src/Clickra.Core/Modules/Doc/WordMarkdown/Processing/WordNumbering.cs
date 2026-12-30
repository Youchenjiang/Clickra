using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>The number or bullet in front of a paragraph, which Word counts and draws by itself.</summary>
/// <param name="ListId">The definition that the list shares with those that count on from it.</param>
/// <param name="Text">What Word shows, such as "2." or "第三章". Empty for a bullet.</param>
/// <param name="Value">The number alone.</param>
/// <param name="FitsMarkdown">Whether a numbered list in Markdown shows the same, or nearly so.</param>
internal sealed record WordNumber(string ListId, int Level, bool IsBullet, string Text, int Value, bool FitsMarkdown);

/// <summary>Counts the numbered paragraphs of a document from its first to its last.</summary>
internal sealed class WordNumbering
{
    private const int LevelCount = 9;

    private static readonly Regex Placeholder = new("%([1-9])", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex PlainNumber = new(@"^\(?%[1-9][.)]?$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private const string DefinitionId = "abstractNumId";
    private const string DecimalFormat = "decimal";

    private readonly Dictionary<string, XElement> _definitions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, XElement> _lists = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int?[]> _counters = new(StringComparer.Ordinal);
    private readonly HashSet<(string List, int Level)> _started = [];

    public WordNumbering(XElement? root)
    {
        foreach (XElement definition in root.Children("abstractNum"))
            _definitions.TryAdd(definition.Attr(DefinitionId) ?? "", definition);
        foreach (XElement list in root.Children("num"))
            _lists.TryAdd(list.Attr("numId") ?? "", list);
    }

    /// <summary>Counts one paragraph. Returns null when it has no number or bullet.</summary>
    public WordNumber? Next(XElement? numberProperties)
    {
        string? listId = numberProperties.Val("numId");
        int level = Math.Clamp(numberProperties.Val("ilvl").ToInt() ?? 0, 0, LevelCount - 1);
        if (listId is null or "0" || !_lists.TryGetValue(listId, out XElement? list)) return null;
        if (FindDefinition(list) is not { } definition || FindLevel(list, definition, level) is not { } format) return null;

        string definitionId = definition.Attr(DefinitionId) ?? "";
        string numberFormat = format.Val("numFmt") ?? DecimalFormat;
        if (numberFormat == "bullet")
        {
            // A bullet that is only a space marks one more paragraph of the item above it.
            bool isBlank = string.IsNullOrWhiteSpace(format.Val("lvlText")) && format.Child("lvlPicBulletId") is null;
            return isBlank ? null : new WordNumber(definitionId, level, IsBullet: true, "", 0, FitsMarkdown: true);
        }

        int?[] counters = Count(listId, list, definition, level);
        string pattern = format.Val("lvlText") ?? "";
        // "Legal" numbers show the levels above in digits: 1.1 below 第一章.
        bool isLegal = format.Switch("isLgl") == true;
        string text = Placeholder.Replace(pattern, match => FormatLevel(match.Groups[1].Value[0] - '1'));
        if (text.Trim().Length == 0) return null;
        return new WordNumber(definitionId, level, IsBullet: false, text, counters[level] ?? 1, PlainNumber.IsMatch(pattern) && IsPlainFormat(numberFormat));

        string FormatLevel(int shown)
        {
            int value = counters[shown] ?? StartOf(list, definition, shown);
            string shownFormat = FindLevel(list, definition, shown).Val("numFmt") ?? DecimalFormat;
            return FormatNumber(value, isLegal ? DecimalFormat : shownFormat);
        }
    }

    /// <summary>Indent that the list gives to its paragraphs, in twentieths of a point.</summary>
    public XElement? FindIndent(XElement? numberProperties)
    {
        if (numberProperties.Val("numId") is not { } listId || !_lists.TryGetValue(listId, out XElement? list)) return null;
        int level = Math.Clamp(numberProperties.Val("ilvl").ToInt() ?? 0, 0, LevelCount - 1);
        return FindDefinition(list) is { } definition ? FindLevel(list, definition, level).Child("pPr").Child("ind") : null;
    }

    private int?[] Count(string listId, XElement list, XElement definition, int level)
    {
        // Lists with one definition count on from each other, unless a list says where it starts.
        string key = definition.Attr(DefinitionId) ?? "";
        if (!_counters.TryGetValue(key, out int?[]? counters)) _counters[key] = counters = new int?[LevelCount];
        int? restart = _started.Add((listId, level)) ? FindOverride(list, level).Val("startOverride").ToInt() : null;
        counters[level] = restart ?? (counters[level] + 1) ?? StartOf(list, definition, level);
        for (int deeper = level + 1; deeper < LevelCount; deeper++) counters[deeper] = null;
        return counters;
    }

    private static int StartOf(XElement list, XElement definition, int level) =>
        FindLevel(list, definition, level).Val("start").ToInt() ?? 1;

    private XElement? FindDefinition(XElement list)
    {
        if (!_definitions.TryGetValue(list.Val(DefinitionId) ?? "", out XElement? definition)) return null;
        // A list style: another definition holds the levels.
        return definition.Val("numStyleLink") is { } styleLink
            ? _definitions.Values.FirstOrDefault(other => other.Val("styleLink") == styleLink) ?? definition
            : definition;
    }

    private static XElement? FindLevel(XElement list, XElement definition, int level) =>
        FindOverride(list, level).Child("lvl") ?? definition.Children("lvl").FirstOrDefault(format => format.Attr("ilvl").ToInt() == level);

    private static XElement? FindOverride(XElement list, int level) =>
        list.Children("lvlOverride").FirstOrDefault(entry => entry.Attr("ilvl").ToInt() == level);

    private static bool IsPlainFormat(string format) =>
        format is DecimalFormat or "decimalZero" or "lowerLetter" or "upperLetter" or "lowerRoman" or "upperRoman";

    private static string FormatNumber(int value, string format) => format switch
    {
        "none" => "",
        "decimalZero" => value.ToString("00", CultureInfo.InvariantCulture),
        "lowerLetter" => FormatLetter(value).ToLowerInvariant(),
        "upperLetter" => FormatLetter(value),
        "lowerRoman" => FormatRoman(value).ToLowerInvariant(),
        "upperRoman" => FormatRoman(value),
        "chineseCounting" or "chineseCountingThousand" or "taiwaneseCounting" or "taiwaneseCountingThousand"
            or "ideographDigital" or "japaneseCounting" => FormatChinese(value, "〇一二三四五六七八九", "十百千"),
        "ideographLegalTraditional" => FormatChinese(value, "零壹貳參肆伍陸柒捌玖", "拾佰仟"),
        "chineseLegalSimplified" => FormatChinese(value, "零壹贰叁肆伍陆柒捌玖", "拾佰仟"),
        "ideographTraditional" => Pick(value, "甲乙丙丁戊己庚辛壬癸"),
        "ideographZodiac" => Pick(value, "子丑寅卯辰巳午未申酉戌亥"),
        "decimalEnclosedCircle" or "decimalEnclosedCircleChinese" => Pick(value, "①②③④⑤⑥⑦⑧⑨⑩⑪⑫⑬⑭⑮⑯⑰⑱⑲⑳"),
        "decimalFullWidth" => string.Concat(value.ToString(CultureInfo.InvariantCulture).Select(digit => ((char)(digit - '0' + '０')).ToString())),
        _ => value.ToString(CultureInfo.InvariantCulture)
    };

    private static string Pick(int value, string signs) =>
        value >= 1 && value <= signs.Length ? signs[value - 1].ToString() : value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A to Z, then AA, BB and so on, as Word counts.</summary>
    private static string FormatLetter(int value) =>
        value < 1 ? "" : new string((char)('A' + ((value - 1) % 26)), ((value - 1) / 26) + 1);

    private static string FormatRoman(int value)
    {
        (int Value, string Sign)[] signs =
        [
            (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"),
            (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")
        ];
        var text = new StringBuilder();
        foreach ((int amount, string sign) in signs)
        {
            for (; value >= amount; value -= amount) text.Append(sign);
        }
        return text.ToString();
    }

    private static string FormatChinese(int value, string digits, string units)
    {
        if (value is < 1 or > 9999) return value.ToString(CultureInfo.InvariantCulture);
        string number = value.ToString(CultureInfo.InvariantCulture);
        var text = new StringBuilder();
        bool skippedZero = false;
        for (int i = 0; i < number.Length; i++)
        {
            int digit = number[i] - '0';
            int unit = number.Length - i - 2;
            if (digit == 0)
            {
                skippedZero = true;
                continue;
            }
            if (skippedZero) text.Append('零');
            skippedZero = false;
            // 12 is 十二, not 一十二.
            if (!(digit == 1 && unit == 0 && text.Length == 0)) text.Append(digits[digit]);
            if (unit >= 0) text.Append(units[unit]);
        }
        return text.ToString();
    }
}
