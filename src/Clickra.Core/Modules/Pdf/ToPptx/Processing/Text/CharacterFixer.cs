using System.Text;
using System.Text.RegularExpressions;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

/// <summary>Repairs characters that look right in the PDF but are stored under another code.</summary>
internal static partial class CharacterFixer
{
    private const char FirstSupplement = '\u2E80';

    /// <summary>
    /// The everyday character for each code of the CJK Radicals Supplement block, from U+2E80 on; U+0000 means
    /// that the code has none. Some design tools store common characters under these look-alike codes.
    /// </summary>
    private const string SupplementCharacters =
        "\u0000\u5382\u0000\u0000\u4E59\u4EBB\u5182\u51E0\u0000\u5202\u0000\u0000\u5C0F\u5C0F\u5C22\u0000" +
        "\u0000\u0000\u5DF3\u5E7A\u5F51\u5F50\u5FC4\u0000\u624C\u6535\u0000\u65E1\u65E5\u6708\u0000\u6BCD" +
        "\u6C11\u6C35\u6C3A\u706C\u722B\u722B\u4E2C\u725B\u72AD\u738B\u758B\u7F52\u793A\u793B\u7AF9\u7CF8" +
        "\u7E9F\u0000\u0000\u0000\u0000\u0000\u7F8A\u7F8A\u0000\u8002\u8080\u807F\u6708\u81FC\u8279\u8279" +
        "\u8279\u864E\u8864\u8980\u897F\u89C1\u89D2\u0000\u8BA0\u8D1D\u0000\u8F66\u8FB6\u8FB6\u8FB6\u961D" +
        "\u9485\u9577\u9578\u957F\u95E8\u0000\u961D\u96E8\u9752\u97E6\u9875\u98CE\u98DE\u98DF\u0000\u98E0" +
        "\u9963\u0000\u9A6C\u9AA8\u9B3C\u9C7C\u9E1F\u5364\u9EA6\u9EC4\u9EFE\u6589\u9F50\u6B6F\u9F7F\u7ADC" +
        "\u9F99\u9F9C\u4E80\u9F9F";

    /// <summary>Bullets and signs that symbol fonts keep in the private use area from U+F000 on.</summary>
    private static readonly Dictionary<int, char> SymbolCharacters = new()
    {
        [0xB7] = '\u2022',
        [0xA7] = '\u25AA',
        [0xA8] = '\u2666',
        [0xD8] = '\u27A2',
        [0xFC] = '\u2713',
        [0x6C] = '\u25CF',
        [0x6E] = '\u25A0',
        [0x71] = '\u2751',
        [0x76] = '\u2756',
        [0x9F] = '\u2022',
        [0xE0] = '\u25CA',
        [0x2D] = '\u2212',
        [0xAE] = '\u2192',
        [0xDE] = '\u21D2',
    };

    [GeneratedRegex("symbol|wingding|webding|dingbat", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SymbolFont();

    public static string Fix(string text)
    {
        if (text.All(c => !NeedsFix(c)))
            return text;
        var fixedText = new StringBuilder(text.Length);
        foreach (char c in text)
            fixedText.Append(NeedsFix(c) ? FixOne(c) : c.ToString());
        return fixedText.ToString();
    }

    /// <summary>The visible sign for a private code of a symbol font, or null for other text.</summary>
    public static string? FixSymbol(string text, string fontName)
    {
        if (text.Length != 1 || text[0] is < '\uF020' or > '\uF0FF' || !SymbolFont().IsMatch(fontName))
            return null;
        return SymbolCharacters.GetValueOrDefault(text[0] - 0xF000, '\u2022').ToString();
    }

    /// <summary>True for codes that carry no readable character.</summary>
    public static bool IsUnusable(char c) =>
        c is '\uFFFD' or >= '\uE000' and <= '\uF8FF' || (c < ' ' && c != '\t');

    /// <summary>True for Chinese, Japanese and Korean characters and their full-width punctuation.</summary>
    public static bool IsEastAsian(char c) =>
        c is >= '\u2E80' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF' or >= '\uF900' and <= '\uFAFF'
            or >= '\uFF00' and <= '\uFFEF' or >= '\uD840' and <= '\uD8BF';

    private static bool NeedsFix(char c) =>
        c is >= FirstSupplement and <= '\u2FDF' or >= '\uF900' and <= '\uFAFF';

    private static string FixOne(char c)
    {
        int index = c - FirstSupplement;
        if (index < SupplementCharacters.Length)
            return SupplementCharacters[index] == '\0' ? c.ToString() : SupplementCharacters[index].ToString();
        return c.ToString().Normalize(NormalizationForm.FormKC);
    }
}
