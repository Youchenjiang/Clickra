using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;

/// <summary>The direction a line of text runs in.</summary>
internal enum TextTurn
{
    Upright,

    /// <summary>From bottom to top, as on the back of some books.</summary>
    ReadsUp,

    /// <summary>From top to bottom, turned to the right.</summary>
    ReadsDown,
}

/// <summary>A slanted rectangle around text. The corners run clockwise from the top left.</summary>
internal readonly record struct TextRegion(PointD TopLeft, PointD TopRight, PointD BottomRight, PointD BottomLeft)
{
    public double Width => Math.Max(TopLeft.DistanceTo(TopRight), BottomLeft.DistanceTo(BottomRight));
    public double Height => Math.Max(TopLeft.DistanceTo(BottomLeft), TopRight.DistanceTo(BottomRight));
    public RectD Bounds => RectD.Around([TopLeft, TopRight, BottomRight, BottomLeft]);

    /// <summary>A point inside, given by its shares of the width and height.</summary>
    public PointD At(double across, double down)
    {
        PointD top = TopLeft + (TopRight - TopLeft) * across, bottom = BottomLeft + (BottomRight - BottomLeft) * across;
        return top + (bottom - top) * down;
    }

    public TextRegion Scale(double x, double y)
    {
        PointD Map(PointD point) => new(point.X * x, point.Y * y);
        return new TextRegion(Map(TopLeft), Map(TopRight), Map(BottomRight), Map(BottomLeft));
    }

    /// <summary>Puts four corners in order, starting at the top left.</summary>
    public static TextRegion FromCorners(IReadOnlyList<PointD> corners)
    {
        PointD[] byX = corners.OrderBy(corner => corner.X).ToArray();
        PointD[] left = byX[..2].OrderBy(corner => corner.Y).ToArray(), right = byX[2..].OrderBy(corner => corner.Y).ToArray();
        return new TextRegion(left[0], right[0], right[1], left[1]);
    }
}

/// <summary>A recognized character and the place of its middle along the line, from 0 to 1.</summary>
internal readonly record struct RecognizedCharacter(string Text, double Position);

/// <summary>A line of text in the picture, and how sure the model is of it (0 to 1).</summary>
internal sealed record RecognizedLine(
    TextRegion Region, TextTurn Turn, IReadOnlyList<RecognizedCharacter> Characters, double Score)
{
    public string Text => string.Concat(Characters.Select(character => character.Text));
}
