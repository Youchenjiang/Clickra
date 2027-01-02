using System.Xml.Linq;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>What stands in a paragraph.</summary>
internal sealed class WordParagraphContent
{
    public List<MarkdownInlinePiece> Pieces { get; } = [];

    /// <summary>Text boxes that are fixed to the paragraph. Their text follows it.</summary>
    public List<XElement> TextBoxes { get; } = [];

    public List<string> Bookmarks { get; } = [];

    /// <summary>Whether the paragraph holds a horizontal line that was drawn as a shape.</summary>
    public bool HasLine { get; set; }
}

/// <summary>Reads the text, formats, links and pictures of a paragraph.</summary>
internal sealed class WordInlineReader(WordDocumentReader document, WordPart part)
{
    private const string OpenBox = "\u2610";
    private const string CheckedBox = "\u2611";

    /// <summary>Signs of the font Wingdings that are common in documents.</summary>
    private static readonly Dictionary<int, string> PictureSigns = new()
    {
        [0xFC] = "✓", [0xFB] = "✗", [0xFE] = "☑", [0xFD] = "☒", [0xA8] = "☐", [0x6F] = "☐", [0xE0] = "→", [0xDF] = "←",
        [0xE8] = "➔", [0xF0] = "⇨", [0xA7] = "▪", [0xB7] = "•", [0x6C] = "●", [0x6E] = "■", [0xAB] = "★", [0x4A] = "☺"
    };

    private WordParagraphContent _content = new();

    public WordParagraphContent Read(XElement paragraph)
    {
        _content = new WordParagraphContent();
        ReadChildren(paragraph, null);
        return _content;
    }

    private void ReadChildren(XElement? parent, MarkdownLink? link)
    {
        foreach (XElement child in parent?.Elements() ?? []) ReadElement(child, link);
    }

    private void ReadElement(XElement element, MarkdownLink? link)
    {
        switch (element.Name.LocalName)
        {
            case "r":
                ReadRun(element, link);
                break;
            case "hyperlink":
                ReadChildren(element, ReadLink(element) ?? link);
                break;
            case "fldSimple":
                string instruction = element.Attr("instr") ?? "";
                if (FindNote(instruction) is { } mark) AddNote(mark);
                else if (!WordFields.IsContents(instruction)) ReadChildren(element, WordFields.ReadLink(instruction) ?? link);
                break;
            case "sdt" when element.Child("sdtPr").Child("checkbox") is { } box:
                _content.Pieces.Add(new MarkdownCheckBoxPiece(box.Child("checked").Attr("val") is "1" or "true"));
                break;
            case "oMath" or "oMathPara":
                string latex = WordMath.Read(element);
                if (latex.Length > 0) _content.Pieces.Add(new MarkdownMathPiece(latex));
                break;
            case "bookmarkStart":
                _content.Bookmarks.Add(element.Attr("name") ?? "");
                break;
            case "AlternateContent":
                ReadChildren(element.Child("Choice") ?? element.Child("Fallback"), link);
                break;
            case "sdt" or "sdtContent" or "ins" or "moveTo" or "smartTag" or "customXml" or "dir" or "bdo":
                ReadChildren(element, link);
                break;
            default:
                // Properties, comments and text that was removed while changes were tracked.
                break;
        }
    }

    private MarkdownLink? ReadLink(XElement hyperlink)
    {
        string url = part.FindTarget(hyperlink.Attr("id")) is { IsExternal: true } target ? target.Address : "";
        if (hyperlink.Attr("anchor") is { Length: > 0 } anchor) url += "#" + anchor;
        return url.Length > 0 ? new MarkdownLink(url, hyperlink.Attr("tooltip") ?? "") : null;
    }

    private void ReadRun(XElement run, MarkdownLink? link)
    {
        XElement? properties = run.Child("rPr");
        MarkdownTextFormats format = document.ReadFormat(properties);
        bool isHidden = properties.Switch("vanish") == true;
        foreach (XElement child in run.Elements())
        {
            if (child.Is("fldChar")) ReadFieldMark(child);
            else if (child.Is("instrText")) document.Fields.AddInstruction(child.Value);
            else if (!isHidden && document.Fields.ShowsText) ReadRunContent(child, properties, format, document.Fields.Link ?? link);
        }
    }

    private void ReadFieldMark(XElement mark)
    {
        document.Fields.ReadMark(mark);
        if (mark.Attr("fldCharType") == "separate" && document.Fields.ShowsText && FindNote(document.Fields.Instruction) is { } note)
        {
            document.Fields.HideResult();
            AddNote(note);
        }
    }

    /// <summary>The mark of a note that a field repeats at another place.</summary>
    private XElement? FindNote(string instruction) =>
        WordFields.ReadNoteBookmark(instruction) is { } bookmark ? document.FindNoteMark(bookmark) : null;

    private void AddNote(XElement mark) => _content.Pieces.Add(new MarkdownNotePiece(document.NumberNote(mark)));

    private void ReadRunContent(XElement element, XElement? properties, MarkdownTextFormats format, MarkdownLink? link)
    {
        switch (element.Name.LocalName)
        {
            case "t":
                AddText(element.Value.ReplaceLineEndings(" "), properties, format, link);
                break;
            case "tab" or "ptab":
                AddText("\t", properties, format, link);
                break;
            case "noBreakHyphen":
                AddText("-", properties, format, link);
                break;
            case "sym":
                AddText(ReadSign(element), properties, format, link);
                break;
            case "cr":
                _content.Pieces.Add(new MarkdownBreakPiece(IsHard: true, format, link));
                break;
            case "br" when element.Attr("type") is null or "textWrapping":
                // Word leaves out the usual kind; Clickra names it for a line that only the Markdown source had.
                _content.Pieces.Add(new MarkdownBreakPiece(IsHard: element.Attr("type") is null, format, link));
                break;
            case "footnoteReference" or "endnoteReference":
                AddNote(element);
                break;
            case "ruby":
                ReadRuby(element, link);
                break;
            case "drawing" or "pict" or "object":
                ReadDrawing(element, link);
                break;
            case "AlternateContent":
                foreach (XElement child in (element.Child("Choice") ?? element.Child("Fallback"))?.Elements() ?? [])
                    ReadRunContent(child, properties, format, link);
                break;
            default:
                // Page breaks, comment marks and numbers that Word draws by itself.
                break;
        }
    }

    private void AddText(string text, XElement? properties, MarkdownTextFormats format, MarkdownLink? link)
    {
        if (text.Length == 0) return;
        string style = document.Styles.FullNameOf(properties.Val("rStyle"));
        if (style == WordMarks.MathStyle)
        {
            _content.Pieces.Add(new MarkdownMathPiece(text, format & ~MarkdownTextFormats.Code, link));
        }
        else if (style == WordMarks.PictureLinkStyle && link is not null)
        {
            _content.Pieces.Add(new MarkdownPicturePiece(link.Url, text == link.Url ? "" : text, link.Title));
        }
        else if (_content.Pieces is [.., MarkdownTextPiece last] && last.Format == format && last.Link == link)
        {
            _content.Pieces[^1] = last with { Text = last.Text + text };
        }
        else
        {
            _content.Pieces.Add(new MarkdownTextPiece(text, format, link));
        }
    }

    private static string ReadSign(XElement sign)
    {
        string code = sign.Attr("char") ?? "";
        if (!int.TryParse(code, System.Globalization.NumberStyles.HexNumber, null, out int number)) return "";
        // Picture fonts keep their signs in a range of their own, from F000.
        bool isPicture = number is >= 0xF000 and <= 0xF0FF;
        if (isPicture) return PictureSigns.GetValueOrDefault(number - 0xF000, "");
        return number is > 0x1F and < 0xD800 ? ((char)number).ToString() : "";
    }

    /// <summary>A word with its reading above it becomes the word and the reading in brackets.</summary>
    private void ReadRuby(XElement ruby, MarkdownLink? link)
    {
        ReadChildren(ruby.Child("rubyBase"), link);
        string reading = string.Concat(ruby.Child("rt")?.Inside("t").Select(text => text.Value) ?? []);
        if (reading.Length > 0) AddText($"（{reading}）", null, MarkdownTextFormats.None, link);
    }

    private void ReadDrawing(XElement drawing, MarkdownLink? link)
    {
        XElement? description = drawing.Inside("docPr").FirstOrDefault();
        MarkdownLink? target = ReadPictureLink(description) ?? link;
        foreach (XElement element in OutsideTextBoxes(drawing))
        {
            switch (element.Name.LocalName)
            {
                case "blip":
                    XElement? picture = element.Ancestors().FirstOrDefault(parent => parent.Is("pic"));
                    AddPicture(element, description, picture?.Inside("cNvPr").FirstOrDefault(), target);
                    break;
                case "imagedata":
                    AddPicture(element, null, null, target);
                    break;
                case "txbxContent":
                    _content.TextBoxes.Add(element);
                    break;
                case "chart" or "relIds":
                    document.HasLostContent = true;
                    break;
                case "rect" when element.Attr("hr") is "t" or "true":
                    _content.HasLine = true;
                    break;
                default:
                    // Only says how the drawing looks.
                    break;
            }
        }
    }

    /// <summary>All elements of a drawing, without what stands inside its text boxes and without second versions.</summary>
    private static IEnumerable<XElement> OutsideTextBoxes(XElement parent)
    {
        foreach (XElement child in parent.Elements())
        {
            yield return child;
            if (child.Is("txbxContent") || child.Is("Fallback")) continue;
            foreach (XElement inner in OutsideTextBoxes(child)) yield return inner;
        }
    }

    private MarkdownLink? ReadPictureLink(XElement? description) =>
        part.FindTarget(description.Child("hlinkClick").Attr("id")) is { IsExternal: true } target ? new MarkdownLink(target.Address) : null;

    private void AddPicture(XElement reference, XElement? description, XElement? picture, MarkdownLink? link)
    {
        WordTarget? target = part.FindTarget(reference.Attr("embed") ?? reference.Attr("link") ?? reference.Attr("id"));
        if (target is null) return;
        string? url = target.IsExternal
            ? target.Address
            : document.Pictures.Add(target.Address, description.Attr("name"), picture.Attr("name"));
        if (url is null) return;
        string text = CleanDescription(description.Attr("descr") ?? reference.Attr("title") ?? "");
        string title = description.Attr("title") ?? "";
        _content.Pieces.Add(new MarkdownPicturePiece(url, text, title == text ? "" : title, Link: link));
    }

    /// <summary>
    /// The description of a picture on one line. When Word wrote it, a note about that follows after an empty line.
    /// </summary>
    private static string CleanDescription(string description)
    {
        string text = description.ReplaceLineEndings("\n").Split("\n\n")[0];
        return string.Join(' ', text.Split(['\n', '\t', ' '], StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Turns the sign of a box at the start of a list item into the box of a task.</summary>
    public static void ReadCheckBox(List<MarkdownInlinePiece> pieces)
    {
        if (pieces is not [MarkdownTextPiece first, ..]) return;
        bool isOpen = first.Text.StartsWith(OpenBox, StringComparison.Ordinal);
        if (!isOpen && !first.Text.StartsWith(CheckedBox, StringComparison.Ordinal) && !first.Text.StartsWith('☒')) return;
        pieces[0] = first with { Text = first.Text[1..] };
        pieces.Insert(0, new MarkdownCheckBoxPiece(!isOpen));
    }
}
