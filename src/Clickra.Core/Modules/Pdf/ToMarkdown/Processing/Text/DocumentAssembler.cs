using System.Text.RegularExpressions;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>Saves the picture of an area and returns its address, or null when the page can't be drawn.</summary>
internal delegate string? PictureSaver(int page, PictureBlock picture);

/// <summary>Puts the pages together to one document. Figures and tables come after the paragraph or list around them.</summary>
internal sealed class DocumentAssembler
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    private static readonly Regex AbstractStart = new(@"^(?<name>Abstract|Summary|摘\s*要)\s*(?:[—–:：]|\.\s*[-—–]?|-)\s*(?=\S)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Patience);
    private static readonly Regex CaptionLabel = new(@"^\p{L}+\.?\s*(?:[A-Z]\.?)?(?:\d+(?:[.\-–]\d+)*[a-z]?|[IVXLC]+\b)", RegexOptions.CultureInvariant, Patience);

    /// <summary>A paragraph with its page, or something that is no text.</summary>
    private sealed record Part(int Page, PageBlock? Block, Paragraph? Paragraph, bool StartsRun, bool IsAside);

    private readonly List<IDocumentBlock> _blocks = [];
    private readonly List<IDocumentBlock> _waiting = [];
    private readonly List<List<Footnote>> _notes = [];
    private readonly List<IReadOnlyList<IDocumentBlock>> _noteTexts = [];
    private readonly Hyphenation _hyphenation = new();
    private readonly InlineText _inline;
    private readonly DocumentStyle _style;
    private readonly PictureSaver _savePicture;
    private readonly List<Part> _parts = [];
    private readonly FrontMatter? _front;
    private int _page;
    private int? _references;

    public static MarkdownContent Assemble(List<PageLayout> pages, PictureSaver savePicture) => new DocumentAssembler(pages, savePicture).Assemble();

    private DocumentAssembler(List<PageLayout> pages, PictureSaver savePicture)
    {
        _savePicture = savePicture;
        _inline = new InlineText(_hyphenation);
        foreach (TextLine line in pages.SelectMany(page => page.Blocks).OfType<LineBlock>().Select(block => block.Line)) _hyphenation.Learn(line.Text);

        double bodySize = new DocumentStyle(ReadLines(pages)).BodySize;
        if (pages.Count > 0) _front = FrontMatter.Take(pages[0], bodySize);
        foreach (PageLayout page in pages) _notes.Add(FootnoteFinder.Take(page, bodySize));
        _style = new DocumentStyle(ReadLines(pages));
        CreateParts(pages);
        _style.FindLevels(_parts.Where(part => part.Paragraph is not null).Select(part => part.Paragraph!));
        JoinAcrossColumns();
    }

    private static List<List<TextLine>> ReadLines(List<PageLayout> pages) => pages.SelectMany(ReadingOrder.Sort)
        .Select(run => run.Blocks.OfType<LineBlock>().Select(block => block.Line).ToList()).Where(run => run.Count > 0).ToList();

    private void CreateParts(List<PageLayout> pages)
    {
        var builder = new ParagraphBuilder(_style);
        for (int i = 0; i < pages.Count; i++)
        {
            foreach (ReadingRun run in ReadingOrder.Sort(pages[i]))
            {
                bool starts = true;
                var lines = new List<TextLine>();
                void Close()
                {
                    foreach (Paragraph paragraph in builder.Build(lines))
                    {
                        _style.IsInReferences |= Shared.Layout.ReferenceSectionDetector.IsHeadingText(paragraph.Text);
                        _parts.Add(new Part(i, null, paragraph, starts, run.IsAside));
                        starts = false;
                    }
                    lines.Clear();
                }
                foreach (PageBlock block in run.Blocks)
                {
                    if (block is LineBlock line)
                    {
                        // The entries below this heading look different, so it has to be known before they are read.
                        if (Shared.Layout.ReferenceSectionDetector.IsHeadingText(line.Line.Text)) Close();
                        lines.Add(line.Line);
                        if (Shared.Layout.ReferenceSectionDetector.IsHeadingText(line.Line.Text)) Close();
                        continue;
                    }
                    Close();
                    _parts.Add(new Part(i, block, null, starts, run.IsAside));
                    if (!block.IsFloating) starts = false;
                }
                Close();
            }
        }
    }

    /// <summary>A paragraph can go on in the next column or on the next page, behind figures and tables at its top or notes beside it.</summary>
    private void JoinAcrossColumns()
    {
        var builder = new ParagraphBuilder(_style);
        int last = -1;
        bool isInterrupted = false;
        for (int i = 0; i < _parts.Count; i++)
        {
            if (_parts[i].IsAside) continue;
            if (_parts[i].Block is { } block)
            {
                if (block is PictureBlock { CanInterrupt: true }) isInterrupted = true;
                else if (!block.IsFloating) last = -1;
                continue;
            }
            Paragraph paragraph = _parts[i].Paragraph!;
            bool isJoined = last >= 0 && HasJumped(last, i) && builder.Continues(_parts[last].Paragraph!, paragraph) && (!isInterrupted || char.IsLower(paragraph.First.Text[0]));
            if (!isJoined)
            {
                isInterrupted = last >= 0 && builder.IsNoteBelow(_parts[last].Paragraph!, paragraph);
                if (!isInterrupted) last = i;
                continue;
            }
            isInterrupted = false;
            _parts[last].Paragraph!.Lines.AddRange(paragraph.Lines);
            _parts.RemoveAt(i);
            i--;
        }
    }

    private bool HasJumped(int last, int index)
    {
        for (int i = last + 1; i <= index; i++)
        {
            if (_parts[i].StartsRun || _parts[i].Block is { IsFloating: true } or PictureBlock { CanInterrupt: true }) return true;
        }
        return false;
    }

    private MarkdownContent Assemble()
    {
        AddFrontMatter();
        var list = new ListBuilder();
        foreach (Part part in _parts)
        {
            _page = part.Page;
            if (part.Paragraph is null)
            {
                AddBlock(part.Block!, list);
                continue;
            }
            if (part.Paragraph.Mark is { IsLabel: false } mark && _style.GetLevel(part.Paragraph) is null) AddListItem(part.Paragraph, mark, list);
            else AddParagraph(part.Paragraph, list);
        }
        CloseList(list);
        AddWaiting();
        for (int i = 0; i < _notes.Count; i++) AddUnusedNotes(i);
        return new MarkdownContent(_blocks, _noteTexts, null, new Dictionary<string, string>());
    }

    private void AddFrontMatter()
    {
        if (_front is null) return;
        _blocks.Add(new HeadingPart(1, Write(_front.Title, isHeading: true)));
        foreach (List<TextLine> group in _front.Groups)
        {
            bool isText = group.Count > 2 && group.TrueForAll(line => line.Text.Length > 60);
            _blocks.Add(new ParagraphPart(_inline.Write(group, FindNote, keepsLines: !isText)));
        }
    }

    private List<MarkdownInlinePiece> Write(List<TextLine> lines, bool isHeading = false) => _inline.Write(lines, FindNote, isHeading: isHeading);

    private void AddParagraph(Paragraph paragraph, ListBuilder list)
    {
        CloseList(list);
        if (_style.GetLevel(paragraph) is { } level)
        {
            bool isReferences = Shared.Layout.ReferenceSectionDetector.IsHeadingText(paragraph.Text);
            if (isReferences || _references is not null) _references = isReferences ? _blocks.Count : null;
            _blocks.Add(new HeadingPart(level, Write(paragraph.Lines, isHeading: true)));
            return;
        }
        if (AbstractStart.Match(paragraph.First.Text) is { Success: true } start)
        {
            _blocks.Add(new HeadingPart(2, [new MarkdownTextPiece(start.Groups["name"].Value)]));
            int letters = start.Value.Count(letter => !char.IsWhiteSpace(letter));
            paragraph.Lines[0] = new TextLine(paragraph.First.Glyphs.Skip(letters).ToList());
        }
        _blocks.Add(new ParagraphPart(Write(paragraph.Lines)));
    }

    private void AddListItem(Paragraph paragraph, ListMark mark, ListBuilder list)
    {
        List<TextLine> lines = [.. paragraph.Lines];
        if (mark.Remove(lines[0]) is { } first) lines[0] = first;
        else lines.RemoveAt(0);
        if (!list.Accepts(paragraph, mark)) CloseList(list);
        list.Add(paragraph, mark, new ParagraphPart(Write(lines)));
    }

    private void CloseList(ListBuilder list)
    {
        if (list.Close() is not { } part) return;
        _blocks.Add(part);
        AddWaiting();
    }

    private void AddBlock(PageBlock block, ListBuilder list)
    {
        if (block.IsFloating)
        {
            _waiting.AddRange(Convert(block));
            if (!list.IsOpen) AddWaiting();
            return;
        }
        CloseList(list);
        _blocks.AddRange(Convert(block));
    }

    private void AddWaiting()
    {
        // Figures on the last pages belong to the text and not to the list of sources.
        _blocks.InsertRange(_references ?? _blocks.Count, _waiting);
        if (_references is not null) _references += _waiting.Count;
        _waiting.Clear();
    }

    private IEnumerable<IDocumentBlock> Convert(PageBlock block) => block switch
    {
        FormulaBlock formula => [new MathPart(formula.Latex)],
        CodeBlock code => [.. WriteCaption(code.Caption), new CodePart(code.Text, "")],
        TableBlock table => [.. WriteCaption(table.Caption), new TablePart(
            table.Rows.ConvertAll(row => (IReadOnlyList<IReadOnlyList<IDocumentBlock>>)row.ConvertAll(WriteCell)), table.Alignments)],
        PictureBlock picture => WritePicture(picture),
        CaptionBlock caption => WriteCaption(caption.Caption),
        _ => []
    };

    private IReadOnlyList<IDocumentBlock> WriteCell(List<TextLine> lines) => lines.Count == 0 ? [] : [new ParagraphPart(Write(lines))];

    private IEnumerable<IDocumentBlock> WriteCaption(Caption? caption) => caption is null ? [] : [new ParagraphPart(Write(caption.Lines))];

    private List<IDocumentBlock> WritePicture(PictureBlock picture)
    {
        string label = picture.Caption is null ? "" : CaptionLabel.Match(picture.Caption.Lines[0].Text).Value;
        string? address = _savePicture(_page + 1, picture);
        var parts = new List<IDocumentBlock>();
        if (address is not null) parts.Add(new ParagraphPart([new MarkdownPicturePiece(address, label)]));
        // The title of a table stands above it, that of a figure below.
        if (picture.Caption?.Kind == CaptionKind.Figure) parts.AddRange(WriteCaption(picture.Caption));
        else parts.InsertRange(0, WriteCaption(picture.Caption));
        return parts;
    }

    private int? FindNote(string mark)
    {
        Footnote? note = _notes[_page].Find(other => other.Mark == mark);
        if (note is null) return null;
        if (note.Number is { } known) return known;
        List<TextLine> lines = FootnoteFinder.RemoveMark(note);
        note.Number = _noteTexts.Count + 1;
        _noteTexts.Add([]);
        int index = _noteTexts.Count - 1;
        _noteTexts[index] = [new ParagraphPart(_inline.Write(lines))];
        return note.Number;
    }

    /// <summary>Notes whose mark was not found stay as paragraphs, so no text is lost.</summary>
    private void AddUnusedNotes(int page)
    {
        foreach (Footnote note in _notes[page].Where(note => note.Number is null))
            _blocks.Add(new ParagraphPart(_inline.Write(note.Lines)));
    }
}
