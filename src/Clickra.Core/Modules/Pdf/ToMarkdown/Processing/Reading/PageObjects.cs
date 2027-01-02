namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>A straight, upright line, such as the ones between the rows of a table.</summary>
internal sealed record Rule(bool IsHorizontal, Box Box)
{
    /// <summary>Distance from the top for a horizontal line, from the left for a vertical one.</summary>
    public double Position => IsHorizontal ? Box.CenterY : Box.CenterX;
    public double Start => IsHorizontal ? Box.Left : Box.Top;
    public double End => IsHorizontal ? Box.Right : Box.Bottom;
    public double Length => End - Start;
}

/// <param name="Box">Where the picture is.</param>
/// <param name="DotsPerInch">How fine the picture is at the size it is shown.</param>
internal sealed record PagePicture(Box Box, double DotsPerInch);

/// <summary>Everything on a page that matters for its text, tables and figures.</summary>
/// <param name="TurnedText">Places of letters that do not run from left to right, such as the title of an axis.</param>
/// <param name="Drawings">Places of drawn lines and shapes.</param>
internal sealed record PageObjects(
    int Number,
    double Width,
    double Height,
    List<Glyph> Glyphs,
    List<Box> TurnedText,
    List<Rule> Rules,
    List<Box> Drawings,
    List<PagePicture> Pictures)
{
    public Box Area => new(0, 0, Width, Height);
}
