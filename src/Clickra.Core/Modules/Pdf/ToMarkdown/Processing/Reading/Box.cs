namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>An upright area of a page in points. The origin is the top left corner of the page.</summary>
internal sealed record Box(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    public double CenterX => (Left + Right) / 2;
    public double CenterY => (Top + Bottom) / 2;
    public double Area => Math.Max(Width, 0) * Math.Max(Height, 0);

    /// <summary>The smallest area that holds all of these. There has to be at least one.</summary>
    public static Box Around(IEnumerable<Box> boxes)
    {
        Box? all = null;
        foreach (Box box in boxes) all = all is null ? box : all.Join(box);
        return all ?? throw new ArgumentException("No areas were given.", nameof(boxes));
    }

    public Box Join(Box other) => new(
        Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

    public Box Grow(double sideways, double upAndDown) => new(Left - sideways, Top - upAndDown, Right + sideways, Bottom + upAndDown);

    public Box Limit(Box area) => new(
        Math.Max(Left, area.Left), Math.Max(Top, area.Top), Math.Min(Right, area.Right), Math.Min(Bottom, area.Bottom));

    /// <summary>Length that both share from left to right; negative when there is a gap between them.</summary>
    public double SharedWidth(Box other) => Math.Min(Right, other.Right) - Math.Max(Left, other.Left);

    /// <summary>Length that both share from top to bottom; negative when there is a gap between them.</summary>
    public double SharedHeight(Box other) => Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);

    public bool Overlaps(Box other) => SharedWidth(other) > 0 && SharedHeight(other) > 0;

    public bool Holds(Box other, double tolerance = 0) =>
        other.Left >= Left - tolerance && other.Right <= Right + tolerance && other.Top >= Top - tolerance && other.Bottom <= Bottom + tolerance;

    public bool HoldsCenterOf(Box other) =>
        other.CenterX >= Left && other.CenterX <= Right && other.CenterY >= Top && other.CenterY <= Bottom;

    /// <summary>The larger of the gaps between both, sideways or up and down; 0 when they touch.</summary>
    public double GapTo(Box other) => Math.Max(0, Math.Max(-SharedWidth(other), -SharedHeight(other)));
}
