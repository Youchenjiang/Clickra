using System.Text;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Doc.Shared.Processing;
using Markdig.Extensions.Footnotes;
using Markdig.Syntax;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Where a line of text goes, which decides how it shows a new line.</summary>
internal enum InlinePlace
{
    Paragraph,
    Heading,
    TableCell
}

/// <summary>
/// Writes the text of a paragraph as Markdown. What is written is read again with the parser that Clickra uses for
/// Markdown: signs in the text are only escaped, and formats only written as HTML tags, when it would otherwise not
/// mean the same.
/// </summary>
internal sealed class MarkdownInlineWriter
{
    /// <summary>Signs that can have a meaning inside a line.</summary>
    private const string InlineSigns = "_*`[<~^$&{=+:\"|@";
    private const string MailScheme = "mailto:";
    private const string PlainWebScheme = "http://";
    private const string AllSigns = InlineSigns + "]>}#!";

    private static readonly Regex LineStart = new(
        @"^(?:(?<number>\d{1,9})(?=[.)](?:\s|$))|(?=#{1,6}(?:\s|$)|[-+*:](?:\s|$)|>|=+\s*$|-{2,}\s*$|~~~|\$\$|:::|\^\^\^|\[\^?[^\]]+\]:|\*\[))",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly MarkdownTextFormats[] NestingOrder =
    [
        MarkdownTextFormats.Bold, MarkdownTextFormats.Italic, MarkdownTextFormats.Strikethrough, MarkdownTextFormats.Underline,
        MarkdownTextFormats.Highlight, MarkdownTextFormats.Superscript, MarkdownTextFormats.Subscript
    ];

    private sealed record Style(string EscapedSigns, char ItalicSign = '*', bool UsesTags = false);

    private static readonly Style[] PlainStyles = [new(""), new("", ItalicSign: '_')];
    private static readonly Style[] SafeStyles = [new(AllSigns), new(AllSigns, ItalicSign: '_'), new(AllSigns, UsesTags: true)];

    /// <summary>A format or link that is open at the current place.</summary>
    private sealed record Mark(MarkdownTextFormats Format, MarkdownLink? Link);

    private readonly IReadOnlyList<MarkdownInlinePiece> _pieces;
    private readonly InlinePlace _place;
    private readonly Style _style;
    private readonly StringBuilder _text = new();
    private readonly List<Mark> _open = [];

    private MarkdownInlineWriter(IReadOnlyList<MarkdownInlinePiece> pieces, InlinePlace place, Style style)
    {
        _pieces = pieces;
        _place = place;
        _style = style;
    }

    public static string Write(IReadOnlyList<MarkdownInlinePiece> source, InlinePlace place)
    {
        IEnumerable<MarkdownInlinePiece> prepared = place == InlinePlace.Heading ? source.Select(WithoutBreak) : source;
        List<MarkdownInlinePiece> pieces = InlineNormalizer.Normalize(prepared);
        if (pieces.Count == 0) return "";

        List<MarkdownInlinePiece> meaning = GetMeaning(pieces);
        List<int> notes = pieces.OfType<MarkdownNotePiece>().Select(note => note.Number).Distinct().ToList();
        string text = "";
        foreach (Style style in FindStyles(pieces))
        {
            text = new MarkdownInlineWriter(pieces, place, style).WriteAll();
            if (Reads(text, place, notes, meaning)) break;
        }
        return place == InlinePlace.TableCell ? text.Replace("|", "\\|", StringComparison.Ordinal) : text;
    }

    /// <summary>Ways to write the text, from the plainest to the one that always works.</summary>
    private static IEnumerable<Style> FindStyles(List<MarkdownInlinePiece> pieces)
    {
        foreach (Style style in PlainStyles) yield return style;
        string text = MarkdownInlineReader.TextOf(pieces);
        foreach (char sign in InlineSigns.Where(sign => text.Contains(sign, StringComparison.Ordinal)))
            yield return new Style(sign.ToString());
        foreach (Style style in SafeStyles) yield return style;
    }

    private static MarkdownInlinePiece WithoutBreak(MarkdownInlinePiece piece) =>
        piece is MarkdownBreakPiece ? new MarkdownTextPiece(" ", piece.Format, piece.Link) : piece;

    // Reading again

    private static bool Reads(string text, InlinePlace place, List<int> noteNumbers, List<MarkdownInlinePiece> meaning)
    {
        string notes = string.Concat(noteNumbers.Select(number => $"\n\n[^{number}]: note"));
        // Only at the start of a paragraph can text be taken for a list or a heading.
        string start = place == InlinePlace.Paragraph ? "" : "# ";
        // A heading ends with any number of #, but a cell does not. The comment, which means nothing, keeps them.
        string end = place == InlinePlace.TableCell ? "<!---->" : "";
        MarkdownDocument document = MarkdownSyntax.Parse(start + text + end + notes);
        return document.Count > 0
            && document[0] is LeafBlock and (ParagraphBlock or HeadingBlock { Level: 1 }) and LeafBlock paragraph
            && (paragraph is HeadingBlock) == (place != InlinePlace.Paragraph)
            && document.Skip(1).All(block => block is FootnoteGroup or LinkReferenceDefinitionGroup)
            && GetMeaning(MarkdownInlineReader.Read(paragraph.Inline)).SequenceEqual(meaning);
    }

    /// <summary>
    /// The pieces without differences that a reader does not see: an address is a link by itself, a format on a line
    /// break shows nothing, and notes are counted from the first one here.
    /// </summary>
    private static List<MarkdownInlinePiece> GetMeaning(IEnumerable<MarkdownInlinePiece> pieces)
    {
        var meaning = new List<MarkdownInlinePiece>();
        var notes = new List<int>();
        foreach (MarkdownInlinePiece piece in pieces)
        {
            switch (piece)
            {
                case MarkdownBreakPiece lineBreak:
                    meaning.Add(new MarkdownBreakPiece(lineBreak.IsHard));
                    break;
                case MarkdownNotePiece note:
                    if (!notes.Contains(note.Number)) notes.Add(note.Number);
                    meaning.Add(note with { Number = notes.IndexOf(note.Number) + 1 });
                    break;
                case MarkdownTextPiece text:
                    AddText(meaning, IsAddress(text) ? text with { Link = null } : text);
                    break;
                default:
                    meaning.Add(piece);
                    break;
            }
        }
        return meaning;
    }

    private static void AddText(List<MarkdownInlinePiece> meaning, MarkdownTextPiece text)
    {
        if (meaning is [.., MarkdownTextPiece last] && last.Format == text.Format && last.Link == text.Link)
            meaning[^1] = last with { Text = last.Text + text.Text };
        else
            meaning.Add(text);
    }

    /// <summary>Whether a link shows its own address.</summary>
    private static bool IsAddress(MarkdownTextPiece text) =>
        text.Link is { Title: "" } link
        && (link.Url.StartsWith(PlainWebScheme, StringComparison.Ordinal) || link.Url.StartsWith("https://", StringComparison.Ordinal) || link.Url.StartsWith(MailScheme, StringComparison.Ordinal))
        && (link.Url == text.Text || link.Url == PlainWebScheme + text.Text || link.Url == MailScheme + text.Text);

    // Writing

    private string WriteAll()
    {
        for (int i = 0; i < _pieces.Count; i++)
        {
            CloseMarks(_pieces[i]);
            OpenMarks(i);
            WritePiece(i);
        }
        CloseFrom(0);
        return _place != InlinePlace.Paragraph ? _text.ToString() : string.Join('\n', _text.ToString().Split('\n').Select(EscapeLineStart));
    }

    private static string EscapeLineStart(string line)
    {
        Match match = LineStart.Match(line);
        return match.Success ? line.Insert(match.Groups["number"].Length, "\\") : line;
    }

    private void CloseMarks(MarkdownInlinePiece piece)
    {
        int first = _open.FindIndex(mark => !Has(piece, mark));
        if (first >= 0) CloseFrom(first);
    }

    private void CloseFrom(int first)
    {
        for (int i = _open.Count - 1; i >= first; i--)
        {
            Mark mark = _open[i];
            _text.Append(mark.Link is { } link ? $"]({link.Url}{FormatTitle(link.Title)})" : SignOf(mark.Format, closes: true));
            _open.RemoveAt(i);
        }
    }

    /// <summary>Opens what begins here. What goes on longest is opened first, so that it can stay open.</summary>
    private void OpenMarks(int index)
    {
        MarkdownInlinePiece piece = _pieces[index];
        IEnumerable<Mark> marks = Array.ConvertAll(Array.FindAll(NestingOrder, format => piece.Format.HasFlag(format)), format => new Mark(format, null));
        if (piece.Link is not null && !WritesAddress(index)) marks = marks.Append(new Mark(MarkdownTextFormats.None, piece.Link));
        foreach (Mark mark in marks.Where(mark => !_open.Contains(mark)).OrderByDescending(mark => CountPieces(index, mark)).ToList())
        {
            _text.Append(mark.Link is null ? SignOf(mark.Format, closes: false) : "[");
            _open.Add(mark);
        }
    }

    private int CountPieces(int index, Mark mark) => _pieces.Skip(index).TakeWhile(piece => Has(piece, mark)).Count();

    private static bool Has(MarkdownInlinePiece piece, Mark mark) =>
        mark.Link is null ? (piece.Format & mark.Format) != 0 : piece.Link == mark.Link;

    private string SignOf(MarkdownTextFormats format, bool closes)
    {
        string? sign = _style.UsesTags ? null : format switch
        {
            MarkdownTextFormats.Bold => "**",
            MarkdownTextFormats.Italic => _style.ItalicSign.ToString(),
            MarkdownTextFormats.Strikethrough => "~~",
            _ => null
        };
        return sign ?? $"<{(closes ? "/" : "")}{MarkdownHtmlTags.NameOf(format)}>";
    }

    private void WritePiece(int index)
    {
        switch (_pieces[index])
        {
            case MarkdownTextPiece { IsCode: true } code:
                WriteCode(code.Text);
                break;
            case MarkdownTextPiece address when WritesAddress(index):
                _text.Append(StandsAlone(index) && !address.Link!.Url.StartsWith(MailScheme, StringComparison.Ordinal)
                    ? address.Text
                    : $"<{address.Text}>");
                break;
            case MarkdownTextPiece text:
                _text.Append(Escape(text.Text));
                break;
            case MarkdownBreakPiece lineBreak:
                _text.Append(WriteBreak(lineBreak.IsHard));
                break;
            case MarkdownPicturePiece picture:
                _text.Append($"![{Escape(picture.AlternativeText)}]({picture.Url}{FormatTitle(picture.Title)})");
                break;
            case MarkdownMathPiece math:
                _text.Append($"${math.Latex.Trim()}$");
                break;
            case MarkdownNotePiece note:
                _text.Append($"[^{note.Number}]");
                break;
            case MarkdownCheckBoxPiece box:
                _text.Append(box.IsChecked ? "\u2611" : "\u2610");
                break;
            default:
                throw new InvalidOperationException($"Markdown has no form for {_pieces[index].GetType().Name}.");
        }
    }

    private string WriteBreak(bool isHard)
    {
        if (_place == InlinePlace.TableCell) return "<br>";
        if (!isHard) return "\n";
        return _style.UsesTags ? "<br>\n" : "\\\n";
    }

    /// <summary>A link that shows its address is written as the address alone.</summary>
    private bool WritesAddress(int index) =>
        _pieces[index] is MarkdownTextPiece text && IsAddress(text) && !text.IsCode && !text.Link!.Url.StartsWith(PlainWebScheme + "www.", StringComparison.Ordinal);

    /// <summary>An address is found by itself when spaces are around it.</summary>
    private bool StandsAlone(int index)
    {
        bool startsAlone = index == 0 || _pieces[index - 1] is MarkdownBreakPiece || (_pieces[index - 1] is MarkdownTextPiece before && char.IsWhiteSpace(before.Text[^1]));
        bool endsAlone = index == _pieces.Count - 1 || _pieces[index + 1] is MarkdownBreakPiece || (_pieces[index + 1] is MarkdownTextPiece after && char.IsWhiteSpace(after.Text[0]));
        return startsAlone && endsAlone;
    }

    private void WriteCode(string code)
    {
        // A bar would end the cell, also inside code. As a number it is only a letter.
        if (_style.UsesTags || (_place == InlinePlace.TableCell && code.Contains('|', StringComparison.Ordinal)))
        {
            string content = Escape(code, AllSigns).Replace("\\|", "&#124;", StringComparison.Ordinal);
            _text.Append($"<code>{content}</code>");
            return;
        }
        int longest = 0;
        int run = 0;
        foreach (char ch in code)
        {
            run = ch == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }
        string fence = new('`', longest + 1);
        string space = code.StartsWith('`') || code.EndsWith('`') ? " " : "";
        _text.Append(fence).Append(space).Append(code).Append(space).Append(fence);
    }

    private string Escape(string text) => Escape(text, _style.EscapedSigns);

    private static string Escape(string text, string signs)
    {
        var escaped = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char next = i + 1 < text.Length ? text[i + 1] : ' ';
            bool isEscape = text[i] == '\\' && !char.IsAsciiLetterOrDigit(next) && next is > ' ' and < '\u007F';
            // A number in square brackets with ^ would become the mark of a note.
            bool isNote = text[i] == '[' && next == '^';
            // Other programs drop what looks like an HTML tag, also when HTML has no such tag.
            bool isTag = text[i] == '<' && (char.IsAsciiLetter(next) || next is '/' or '!' or '?') && text.IndexOf('>', i) > 0;
            if (isEscape || isNote || isTag || signs.Contains(text[i], StringComparison.Ordinal)) escaped.Append('\\');
            escaped.Append(text[i]);
        }
        return escaped.ToString();
    }

    private static string FormatTitle(string title) =>
        title.Length == 0 ? "" : $" \"{title.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
}
