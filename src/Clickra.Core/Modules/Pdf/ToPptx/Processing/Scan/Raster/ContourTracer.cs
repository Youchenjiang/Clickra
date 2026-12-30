using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>An outline around set pixels, or around a hole in them.</summary>
internal sealed record Contour(PointD[] Points, bool IsHole)
{
    public double Area => Math.Abs(PolygonRegion.SignedArea(Points));

    public double Length => Points.Select((point, i) => point.DistanceTo(Points[(i + 1) % Points.Length])).Sum();
}

/// <summary>
/// Walks along the edges between set and unset pixels. The points are the middles of those edges, which already
/// takes the sharpest steps out of slanted outlines.
/// </summary>
internal static class ContourTracer
{
    // Directions: 0 right, 1 down, 2 left, 3 up. Set pixels lie to the right of the walking direction.
    private static readonly int[] StepX = [1, 0, -1, 0];
    private static readonly int[] StepY = [0, 1, 0, -1];

    public static List<Contour> Trace(Mask mask)
    {
        var contours = new List<Contour>();
        var done = new Mask(mask.Width + 1, mask.Height + 1);
        for (int y = 0; y < mask.Height; y++)
        {
            for (int x = 0; x < mask.Width; x++)
            {
                // Every outline has an edge that is walked to the right, above a set pixel.
                if (mask[x, y] && !IsSet(mask, x, y - 1) && !done[x, y])
                    contours.Add(Follow(mask, done, x, y));
            }
        }
        return contours;
    }

    private static Contour Follow(Mask mask, Mask done, int startX, int startY)
    {
        var points = new List<PointD>();
        int x = startX, y = startY, direction = 0;
        do
        {
            if (direction == 0)
                done[x, y] = true;
            points.Add(new PointD(x + StepX[direction] * 0.5, y + StepY[direction] * 0.5));
            x += StepX[direction];
            y += StepY[direction];
            direction = Turn(mask, x, y, direction);
        }
        while (x != startX || y != startY || direction != 0);
        PointD[] ring = [.. points];
        return new Contour(ring, PolygonRegion.SignedArea(ring) * OuterSign < 0);
    }

    /// <summary>The sign of the area of an outline walked with the set pixels to the right.</summary>
    private static readonly double OuterSign =
        Math.Sign(PolygonRegion.SignedArea([new PointD(0, 0), new PointD(1, 0), new PointD(1, 1), new PointD(0, 1)]));

    /// <summary>Chooses the next edge at a corner; pixels that only touch at the corner stay together.</summary>
    private static int Turn(Mask mask, int x, int y, int direction)
    {
        bool left = IsAround(mask, x, y, direction), right = IsAround(mask, x, y, (direction + 1) % 4);
        if (left)
            return (direction + 3) % 4;
        return right ? direction : (direction + 1) % 4;
    }

    /// <summary>One of the four pixels at a corner, clockwise from the top right.</summary>
    private static bool IsAround(Mask mask, int x, int y, int quarter) =>
        IsSet(mask, x - (quarter >= 2 ? 1 : 0), y - (quarter is 0 or 3 ? 1 : 0));

    private static bool IsSet(Mask mask, int x, int y) =>
        x >= 0 && y >= 0 && x < mask.Width && y < mask.Height && mask[x, y];
}
