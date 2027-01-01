using Clickra.Core.MarkdownText;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Everything read from a Word document.</summary>
/// <param name="HasLostContent">Whether the document has charts or diagrams, which are not pictures or text.</param>
internal sealed record WordContent(
    IReadOnlyList<IDocumentBlock> Blocks,
    IReadOnlyList<IReadOnlyList<IDocumentBlock>> Notes,
    string? FrontMatter,
    IReadOnlyDictionary<string, string> Anchors,
    bool HasLostContent) : MarkdownContent(Blocks, Notes, FrontMatter, Anchors);
