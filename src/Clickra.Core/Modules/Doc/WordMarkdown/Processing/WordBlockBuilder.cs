using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>What the style of a paragraph below a picture says about it.</summary>
internal enum WordCaptionKind
{
    Unknown,
    /// <summary>A caption that was a paragraph of its own.</summary>
    Paragraph,
    /// <summary>The text of the picture, written by Clickra.</summary>
    PictureText
}

/// <summary>
/// Puts paragraphs together into lists, code blocks and quotes. Word keeps a document as one row of paragraphs, and
/// only their indents and numbers say what belongs together.
/// </summary>
internal sealed class WordBlockBuilder
{
    /// <summary>Indents that differ by less than this, in twentieths of a point, count as the same.</summary>
    private const int IndentTolerance = 60;

    private sealed record OpenList(ListPart List, string ListId, int Level, int TextIndent);

    private readonly List<IDocumentBlock> _blocks = [];
    private readonly List<OpenList> _lists = [];
    private string? _codeKind;
    private int _emptyCodeLines;
    private bool _endsWholeCode;
    private List<IDocumentBlock>? _quote;

    public IReadOnlyList<IDocumentBlock> Blocks => _blocks;

    /// <summary>
    /// Adds a block, to the list item above it when it is indented like the text of that item. Text at the edge of the
    /// page never belongs to an item, also when the list stands there too.
    /// </summary>
    public void Add(IDocumentBlock block, int indent)
    {
        EndGroups();
        CloseLists(list => indent <= IndentTolerance || list.TextIndent > indent + IndentTolerance);
        Target.Add(block);
    }

    public void AddItem(IDocumentBlock block, WordNumber number, int textIndent)
    {
        EndGroups();
        CloseLists(list => list.ListId == number.ListId ? list.Level > number.Level : list.TextIndent > textIndent + IndentTolerance);
        if (_lists is [.., var last] && Continues(last, number)) last.List.Items.Add([block]);
        else StartList(block, number, textIndent);
    }

    /// <summary>Adds a paragraph of code. Paragraphs of one kind that follow each other are one block.</summary>
    /// <param name="kind">Name of the style, or empty for code that only its font shows.</param>
    public void AddCode(string text, string language, string kind, int indent)
    {
        int emptyLines = _emptyCodeLines;
        // A style is for one line or, with breaks between the lines, for a whole block.
        bool isWhole = kind.Length > 0 && (text.Contains('\n') || _endsWholeCode);
        _endsWholeCode = kind.Length > 0 && text.Contains('\n');
        if (_codeKind == kind && !isWhole && Target is [.., CodePart last])
        {
            _emptyCodeLines = 0;
            Target[^1] = last with { Text = last.Text + new string('\n', emptyLines + 1) + text };
            return;
        }
        Add(new CodePart(text, language), indent);
        _codeKind = kind;
    }

    public void AddQuoted(IDocumentBlock block, int indent)
    {
        List<IDocumentBlock>? open = _quote;
        if (open is null)
        {
            open = [];
            Add(new QuotePart(open, ""), indent);
            _quote = open;
        }
        open.Add(block);
    }

    /// <summary>An empty paragraph is only space. It is a line of code when its neighbors are.</summary>
    public void AddGap()
    {
        _quote = null;
        if (_codeKind is { Length: 0 }) _emptyCodeLines++;
        else _codeKind = null;
    }

    /// <summary>The text of a picture stands below it again as a caption; in Markdown it is written once.</summary>
    public bool TryAddPictureCaption(string caption, WordCaptionKind kind)
    {
        if (Target is not [.., ParagraphPart { Content: [MarkdownPicturePiece picture] }]) return false;
        bool isSame = kind == WordCaptionKind.PictureText || (kind == WordCaptionKind.Unknown && picture.AlternativeText == caption);
        if (!isSame) return false;
        Target[^1] = new ParagraphPart([picture with { AlternativeText = caption }]);
        return true;
    }

    private List<IDocumentBlock> Target => _lists is [.., var last] ? last.List.Items[^1] : _blocks;

    private static bool Continues(OpenList list, WordNumber number) =>
        list.ListId == number.ListId && list.Level == number.Level && number.IsBullet == (list.List.Start is null)
        && (number.IsBullet || number.Value == list.List.Start + list.List.Items.Count);

    private void StartList(IDocumentBlock block, WordNumber number, int textIndent)
    {
        // A list beside the last one, and not inside its item, stands at the same indent.
        if (_lists is [.., var last] && (last.ListId == number.ListId
                ? last.Level == number.Level
                : textIndent - last.TextIndent <= IndentTolerance))
        {
            _lists.RemoveAt(_lists.Count - 1);
        }
        var list = new ListPart(number.IsBullet ? null : number.Value, [[block]]);
        Target.Add(list);
        _lists.Add(new OpenList(list, number.ListId, number.Level, textIndent));
    }

    private void CloseLists(Predicate<OpenList> isClosed)
    {
        while (_lists is [.., var last] && isClosed(last)) _lists.RemoveAt(_lists.Count - 1);
    }

    private void EndGroups()
    {
        _codeKind = null;
        _emptyCodeLines = 0;
        _quote = null;
    }
}
