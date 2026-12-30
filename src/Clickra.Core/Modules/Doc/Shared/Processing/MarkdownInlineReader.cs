using Markdig.Extensions.Abbreviations;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax.Inlines;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>Reads the parsed content of a paragraph into pieces with their complete format.</summary>
internal sealed class MarkdownInlineReader
{
    private readonly List<MarkdownInlinePiece> _pieces = [];

    /// <summary>Formats opened by HTML tags. They stay open until their closing tag, across other formats.</summary>
    private readonly List<MarkdownTextFormats> _openTags = [];

    private MarkdownInlineReader()
    {
    }

    public static IReadOnlyList<MarkdownInlinePiece> Read(ContainerInline? content)
    {
        var reader = new MarkdownInlineReader();
        if (content is not null) reader.ReadChildren(content, MarkdownTextFormats.None, null);
        return reader._pieces;
    }

    /// <summary>The text alone, with a space for each line break.</summary>
    public static string ReadText(ContainerInline? content) => TextOf(Read(content));

    /// <summary>The text of the pieces alone, with a space for each line break.</summary>
    public static string TextOf(IEnumerable<MarkdownInlinePiece> pieces) => string.Concat(pieces.Select(piece => piece switch
    {
        MarkdownTextPiece text => text.Text,
        MarkdownMathPiece math => math.Latex,
        MarkdownPicturePiece picture => picture.AlternativeText,
        MarkdownBreakPiece => " ",
        _ => ""
    }));

    private void ReadChildren(ContainerInline parent, MarkdownTextFormats format, MarkdownLink? link)
    {
        foreach (Inline child in parent) ReadInline(child, format, link);
    }

    private void ReadInline(Inline inline, MarkdownTextFormats format, MarkdownLink? link)
    {
        switch (inline)
        {
            case EmphasisInline emphasis:
                ReadChildren(emphasis, format | FormatOf(emphasis), link);
                break;
            case LinkInline { IsImage: true } picture:
                _pieces.Add(new MarkdownPicturePiece(
                    picture.Url ?? "", ReadText(picture).Trim(), picture.Title ?? "", Current(format), link));
                break;
            case LinkInline target:
                ReadChildren(target, format, string.IsNullOrEmpty(target.Url) ? link : new MarkdownLink(target.Url, target.Title ?? ""));
                break;
            case ContainerInline container:
                ReadChildren(container, format, link);
                break;
            case HtmlInline html:
                ReadTag(html.Tag, format, link);
                break;
            default:
                ReadLeaf(inline, Current(format), link);
                break;
        }
    }

    private void ReadLeaf(Inline inline, MarkdownTextFormats format, MarkdownLink? link)
    {
        switch (inline)
        {
            case LiteralInline literal:
                AddText(literal.Content.ToString(), format, link);
                break;
            case CodeInline code:
                AddText(code.Content, format | MarkdownTextFormats.Code, link);
                break;
            case HtmlEntityInline entity:
                AddText(entity.Transcoded.ToString(), format, link);
                break;
            case AbbreviationInline abbreviation:
                AddText(abbreviation.Abbreviation.Label ?? "", format, link);
                break;
            case AutolinkInline address:
                AddText(address.Url, format, new MarkdownLink(address.IsEmail ? "mailto:" + address.Url : address.Url));
                break;
            case LineBreakInline { IsHard: false } when _pieces is [.., MarkdownBreakPiece { IsHard: true }]:
                // The end of the source line after a <br> tag.
                break;
            case LineBreakInline lineBreak:
                _pieces.Add(new MarkdownBreakPiece(lineBreak.IsHard, format, link));
                break;
            case MathInline math:
                _pieces.Add(new MarkdownMathPiece(math.Content.ToString(), format, link));
                break;
            case TaskList task:
                _pieces.Add(new MarkdownCheckBoxPiece(task.Checked));
                break;
            case FootnoteLink { IsBackLink: false } note:
                _pieces.Add(new MarkdownNotePiece(note.Footnote.Order, format));
                break;
            default:
                // Nothing else has content of its own.
                break;
        }
    }

    private void AddText(string text, MarkdownTextFormats format, MarkdownLink? link)
    {
        if (text.Length == 0) return;
        if (_pieces.Count > 0 && _pieces[^1] is MarkdownTextPiece last && last.Format == format && last.Link == link)
            _pieces[^1] = last with { Text = last.Text + text };
        else
            _pieces.Add(new MarkdownTextPiece(text, format, link));
    }

    private MarkdownTextFormats Current(MarkdownTextFormats format)
    {
        foreach (MarkdownTextFormats tag in _openTags) format |= tag;
        return format;
    }

    private void ReadTag(string tag, MarkdownTextFormats format, MarkdownLink? link)
    {
        if (tag.StartsWith("<!", StringComparison.Ordinal) || tag.StartsWith("<?", StringComparison.Ordinal)) return;
        bool closes = tag.StartsWith("</", StringComparison.Ordinal);
        int start = closes ? 2 : 1;
        int end = start;
        while (end < tag.Length && char.IsAsciiLetterOrDigit(tag[end])) end++;
        string name = tag[start..end];
        if (name.Equals("br", StringComparison.OrdinalIgnoreCase))
        {
            _pieces.Add(new MarkdownBreakPiece(IsHard: true, Current(format), link));
            return;
        }

        if (!MarkdownHtmlTags.IsTag(name))
        {
            AddText(tag, Current(format), link);
            return;
        }

        MarkdownTextFormats formatOfTag = MarkdownHtmlTags.FormatOf(name);
        if (formatOfTag == MarkdownTextFormats.None) return;
        if (!closes) _openTags.Add(formatOfTag);
        else if (_openTags.LastIndexOf(formatOfTag) is >= 0 and var index) _openTags.RemoveAt(index);
    }

    private static MarkdownTextFormats FormatOf(EmphasisInline emphasis) => (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
    {
        ('*' or '_', 1) => MarkdownTextFormats.Italic,
        ('*' or '_', _) => MarkdownTextFormats.Bold,
        ('~', 1) => MarkdownTextFormats.Subscript,
        ('~', _) => MarkdownTextFormats.Strikethrough,
        ('^', _) => MarkdownTextFormats.Superscript,
        ('+', _) => MarkdownTextFormats.Underline,
        ('=', _) => MarkdownTextFormats.Highlight,
        // The title of a work, written ""like this"".
        ('"', _) => MarkdownTextFormats.Italic,
        _ => MarkdownTextFormats.None
    };
}
