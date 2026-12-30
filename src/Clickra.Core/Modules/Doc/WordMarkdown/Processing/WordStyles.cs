using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>The styles of a document. A style takes what it does not say from the style that it is based on.</summary>
internal sealed class WordStyles
{
    private const int MaxDepth = 20;
    private const int UsualFontSize = 20;
    private const string HeadingName = "heading ";

    private readonly Dictionary<string, XElement> _styles = new(StringComparer.Ordinal);
    private readonly string? _defaultParagraphStyle;
    private readonly bool _isMonospaced;
    private readonly int _defaultFontSize;

    public WordStyles(XElement? root)
    {
        foreach (XElement style in root.Children("style"))
        {
            if (style.Attr("styleId") is not { } id) continue;
            _styles.TryAdd(id, style);
            if (style.Attr("type") == "paragraph" && style.Attr("default") is "1" or "true") _defaultParagraphStyle ??= id;
        }
        string? bodyFont = FindRunProperty(_defaultParagraphStyle, "rFonts").Attr("ascii")
            ?? root.Child("docDefaults").Child("rPrDefault").Child("rPr").Child("rFonts").Attr("ascii");
        _isMonospaced = IsMonospace(bodyFont);
        _defaultFontSize = root.Child("docDefaults").Child("rPrDefault").Child("rPr").Val("sz").ToInt() ?? UsualFontSize;
    }

    /// <summary>Style of a paragraph, or the one for paragraphs without a style of their own.</summary>
    public string? StyleOf(XElement? paragraphProperties) => paragraphProperties.Val("pStyle") ?? _defaultParagraphStyle;

    /// <summary>Name in small letters. Word keeps the names of its own styles in English in every language.</summary>
    public string NameOf(string? styleId) => FullNameOf(styleId).ToLowerInvariant();

    public string FullNameOf(string? styleId) =>
        styleId is not null && _styles.TryGetValue(styleId, out XElement? style) ? style.Val("name") ?? "" : "";

    /// <summary>Whether the style, or one that it is based on, has one of the names.</summary>
    public bool IsNamed(string? styleId, params string[] names) =>
        Chain(styleId).Any(style => names.Contains(style.Val("name") ?? "", StringComparer.OrdinalIgnoreCase));

    public XElement? FindParagraphProperty(XElement? paragraphProperties, string name) =>
        paragraphProperties.Child(name) ?? FindProperty(StyleOf(paragraphProperties), "pPr", name);

    /// <summary>
    /// List of the style of a paragraph. The styles of Heading 1 to 9 share one list, and each names its own level.
    /// </summary>
    public XElement? FindStyleNumbering(XElement? paragraphProperties) => FindProperty(StyleOf(paragraphProperties), "pPr", "numPr");

    public XElement? FindRunProperty(string? styleId, string name) => FindProperty(styleId, "rPr", name);

    /// <summary>Font size of a run in half points.</summary>
    public int FontSizeOf(XElement? paragraphProperties, XElement? runProperties) =>
        (runProperties.Val("sz")
            ?? FindRunProperty(runProperties.Val("rStyle"), "sz").Attr("val")
            ?? FindRunProperty(StyleOf(paragraphProperties), "sz").Attr("val")).ToInt()
        ?? _defaultFontSize;

    /// <summary>Level of a heading from 1, or 0 for any other paragraph.</summary>
    public int HeadingLevel(XElement? paragraphProperties)
    {
        string? styleId = StyleOf(paragraphProperties);
        if (paragraphProperties.Val("outlineLvl").ToInt() is { } ownLevel) return ToHeadingLevel(ownLevel);
        foreach (XElement style in Chain(styleId))
        {
            string name = (style.Val("name") ?? "").ToLowerInvariant();
            if (name == "title") return 1;
            if (name.StartsWith(HeadingName, StringComparison.Ordinal) && name[HeadingName.Length..].ToInt() is { } level) return ToHeadingLevel(level - 1);
            if (style.Child("pPr").Val("outlineLvl").ToInt() is { } styleLevel) return ToHeadingLevel(styleLevel);
        }
        return 0;
    }

    /// <summary>Whether a font for code is meant. In a document all in such a font it says nothing.</summary>
    public bool IsCodeFont(string? font) => !_isMonospaced && IsMonospace(font);

    private static bool IsMonospace(string? font) => font is not null &&
        (font.Contains("Mono", StringComparison.OrdinalIgnoreCase) ||
         font.Contains("Courier", StringComparison.OrdinalIgnoreCase) ||
         font.Contains("Console", StringComparison.OrdinalIgnoreCase) ||
         font.EndsWith(" Code", StringComparison.OrdinalIgnoreCase) ||
         font.ToLowerInvariant() is "consolas" or "menlo" or "monaco" or "inconsolata" or "hack" or "source code pro");

    private static int ToHeadingLevel(int outlineLevel) => outlineLevel is >= 0 and < 9 ? Math.Min(outlineLevel + 1, 6) : 0;

    private XElement? FindProperty(string? styleId, string container, string name) =>
        Chain(styleId).Select(style => style.Child(container).Child(name)).FirstOrDefault(property => property is not null);

    private IEnumerable<XElement> Chain(string? styleId)
    {
        for (int depth = 0; depth < MaxDepth && styleId is not null && _styles.TryGetValue(styleId, out XElement? style); depth++)
        {
            yield return style;
            styleId = style.Val("basedOn");
        }
    }
}
