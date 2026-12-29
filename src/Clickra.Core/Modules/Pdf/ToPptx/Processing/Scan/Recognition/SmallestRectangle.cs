using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;

/// <summary>Finds the smallest slanted rectangle around points.</summary>
internal static class SmallestRectangle
{
    /// <summary>The corners of the rectangle, widened by <paramref name="margin"/> on every side.</summary>
    public static PointD[] Around(IEnumerable<PointD> points, Func<double, double, double> margin)
    {
        List<PointD> hull = Hull(points);
        double smallest = double.MaxValue;
        PointD[] best = [];
        for (int i = 0; i < hull.Count; i++)
        {
            PointD along = (hull[(i + 1) % hull.Count] - hull[i]).Unit();
            if (along.Length < 0.5)
                along = new PointD(1, 0);
            PointD across = new(-along.Y, along.X);
            double a0 = hull.Min(point => point.Dot(along)), a1 = hull.Max(point => point.Dot(along));
            double b0 = hull.Min(point => point.Dot(across)), b1 = hull.Max(point => point.Dot(across));
            double area = (a1 - a0) * (b1 - b0);
            if (area >= smallest)
                continue;
            smallest = area;
            double by = margin(a1 - a0, b1 - b0);
            best =
            [
                along * (a0 - by) + across * (b0 - by),
                along * (a1 + by) + across * (b0 - by),
                along * (a1 + by) + across * (b1 + by),
                along * (a0 - by) + across * (b1 + by),
            ];
        }
        return best;
    }

    private static List<PointD> Hull(IEnumerable<PointD> points)
    {
        PointD[] sorted = points.Distinct().OrderBy(point => point.X).ThenBy(point => point.Y).ToArray();
        if (sorted.Length < 3)
            return [.. sorted];
        List<PointD> lower = HalfHull(sorted), upper = HalfHull(sorted.Reverse());
        lower.RemoveAt(lower.Count - 1);
        upper.RemoveAt(upper.Count - 1);
        return [.. lower, .. upper];
    }

    private static List<PointD> HalfHull(IEnumerable<PointD> points)
    {
        var hull = new List<PointD>();
        foreach (PointD point in points)
        {
            while (hull.Count >= 2 && (hull[^1] - hull[^2]).Cross(point - hull[^2]) <= 0)
                hull.RemoveAt(hull.Count - 1);
            hull.Add(point);
        }
        return hull;
    }
}
