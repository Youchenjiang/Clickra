using System.Net;
using System.Text.RegularExpressions;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>HTML tags for formats that Markdown has no sign for, or that its signs cannot express at that place.</summary>
internal static class MarkdownHtmlTags
{
    private static readonly Regex CommentOrTag = new(
        "<!--.*?-->|<[^>]+>",
        RegexOptions.CultureInvariant | RegexOptions.Singleline,
        TimeSpan.FromSeconds(1));

    private static readonly HashSet<string> Names = new((
        "a abbr acronym address applet area article aside audio b base bdi bdo big blink blockquote body br button canvas caption " +
        "center cite code col colgroup data datalist dd del details dfn dialog dir div dl dt em embed fieldset figcaption figure " +
        "font footer form frame frameset g h1 h2 h3 h4 h5 h6 head header hgroup hr html i iframe img input ins kbd label legend " +
        "li link main map mark marquee math menu meta meter nav nobr noframes noscript object ol optgroup option output p param " +
        "path picture pre progress q rp rt ruby s samp script search section select slot small source span strike strong style " +
        "sub summary sup svg table tbody td template textarea tfoot th thead time title tr track tt u ul use var video wbr")
        .Split(' '), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether HTML has this tag. What only looks like one, such as &lt;name&gt; in a command, is text.</summary>
    public static bool IsTag(string tagName) => Names.Contains(tagName);

    /// <summary>The text of a block of HTML alone.</summary>
    public static string ReadText(string html) => WebUtility.HtmlDecode(CommentOrTag.Replace(html, "")).Trim();

    public static MarkdownTextFormats FormatOf(string tagName) => tagName.ToLowerInvariant() switch
    {
        "b" or "strong" => MarkdownTextFormats.Bold,
        "i" or "em" => MarkdownTextFormats.Italic,
        "s" or "del" or "strike" => MarkdownTextFormats.Strikethrough,
        "u" or "ins" => MarkdownTextFormats.Underline,
        "mark" => MarkdownTextFormats.Highlight,
        "sup" => MarkdownTextFormats.Superscript,
        "sub" => MarkdownTextFormats.Subscript,
        "code" or "kbd" or "samp" or "tt" => MarkdownTextFormats.Code,
        _ => MarkdownTextFormats.None
    };

    public static string NameOf(MarkdownTextFormats format) => format switch
    {
        MarkdownTextFormats.Bold => "strong",
        MarkdownTextFormats.Italic => "em",
        MarkdownTextFormats.Strikethrough => "del",
        MarkdownTextFormats.Underline => "u",
        MarkdownTextFormats.Highlight => "mark",
        MarkdownTextFormats.Superscript => "sup",
        MarkdownTextFormats.Subscript => "sub",
        MarkdownTextFormats.Code => "code",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "One format has one tag.")
    };
}
