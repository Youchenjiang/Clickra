using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>A part of a document as Markdown knows it, without the look it has in Word.</summary>
internal abstract record DocumentBlock;

internal sealed record HeadingPart(int Level, IReadOnlyList<MarkdownInlinePiece> Content) : DocumentBlock;

internal sealed record ParagraphPart(IReadOnlyList<MarkdownInlinePiece> Content) : DocumentBlock;

internal sealed record CodePart(string Text, string Language) : DocumentBlock;

/// <summary>A formula in LaTeX on lines of its own.</summary>
internal sealed record MathPart(string Latex) : DocumentBlock;

internal sealed record RulePart : DocumentBlock;

/// <param name="Blocks">What is quoted.</param>
/// <param name="AlertKind">NOTE, WARNING or another kind of notice, or empty for a quote.</param>
internal sealed record QuotePart(IReadOnlyList<DocumentBlock> Blocks, string AlertKind) : DocumentBlock;

/// <param name="Start">Number of the first item, or null for bullets.</param>
/// <param name="Items">The blocks of each item.</param>
internal sealed record ListPart(int? Start, List<List<DocumentBlock>> Items) : DocumentBlock;

/// <summary>A table. The first row is its header, which every table in Markdown has.</summary>
internal sealed record TablePart(IReadOnlyList<IReadOnlyList<IReadOnlyList<DocumentBlock>>> Rows, List<ColumnAlignment> Alignments)
    : DocumentBlock;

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
    IReadOnlyList<DocumentBlock> Blocks,
    IReadOnlyList<IReadOnlyList<DocumentBlock>> Notes,
    string? FrontMatter,
    IReadOnlyDictionary<string, string> Anchors,
    bool HasLostContent);
