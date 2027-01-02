using System.Xml.Linq;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Where paragraphs stand.</summary>
internal enum WordPlace
{
    Body,
    Quote,
    Cell
}

/// <summary>Reads a Word document into the blocks that Markdown knows: headings, paragraphs, lists, tables and code.</summary>
internal sealed partial class WordDocumentReader
{
    private const int DefaultListIndent = 360;
    private const string BoxListId = "box";

    private readonly WordPackage _package;
    private readonly WordNumbering _numbering;
    private readonly WordVisualHeadings _visualHeadings;
    private readonly CancellationToken _cancellationToken;
    private readonly List<(string Kind, string Id)> _notes = [];
    private readonly List<(HeadingPart Heading, IReadOnlyList<string> Bookmarks)> _headings = [];

    private WordDocumentReader(WordPackage package, WordPictures pictures, CancellationToken cancellationToken)
    {
        _package = package;
        _cancellationToken = cancellationToken;
        Pictures = pictures;
        Styles = new WordStyles(package.FindPart("styles")?.Root);
        _numbering = new WordNumbering(package.FindPart("numbering")?.Root);
        _visualHeadings = WordVisualHeadings.Find(package.Main.Root.Child("body"), Styles);
    }

    public WordStyles Styles { get; }
    public WordPictures Pictures { get; }
    public WordFields Fields { get; } = new();

    /// <summary>Set when the document has something that is neither text nor a picture, such as a chart.</summary>
    public bool HasLostContent { get; set; }

    public static WordContent Read(WordPackage package, WordPictures pictures, CancellationToken cancellationToken)
    {
        var reader = new WordDocumentReader(package, pictures, cancellationToken);
        IReadOnlyList<IDocumentBlock> blocks = reader.ReadBlocks(package.Main.Root.Child("body"), package.Main);
        IReadOnlyList<IReadOnlyList<IDocumentBlock>> notes = reader.ReadNotes();
        return new WordContent(blocks, notes, package.ReadFrontMatter(), reader.CreateAnchors(), reader.HasLostContent);
    }

    /// <summary>Number of a note from 1, in the order of the marks. Word numbers footnotes and endnotes separately.</summary>
    public int NumberNote(XElement mark)
    {
        (string, string) note = (mark.Name.LocalName, mark.Attr("id") ?? "");
        int index = _notes.IndexOf(note);
        if (index >= 0) return index + 1;
        _notes.Add(note);
        return _notes.Count;
    }

    /// <summary>The mark of the note that a bookmark stands at.</summary>
    public XElement? FindNoteMark(string bookmark) => _package.Main.Root.Inside("bookmarkStart")
        .FirstOrDefault(start => start.Attr("name") == bookmark)?
        .ElementsAfterSelf().TakeWhile(element => !element.Is("bookmarkEnd"))
        .SelectMany(element => element.Descendants())
        .FirstOrDefault(element => element.Is("footnoteReference") || element.Is("endnoteReference"));

    /// <summary>Reads the format of a run, without what already belongs to the style of the whole paragraph.</summary>
    public MarkdownTextFormats ReadFormat(XElement? properties)
    {
        string? style = properties.Val("rStyle");
        var format = MarkdownTextFormats.None;
        if (IsOn("b")) format |= MarkdownTextFormats.Bold;
        if (IsOn("i")) format |= MarkdownTextFormats.Italic;
        if (IsOn("strike") || IsOn("dstrike")) format |= MarkdownTextFormats.Strikethrough;
        // The line under a link comes from its style and says nothing more.
        if (properties.Val("u") is { } line && line != "none") format |= MarkdownTextFormats.Underline;
        if (properties.Val("highlight") is { } color && color != "none") format |= MarkdownTextFormats.Highlight;
        format |= (properties.Val("vertAlign") ?? Styles.FindRunProperty(style, "vertAlign").Attr("val")) switch
        {
            "superscript" => MarkdownTextFormats.Superscript,
            "subscript" => MarkdownTextFormats.Subscript,
            _ => MarkdownTextFormats.None
        };
        if (IsCode(properties)) format |= MarkdownTextFormats.Code;
        return format;

        bool IsOn(string name) =>
            properties.Switch(name) ?? (Styles.FindRunProperty(style, name) is { } property && property.Parent.Switch(name) == true);
    }

    private bool IsCode(XElement? properties)
    {
        string? style = properties.Val("rStyle");
        if (HasInlineCodeStyle(style)) return true;
        XElement? fonts = properties.Child("rFonts") ?? Styles.FindRunProperty(style, "rFonts");
        return Styles.IsCodeFont(fonts.Attr("ascii"));
    }

    private bool HasInlineCodeStyle(string? style) => Styles.IsNamed(
        style, WordMarks.InlineCodeStyle, "Verbatim Char", "HTML Code", "HTML Typewriter", "HTML Sample", "Source Text", "Code");

    private IReadOnlyList<IReadOnlyList<IDocumentBlock>> ReadNotes()
    {
        WordPart? footnotes = _package.FindPart("footnotes");
        WordPart? endnotes = _package.FindPart("endnotes");
        var notes = new List<IReadOnlyList<IDocumentBlock>>();
        // A note can have marks of other notes, which adds to the list.
        for (int i = 0; i < _notes.Count; i++)
        {
            bool isFootnote = _notes[i].Kind == "footnoteReference";
            WordPart? part = isFootnote ? footnotes : endnotes;
            XElement? note = part?.Root.Children(isFootnote ? "footnote" : "endnote").FirstOrDefault(entry => entry.Attr("id") == _notes[i].Id);
            notes.Add(part is null || note is null ? [] : ReadBlocks(note, part));
        }
        return notes;
    }

    /// <summary>Addresses of the headings, by the bookmarks on them that links in the document use.</summary>
    private Dictionary<string, string> CreateAnchors()
    {
        var anchors = new MarkdownHeadingAnchors();
        var addresses = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((HeadingPart heading, IReadOnlyList<string> bookmarks) in _headings)
        {
            string address = anchors.Next(MarkdownInlineReader.TextOf(heading.Content));
            foreach (string bookmark in bookmarks) addresses.TryAdd(bookmark, address);
        }
        return addresses;
    }

    private IReadOnlyList<IDocumentBlock> ReadBlocks(XElement? container, WordPart part, WordPlace place = WordPlace.Body)
    {
        var builder = new WordBlockBuilder();
        ReadInto(builder, container, part, place);
        return builder.Blocks;
    }

    private void ReadInto(WordBlockBuilder builder, XElement? container, WordPart part, WordPlace place)
    {
        foreach (XElement element in container?.Elements() ?? [])
        {
            _cancellationToken.ThrowIfCancellationRequested();
            switch (element.Name.LocalName)
            {
                case "p":
                    ReadParagraph(builder, element, part, place);
                    break;
                case "tbl":
                    ReadTable(builder, element, part);
                    break;
                case "sdt" when element.Child("sdtPr").Child("docPartObj").Val("docPartGallery") == "Table of Contents":
                    // Only page numbers of headings, which Markdown has no pages for.
                    break;
                case "sdt" or "sdtContent" or "ins" or "moveTo" or "customXml":
                    ReadInto(builder, element, part, place);
                    break;
                case "AlternateContent":
                    ReadInto(builder, element.Child("Choice") ?? element.Child("Fallback"), part, place);
                    break;
                default:
                    // Properties of sections and marks between paragraphs.
                    break;
            }
        }
    }

    private void ReadParagraph(WordBlockBuilder builder, XElement paragraph, WordPart part, WordPlace place)
    {
        XElement? properties = paragraph.Child("pPr");
        string? style = Styles.StyleOf(properties);
        WordNumber? number = _numbering.Next(FindNumbering(properties));
        WordParagraphContent content = new WordInlineReader(this, part).Read(paragraph);
        if (IsContentsEntry(Styles.NameOf(style))) return;

        if (content.Bookmarks.Exists(name => name.StartsWith(WordMarks.RuleBefore, StringComparison.Ordinal))) builder.Add(RulePart.Instance, 0);
        if (content.Pieces.TrueForAll(IsBlank)) ReadEmptyParagraph(builder, properties, style, content);
        else ReadText(builder, new ParagraphSource(paragraph, properties, style, number, content), place);
        foreach (XElement box in content.TextBoxes) ReadInto(builder, box, part, WordPlace.Body);
        if (content.Bookmarks.Exists(name => name.StartsWith(WordMarks.RuleAfter, StringComparison.Ordinal))) builder.Add(RulePart.Instance, 0);
    }

    private sealed record ParagraphSource(
        XElement Paragraph, XElement? Properties, string? Style, WordNumber? Number, WordParagraphContent Content);

    private void ReadEmptyParagraph(WordBlockBuilder builder, XElement? properties, string? style, WordParagraphContent content)
    {
        XElement? borders = Styles.FindParagraphProperty(properties, "pBdr");
        bool hasLine = HasBorder(borders, "bottom") || HasBorder(borders, "top") || HasBorder(borders, "between");
        bool isBox = HasBorder(borders, "left") || HasBorder(borders, "right");
        if (content.HasLine || (hasLine && !isBox)) builder.Add(RulePart.Instance, IndentOf(properties));
        else if (FindCodeStyle(style) is { } codeStyle) builder.AddCode("", LanguageOf(codeStyle), codeStyle, IndentOf(properties));
        else builder.AddGap();
    }

    private void ReadText(WordBlockBuilder builder, ParagraphSource source, WordPlace place)
    {
        int indent = IndentOf(source.Properties);
        List<MarkdownInlinePiece> pieces = source.Content.Pieces;
        int headingLevel = Math.Max(Styles.HeadingLevel(source.Properties), _visualHeadings.LevelOf(source.Paragraph));
        if (headingLevel > 0)
        {
            List<MarkdownInlinePiece> title = WithoutFormat(pieces, MarkdownTextFormats.Bold);
            AddNumber(title, source.Number);
            var heading = new HeadingPart(headingLevel, title);
            _headings.Add((heading, source.Content.Bookmarks));
            builder.Add(heading, LeftIndentOf(source.Properties) ?? 0);
        }
        else if (FindCodeStyle(source.Style) is { } codeStyle)
        {
            string code = ReadCode(pieces);
            if (Styles.IsNamed(codeStyle, WordMarks.MathBlockStyle)) builder.Add(new MathPart(code), indent);
            else builder.AddCode(code, LanguageOf(codeStyle), codeStyle, indent);
        }
        else if (source.Number is null && IsCodeByFont(source))
        {
            builder.AddCode(ReadCode(pieces), "", "", indent);
        }
        else if (pieces is [MarkdownMathPiece formula] && source.Paragraph.Inside("oMathPara").Any())
        {
            builder.Add(new MathPart(formula.Latex), indent);
        }
        else if (!builder.TryAddPictureCaption(MarkdownInlineReader.TextOf(pieces).Trim(), FindCaptionKind(source.Style)))
        {
            AddParagraph(builder, source, indent, place);
        }
    }

    private WordCaptionKind FindCaptionKind(string? style)
    {
        if (Styles.IsNamed(style, WordMarks.PictureCaptionStyle)) return WordCaptionKind.PictureText;
        // Pandoc writes the text of a picture below it too.
        return Styles.IsNamed(style, "caption") && Styles.NameOf(style) != "image caption" ? WordCaptionKind.Paragraph : WordCaptionKind.Unknown;
    }

    private void AddParagraph(WordBlockBuilder builder, ParagraphSource source, int indent, WordPlace place)
    {
        List<MarkdownInlinePiece> pieces = source.Content.Pieces;
        WordNumber? number = source.Number ?? (place == WordPlace.Cell ? null : WordTypedNumber.Take(pieces, indent));
        if (number is { FitsMarkdown: true })
        {
            WordInlineReader.ReadCheckBox(pieces);
            int textIndent = source.Number is null ? indent + DefaultListIndent : ItemIndentOf(source.Properties, number);
            builder.AddItem(new ParagraphPart(pieces), number, textIndent);
        }
        else if (pieces is [MarkdownCheckBoxPiece, ..])
        {
            builder.AddItem(new ParagraphPart(pieces), new WordNumber(BoxListId, 0, IsBullet: true, "", 0, FitsMarkdown: true), indent + DefaultListIndent);
        }
        else
        {
            AddNumber(pieces, number);
            // A number that is text now begins where Word draws it, left of the text.
            if (number is not null) indent -= HangingIndentOf(source.Properties);
            if (place != WordPlace.Quote && Styles.IsNamed(source.Style, "Quote", "Intense Quote", "Block Text")) builder.AddQuoted(new ParagraphPart(pieces), indent);
            else builder.Add(new ParagraphPart(pieces), indent);
        }
    }

    /// <summary>Word draws numbers such as 第三章 and 2.1 by itself. Markdown has no such lists, so they become text.</summary>
    private static void AddNumber(List<MarkdownInlinePiece> pieces, WordNumber? number)
    {
        if (number is null || number.IsBullet) return;
        string space = number.Text[^1] is '、' or '）' or '：' or '】' or '．' ? "" : " ";
        pieces.Insert(0, new MarkdownTextPiece(number.Text + space));
    }

    private XElement? FindNumbering(XElement? properties)
    {
        XElement? own = properties.Child("numPr");
        return own.Val("numId") is null ? Styles.FindStyleNumbering(properties) : own;
    }

    private static bool IsContentsEntry(string styleName) =>
        styleName.StartsWith("toc ", StringComparison.Ordinal) || styleName is "table of figures" or "table of authorities";

    private static bool IsBlank(MarkdownInlinePiece piece) =>
        piece is MarkdownBreakPiece || (piece is MarkdownTextPiece text && string.IsNullOrWhiteSpace(text.Text));

    private static bool HasBorder(XElement? borders, string side) => borders.Val(side) is { } line and not ("nil" or "none") && line.Length > 0;

    private int IndentOf(XElement? properties) =>
        LeftIndentOf(properties)
        ?? LeftOf(_numbering.FindIndent(FindNumbering(properties)))
        ?? LeftOf(Styles.FindParagraphProperty(properties, "ind"))
        ?? 0;

    /// <summary>Where the text of a list item stands. A list at the very edge says nothing about its depth itself.</summary>
    private int ItemIndentOf(XElement? properties, WordNumber number) =>
        (LeftIndentOf(properties) is { } own && own != 0 ? own : (int?)null)
        ?? LeftOf(_numbering.FindIndent(FindNumbering(properties)))
        ?? LeftOf(Styles.FindParagraphProperty(properties, "ind"))
        ?? DefaultListIndent * (number.Level + 1);

    private int HangingIndentOf(XElement? properties) =>
        properties.Child("ind").Attr("hanging").ToInt()
        ?? _numbering.FindIndent(FindNumbering(properties)).Attr("hanging").ToInt()
        ?? 0;

    private static int? LeftIndentOf(XElement? properties) => LeftOf(properties.Child("ind"));

    private static int? LeftOf(XElement? indent) => (indent.Attr("left") ?? indent.Attr("start")).ToInt();

    /// <summary>The style that makes a paragraph code, among those it is based on.</summary>
    private string? FindCodeStyle(string? style)
    {
        string name = Styles.FullNameOf(style);
        bool isCode = name.StartsWith(WordMarks.CodeStyle, StringComparison.OrdinalIgnoreCase)
            || Styles.IsNamed(style, WordMarks.MathBlockStyle, "Source Code", "HTML Preformatted", "Code", "Preformatted Text", "Plain Code");
        return isCode ? style : null;
    }

    private string LanguageOf(string codeStyle)
    {
        string name = Styles.FullNameOf(codeStyle);
        return name.StartsWith(WordMarks.CodeStyle + " ", StringComparison.Ordinal) ? name[(WordMarks.CodeStyle.Length + 1)..] : "";
    }

    /// <summary>Whether all of a paragraph is in a font for code. A style for code inside a line is meant as such.</summary>
    private bool IsCodeByFont(ParagraphSource source) =>
        source.Content.Pieces.TrueForAll(piece => piece is MarkdownTextPiece { IsCode: true } || IsBlank(piece))
        && source.Paragraph.Inside("rStyle").All(style => !HasInlineCodeStyle(style.Attr("val")));

    private static string ReadCode(List<MarkdownInlinePiece> pieces) => string.Concat(pieces.Select(piece => piece switch
    {
        MarkdownTextPiece text => text.Text,
        MarkdownBreakPiece => "\n",
        MarkdownMathPiece math => math.Latex,
        _ => ""
    }));

    /// <summary>Leaves out a format that all of the text has, as in a heading that is bold anyway.</summary>
    private static List<MarkdownInlinePiece> WithoutFormat(IReadOnlyList<MarkdownInlinePiece> pieces, MarkdownTextFormats format) =>
        pieces.All(piece => piece.Format.HasFlag(format) || IsBlank(piece))
            ? pieces.Select(piece => piece with { Format = piece.Format & ~format }).ToList()
            : pieces.ToList();
}
