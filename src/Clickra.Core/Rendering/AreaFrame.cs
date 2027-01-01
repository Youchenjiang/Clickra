namespace Clickra.Core.Rendering;

/// <summary>The edges a pointer holds while it changes a frame; corners hold two.</summary>
[Flags]
public enum AreaEdges
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
}

/// <summary>
/// A frame someone draws on a picture or a page, measured in that picture's own units. It never leaves the
/// picture, and can keep a fixed shape while it is resized.
/// </summary>
public readonly record struct AreaFrame(double Left, double Top, double Right, double Bottom)
{
    private const double Smallest = 1;

    public double Width => Right - Left;
    public double Height => Bottom - Top;

    public static AreaFrame Whole(double width, double height) => new(0, 0, width, height);

    /// <summary>Starts a new frame at one point and stretches it to another.</summary>
    public static AreaFrame Draw(double fromX, double fromY, double toX, double toY, double? ratio, double width, double height)
    {
        double x = Math.Clamp(fromX, 0, width), y = Math.Clamp(fromY, 0, height);
        AreaEdges edges = (toX < x ? AreaEdges.Left : AreaEdges.Right) | (toY < y ? AreaEdges.Top : AreaEdges.Bottom);
        return new AreaFrame(x, y, x, y).Resize(edges, toX, toY, ratio, width, height);
    }

    public AreaFrame Move(double byX, double byY, double width, double height)
    {
        double x = Math.Clamp(byX, -Left, width - Right);
        double y = Math.Clamp(byY, -Top, height - Bottom);
        return new AreaFrame(Left + x, Top + y, Right + x, Bottom + y);
    }

    /// <summary>
    /// Moves the held edges to a point. With a ratio (width ÷ height) the opposite side stays where it is and the
    /// frame grows as far as the picture allows.
    /// </summary>
    public AreaFrame Resize(AreaEdges edges, double x, double y, double? ratio, double width, double height)
    {
        Side across = Side.Of(edges.HasFlag(AreaEdges.Left), edges.HasFlag(AreaEdges.Right), Left, Right, width);
        Side down = Side.Of(edges.HasFlag(AreaEdges.Top), edges.HasFlag(AreaEdges.Bottom), Top, Bottom, height);
        double wide = across.LengthTo(x, Width);
        double high = down.LengthTo(y, Height);
        if (ratio is { } shape)
        {
            double wanted = (across.IsHeld, down.IsHeld) switch
            {
                (true, true) => Math.Max(wide, high * shape),
                (true, false) => wide,
                _ => high * shape,
            };
            double most = Math.Min(across.Room, down.Room * shape);
            double least = Math.Min(most, Math.Max(Smallest, Smallest * shape));
            wide = Math.Clamp(wanted, least, most);
            high = wide / shape;
        }
        (double left, double right) = across.Place(wide);
        (double top, double bottom) = down.Place(high);
        return new AreaFrame(left, top, right, bottom);
    }

    /// <summary>The largest frame of a shape inside this one, around the same center.</summary>
    public AreaFrame Fit(double ratio)
    {
        double wide = Math.Min(Width, Height * ratio);
        double high = wide / ratio;
        double x = (Left + Right - wide) / 2, y = (Top + Bottom - high) / 2;
        return new AreaFrame(x, y, x + wide, y + high);
    }

    /// <summary>Whole pixels, at least one in each direction.</summary>
    public PixelArea ToPixels(int width, int height)
    {
        int left = Math.Clamp((int)Math.Round(Left), 0, width - 1);
        int top = Math.Clamp((int)Math.Round(Top), 0, height - 1);
        int right = Math.Clamp((int)Math.Round(Right), left + 1, width);
        int bottom = Math.Clamp((int)Math.Round(Bottom), top + 1, height);
        return new PixelArea(left, top, right - left, bottom - top);
    }

    /// <summary>One direction of a resize: what stays put, which way the frame grows, and how far it can.</summary>
    private readonly record struct Side(double Anchor, int Direction, double Room)
    {
        public bool IsHeld => Direction != 0;

        public static Side Of(bool holdsStart, bool holdsEnd, double start, double end, double size)
        {
            if (holdsStart) return new Side(end, -1, end);
            if (holdsEnd) return new Side(start, 1, size - start);
            double center = (start + end) / 2;
            return new Side(center, 0, 2 * Math.Min(center, size - center));
        }

        public double LengthTo(double point, double current) =>
            IsHeld ? Math.Clamp((point - Anchor) * Direction, Math.Min(Smallest, Room), Room) : current;

        public (double Start, double End) Place(double length) => Direction switch
        {
            < 0 => (Anchor - length, Anchor),
            > 0 => (Anchor, Anchor + length),
            _ => (Anchor - length / 2, Anchor + length / 2),
        };
    }
}
