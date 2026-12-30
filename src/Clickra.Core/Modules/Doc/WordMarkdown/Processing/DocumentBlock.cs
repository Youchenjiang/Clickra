using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>A part of a document as Markdown knows it, without the look it has in Word.</summary>
internal interface IDocumentBlock;

internal sealed record HeadingPart(int Level, IReadOnlyList<MarkdownInlinePiece> Content) : IDocumentBlock;

internal sealed record ParagraphPart(IReadOnlyList<MarkdownInlinePiece> Content) : IDocumentBlock;

internal sealed record CodePart(string Text, string Language) : IDocumentBlock;

/// <summary>A formula in LaTeX on lines of its own.</summary>
internal sealed record MathPart(string Latex) : IDocumentBlock;

internal sealed record RulePart : IDocumentBlock
{
    public static RulePart Instance { get; } = new();
}

/// <param name="Blocks">What is quoted.</param>
/// <param name="AlertKind">NOTE, WARNING or another kind of notice, or empty for a quote.</param>
internal sealed record QuotePart(IReadOnlyList<IDocumentBlock> Blocks, string AlertKind) : IDocumentBlock;

/// <param name="Start">Number of the first item, or null for bullets.</param>
/// <param name="Items">The blocks of each item.</param>
internal sealed record ListPart(int? Start, List<List<IDocumentBlock>> Items) : IDocumentBlock;

/// <summary>A table. The first row is its header, which every table in Markdown has.</summary>
internal sealed record TablePart(IReadOnlyList<IReadOnlyList<IReadOnlyList<IDocumentBlock>>> Rows, List<ColumnAlignment> Alignments)
    : IDocumentBlock;

internal enum ColumnAlignment
{
    None,
    Left,
    Center,
    Right
}

/// <summary>Everything read from a Word document.</summary>
/// <param name="Notes">Footnotes and endnotes, in the order of their marks in the text.</param>
/// <param name="FrontMatter">Settings from the start of the Markdown file that the document was made from.</param>
/// <param name="Anchors">Addresses of headings, by the bookmarks that links in the document lead to.</param>
/// <param name="HasLostContent">Whether the document has charts or diagrams, which are not pictures or text.</param>
internal sealed record WordContent(
    IReadOnlyList<IDocumentBlock> Blocks,
    IReadOnlyList<IReadOnlyList<IDocumentBlock>> Notes,
    string? FrontMatter,
    IReadOnlyDictionary<string, string> Anchors,
    bool HasLostContent);
