using System.Xml.Linq;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Tables, and the quotes and boxes that Word documents build from tables with one cell.</summary>
internal sealed partial class WordDocumentReader
{
    private void ReadTable(WordBlockBuilder builder, XElement table, WordPart part)
    {
        XElement? properties = table.Child("tblPr");
        int indent = properties.Child("tblInd").Attr("w").ToInt() ?? 0;
        List<XElement> rows = FindParts(table, "tr").ToList();
        List<XElement> cells = rows.SelectMany(row => FindParts(row, "tc")).ToList();
        if (cells is [var only] && !IsHeaderCell(only))
        {
            if (IsQuote(properties, only)) builder.Add(ReadQuote(only, part), indent);
            else foreach (IDocumentBlock block in ReadBlocks(only, part)) builder.Add(block, indent);
            return;
        }
        if (cells.Count > 0) builder.Add(ReadCells(rows, part), indent);
    }

    /// <summary>Rows and cells can stand inside marks for form fields and tracked changes.</summary>
    private static IEnumerable<XElement> FindParts(XElement parent, string name) => parent.Elements().SelectMany(child =>
    {
        if (child.Is(name)) return [child];
        return child.Name.LocalName is "sdt" or "sdtContent" or "ins" or "customXml" ? FindParts(child, name) : [];
    });

    private bool IsHeaderCell(XElement cell) =>
        cell.Child("p") is { } paragraph && Styles.NameOf(Styles.StyleOf(paragraph.Child("pPr"))).StartsWith("table header", StringComparison.Ordinal);

    /// <summary>A quote from Markdown is a cell with a bar on its left side and no other line.</summary>
    private bool IsQuote(XElement? tableProperties, XElement cell)
    {
        XElement? borders = tableProperties.Child("tblBorders");
        bool hasBar = HasBorder(borders, "left") && !HasBorder(borders, "right") && !HasBorder(borders, "top") && !HasBorder(borders, "bottom");
        return hasBar || cell.Children("p").All(paragraph => Styles.IsNamed(Styles.StyleOf(paragraph.Child("pPr")), "Quote", "Intense Quote"));
    }

    private QuotePart ReadQuote(XElement cell, WordPart part)
    {
        string alertKind = "";
        var content = new XElement(cell);
        if (content.Child("p") is { } title && Styles.IsNamed(Styles.StyleOf(title.Child("pPr")), WordMarks.AlertTitleStyle))
        {
            alertKind = string.Concat(title.Inside("t").Select(text => text.Value)).Trim().ToUpperInvariant();
            title.Remove();
        }
        // Inside a quote the first indent is that of the bar, not of a list.
        return new QuotePart(ReadBlocks(content, part, WordPlace.Quote), alertKind);
    }

    private TablePart ReadCells(List<XElement> rows, WordPart part)
    {
        List<List<XElement?>> grid = rows.ConvertAll(ReadGridRow);
        int columnCount = grid.Max(row => row.Count);
        foreach (List<XElement?> row in grid) row.AddRange(new XElement?[columnCount - row.Count]);

        List<IReadOnlyList<IReadOnlyList<IDocumentBlock>>> content = grid.ConvertAll<IReadOnlyList<IReadOnlyList<IDocumentBlock>>>(row =>
            row.ConvertAll(cell => cell is null ? [] : ReadBlocks(cell, part, WordPlace.Cell)));
        content[0] = WithoutHeaderFormat(content[0]);
        var alignments = new List<ColumnAlignment>();
        for (int column = 0; column < columnCount; column++) alignments.Add(FindAlignment(grid, column));
        return new TablePart(content, alignments);
    }

    /// <summary>One entry for each column. A cell over several columns or rows stands in its first place alone.</summary>
    private static List<XElement?> ReadGridRow(XElement row)
    {
        var places = new List<XElement?>();
        places.AddRange(new XElement?[Math.Max(0, row.Child("trPr").Val("gridBefore").ToInt() ?? 0)]);
        foreach (XElement cell in FindParts(row, "tc"))
        {
            XElement? properties = cell.Child("tcPr");
            bool continues = properties.Child("vMerge") is { } merge && merge.Attr("val") != "restart";
            places.Add(continues ? null : cell);
            places.AddRange(new XElement?[Math.Clamp((properties.Val("gridSpan").ToInt() ?? 1) - 1, 0, 100)]);
        }
        return places;
    }

    private ColumnAlignment FindAlignment(List<List<XElement?>> grid, int column)
    {
        // The header is often centered over columns that are not.
        IEnumerable<List<XElement?>> rows = grid.Count > 1 ? grid.Skip(1) : grid;
        List<string> alignments = rows.Select(row => row[column]?.Child("p"))
            .Where(paragraph => paragraph is not null && paragraph.Inside("t").Any())
            .Select(paragraph => Styles.FindParagraphProperty(paragraph.Child("pPr"), "jc").Attr("val") ?? "")
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return alignments switch
        {
            ["left" or "start"] => ColumnAlignment.Left,
            ["center"] => ColumnAlignment.Center,
            ["right" or "end"] => ColumnAlignment.Right,
            _ => ColumnAlignment.None
        };
    }

    /// <summary>A header is bold in any case, so bold text in all of it says nothing.</summary>
    private static IReadOnlyList<IReadOnlyList<IDocumentBlock>> WithoutHeaderFormat(IReadOnlyList<IReadOnlyList<IDocumentBlock>> header)
    {
        List<MarkdownInlinePiece> all = header.SelectMany(cell => cell).OfType<ParagraphPart>().SelectMany(paragraph => paragraph.Content).ToList();
        if (!all.TrueForAll(piece => piece.Format.HasFlag(MarkdownTextFormats.Bold) || IsBlank(piece))) return header;
        return header.Select(cell => (IReadOnlyList<IDocumentBlock>)cell.Select(block => block is ParagraphPart paragraph
            ? new ParagraphPart(WithoutFormat(paragraph.Content, MarkdownTextFormats.Bold))
            : block).ToList()).ToList();
    }
}
