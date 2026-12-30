using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Writes the content of a document as a Markdown file.</summary>
internal sealed class MarkdownDocumentWriter
{
    private const string NoteIndent = "    ";
    private const int MinFenceLength = 3;

    private readonly IReadOnlyDictionary<string, string> _anchors;

    private MarkdownDocumentWriter(IReadOnlyDictionary<string, string> anchors) => _anchors = anchors;

    public static string Write(WordContent content)
    {
        var writer = new MarkdownDocumentWriter(content.Anchors);
        var parts = new List<string>();
        if (content.FrontMatter is { } frontMatter) parts.Add($"---\n{frontMatter}\n---");
        parts.AddRange(writer.WriteBlocks(content.Blocks));
        parts.AddRange(content.Notes.Select(writer.WriteNote));
        return string.Join("\n\n", parts) + "\n";
    }

    private List<string> WriteBlocks(IReadOnlyList<IDocumentBlock> blocks)
    {
        var texts = new List<string>();
        bool usesOtherSign = false;
        for (int i = 0; i < blocks.Count; i++)
        {
            // Two lists of one kind that follow each other are one list, unless their signs differ.
            usesOtherSign = i > 0 && !usesOtherSign && blocks[i] is ListPart list && blocks[i - 1] is ListPart before
                && list.Start is null == before.Start is null;
            string text = blocks[i] is ListPart current ? WriteList(current, usesOtherSign) : WriteBlock(blocks[i]);
            if (text.Length > 0) texts.Add(text);
        }
        return texts;
    }

    private string WriteBlock(IDocumentBlock block) => block switch
    {
        HeadingPart heading => WriteHeading(heading),
        ParagraphPart paragraph => WriteInline(paragraph.Content, InlinePlace.Paragraph),
        CodePart code => WriteCode(code),
        MathPart math => $"$$\n{math.Latex.Trim('\n')}\n$$",
        QuotePart quote => WriteQuote(quote),
        TablePart table => WriteTable(table),
        RulePart => "---",
        _ => ""
    };

    private string WriteHeading(HeadingPart heading)
    {
        string text = WriteInline(heading.Content, InlinePlace.Heading);
        // Signs at the end would be taken for the closing ones of the heading.
        if (text.EndsWith('#')) text = text[..^1] + "\\#";
        return text.Length == 0 ? "" : $"{new string('#', heading.Level)} {text}";
    }

    private static string WriteCode(CodePart code)
    {
        string text = code.Text.TrimEnd('\n');
        int longest = 0;
        foreach (string line in text.Split('\n'))
        {
            string start = line.TrimStart();
            longest = Math.Max(longest, start.Length - start.TrimStart('`').Length);
        }
        string fence = new('`', Math.Max(MinFenceLength, longest + 1));
        return $"{fence}{code.Language}\n{text}\n{fence}";
    }

    private string WriteQuote(QuotePart quote)
    {
        string text = string.Join("\n\n", WriteBlocks(quote.Blocks));
        if (quote.AlertKind.Length > 0) text = $"[!{quote.AlertKind}]\n{text}";
        return string.Join('\n', text.Split('\n').Select(line => line.Length == 0 ? ">" : $"> {line}"));
    }

    private string WriteList(ListPart list, bool usesOtherSign)
    {
        var items = new List<string>();
        string bullet = usesOtherSign ? "* " : "- ";
        char afterNumber = usesOtherSign ? ')' : '.';
        for (int i = 0; i < list.Items.Count; i++)
        {
            string sign = list.Start is { } start ? $"{start + i}{afterNumber} " : bullet;
            items.Add(sign + Indent(WriteItem(list.Items[i]), new string(' ', sign.Length)));
        }
        return string.Join('\n', items);
    }

    private string WriteItem(List<IDocumentBlock> blocks)
    {
        string box = "";
        if (blocks is [ParagraphPart { Content: [MarkdownCheckBoxPiece task, ..] } first, ..])
        {
            box = task.IsChecked ? "[x] " : "[ ] ";
            blocks = [new ParagraphPart(first.Content.Skip(1).ToList()), .. blocks.Skip(1)];
        }
        List<string> texts = WriteBlocks(blocks);
        // An item with one paragraph and lists below it needs no empty lines.
        bool isPlain = blocks.Skip(1).All(block => block is ListPart);
        return box + string.Join(isPlain ? "\n" : "\n\n", texts);
    }

    private string WriteNote(IReadOnlyList<IDocumentBlock> note, int index) =>
        $"[^{index + 1}]: {Indent(string.Join("\n\n", WriteBlocks(note)), NoteIndent)}";

    /// <summary>Indents all lines but the first.</summary>
    private static string Indent(string text, string indent)
    {
        string[] lines = text.Split('\n');
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length > 0) lines[i] = indent + lines[i];
        }
        return string.Join('\n', lines);
    }

    private string WriteTable(TablePart table)
    {
        var lines = new List<string> { WriteRow(table.Rows[0].Select(WriteCell)), WriteRow(table.Alignments.ConvertAll(WriteAlignment)) };
        lines.AddRange(table.Rows.Skip(1).Select(row => WriteRow(row.Select(WriteCell))));
        return string.Join('\n', lines);
    }

    private static string WriteRow(IEnumerable<string> cells) => $"| {string.Join(" | ", cells)} |";

    private static string WriteAlignment(ColumnAlignment alignment) => alignment switch
    {
        ColumnAlignment.Left => ":---",
        ColumnAlignment.Center => ":---:",
        ColumnAlignment.Right => "---:",
        _ => "---"
    };

    /// <summary>A cell is one line in Markdown, so everything in it stands in that line.</summary>
    private string WriteCell(IReadOnlyList<IDocumentBlock> blocks) =>
        string.Join("<br>", blocks.SelectMany(WriteInCell).Where(line => line.Length > 0));

    private IEnumerable<string> WriteInCell(IDocumentBlock block) => block switch
    {
        ParagraphPart paragraph => [WriteInline(paragraph.Content, InlinePlace.TableCell)],
        HeadingPart heading => [WriteInline(heading.Content, InlinePlace.TableCell)],
        CodePart code => code.Text.Split('\n').Select(line =>
            WriteInline([new MarkdownTextPiece(line, MarkdownTextFormats.Code)], InlinePlace.TableCell)),
        MathPart math => [WriteInline([new MarkdownMathPiece(math.Latex.ReplaceLineEndings(" "))], InlinePlace.TableCell)],
        QuotePart quote => quote.Blocks.SelectMany(WriteInCell),
        ListPart list => list.Items.SelectMany((item, index) => WriteItemInCell(list, item, index)),
        TablePart table => table.Rows.Select(row => string.Join(' ', row.SelectMany(cell => cell.SelectMany(WriteInCell)))),
        _ => []
    };

    private IEnumerable<string> WriteItemInCell(ListPart list, List<IDocumentBlock> item, int index)
    {
        string sign = list.Start is { } start ? $"{start + index}. " : "• ";
        return item.SelectMany(WriteInCell).Select((line, number) => number == 0 ? sign + line : line);
    }

    private string WriteInline(IReadOnlyList<MarkdownInlinePiece> pieces, InlinePlace place) =>
        MarkdownInlineWriter.Write(pieces.Select(PrepareAddress).ToList(), place);

    /// <summary>Turns links to a bookmark into links to its heading. Markdown has no other places to link to.</summary>
    private MarkdownInlinePiece PrepareAddress(MarkdownInlinePiece piece)
    {
        if (piece is MarkdownPicturePiece picture) piece = picture with { Url = FormatUrl(picture.Url) };
        if (piece.Link is not { } link) return piece;
        if (!link.Url.StartsWith('#')) return piece with { Link = link with { Url = FormatUrl(link.Url) } };
        return piece with { Link = _anchors.TryGetValue(link.Url[1..], out string? anchor) ? link with { Url = "#" + anchor } : null };
    }

    /// <summary>Spaces and single brackets would end an address.</summary>
    private static string FormatUrl(string url)
    {
        string formatted = url.Replace(" ", "%20", StringComparison.Ordinal).Replace("<", "%3C", StringComparison.Ordinal);
        return formatted.Count(ch => ch == '(') == formatted.Count(ch => ch == ')')
            ? formatted
            : formatted.Replace("(", "%28", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal);
    }
}
