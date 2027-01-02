using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Something on a page that keeps its own place in the order of reading.</summary>
internal abstract record PageBlock(Box Bounds, int Column)
{
    /// <summary>It may have moved away from the text that speaks of it, so text around it can belong together.</summary>
    public virtual bool IsFloating => false;
}

/// <summary>A line of ordinary text.</summary>
internal sealed record LineBlock(TextLine Line) : PageBlock(Line.Bounds, Line.Column);

/// <summary>What a picture shows, which gives its file a name.</summary>
internal enum PictureKind
{
    Picture,
    Figure,
    Table,
    Formula,
    Page
}

/// <summary>An area that is shown as a picture.</summary>
/// <param name="Area">What the picture shows.</param>
/// <param name="PageArea">The whole page.</param>
/// <param name="DotsPerInch">How fine the picture has to be.</param>
/// <param name="IsPhoto">Whether all of it is a picture already, so it can be saved like a photo.</param>
internal sealed record PictureBlock(PictureKind Kind, Box Area, Box PageArea, Caption? Caption, double DotsPerInch, bool IsPhoto, Box Bounds, int Column)
    : PageBlock(Bounds, Column)
{
    private const double SmallestFigure = 90;

    /// <summary>A large picture without a caption can interrupt a sentence as well. A small one may be a formula, which belongs where it is.</summary>
    public bool CanInterrupt => Kind == PictureKind.Picture && Area.Height > SmallestFigure;

    public override bool IsFloating => Caption is not null;
}

/// <summary>A caption beside the text whose figure or table was not found. Its lines must not get between those of the text.</summary>
internal sealed record CaptionBlock(Caption Caption, Box Bounds, int Column) : PageBlock(Bounds, Column)
{
    public override bool IsFloating => true;
}

/// <param name="Rows">The letters of each cell. The first row is the header.</param>
internal sealed record TableBlock(List<List<List<TextLine>>> Rows, List<ColumnAlignment> Alignments, Caption? Caption, Box Bounds, int Column)
    : PageBlock(Bounds, Column)
{
    public override bool IsFloating => Caption is not null;
}

/// <summary>Program code or an algorithm.</summary>
internal sealed record CodeBlock(string Text, Caption? Caption, Box Bounds, int Column) : PageBlock(Bounds, Column)
{
    public override bool IsFloating => Caption is not null;
}

/// <summary>A formula on a line of its own.</summary>
internal sealed record FormulaBlock(string Latex, Box Bounds, int Column) : PageBlock(Bounds, Column);

/// <summary>What one page holds.</summary>
/// <param name="IsPicture">Whether the page was scanned and has no text.</param>
internal sealed record PageLayout(PageObjects Objects, Columns Columns, List<PageBlock> Blocks, bool IsPicture = false);
