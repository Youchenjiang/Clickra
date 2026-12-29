namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

internal enum BasicShapeKind
{
    Rectangle,
    Ellipse,
    RoundedRectangle
}

/// <summary>A PowerPoint built-in shape that fits an outline; <paramref name="Radius"/> is its corner radius.</summary>
internal readonly record struct BasicShape(BasicShapeKind Kind, RectD Bounds, double Radius = 0);

/// <summary>How closely an outline has to follow a built-in shape.</summary>
internal readonly record struct ShapeTolerance(
    double Relative, double Absolute, double RectangleFill, double EllipseFill, double RadiusSlack)
{
    /// <summary>Outlines drawn in the PDF.</summary>
    public static ShapeTolerance Drawn { get; } = new(0.006, 0.3, 0.995, 0.012, 1.0);

    /// <summary>Outlines traced from a picture, which follow the pixels.</summary>
    public static ShapeTolerance Traced { get; } = new(0.012, 1.0, 0.985, 0.025, 1.1);
}

/// <summary>Finds the rectangle, ellipse or rounded rectangle behind an outline.</summary>
internal static class ShapeRecognizer
{
    private const int EllipsePoints = 256;
    private const int CornerPoints = 32;
    private const double PageEdgeSlack = 1.0;

    public static BasicShape? Recognize(PolygonRegion region, ShapeTolerance tolerance)
    {
        RectD box = region.Bounds;
        if (!region.IsSimple || box.Width < 0.5 || box.Height < 0.5)
            return null;

        double fill = region.Area / box.Area, side = Math.Max(box.Width, box.Height);
        double allowed = tolerance.Relative * side + tolerance.Absolute;
        // Small round corners take away hardly any area, so the corners themselves are checked too.
        if (fill > tolerance.RectangleFill && region.OutlineDistance(PolygonRegion.FromRect(box)) < SharpCorner(tolerance, side))
            return new BasicShape(BasicShapeKind.Rectangle, box);
        if (Math.Abs(fill - Math.PI / 4) < tolerance.EllipseFill && region.OutlineDistance(Ellipse(box)) < allowed)
            return new BasicShape(BasicShapeKind.Ellipse, box);
        if (fill <= Math.PI / 4)
            return null;

        double half = Math.Min(box.Width, box.Height) / 2;
        double radius = Math.Sqrt(Math.Max(box.Area - region.Area, 0) / (4 - Math.PI));
        if (radius <= 0 || radius > half * tolerance.RadiusSlack + 0.5)
            return null;
        radius = Math.Min(radius, half);
        return region.OutlineDistance(RoundedRectangle(box, radius)) < allowed
            ? new BasicShape(BasicShapeKind.RoundedRectangle, box, radius)
            : null;
    }

    /// <summary>
    /// For a shape cut off by the page edge, such as a label running off the page: finds the whole shape whose
    /// visible part matches. <paramref name="extended"/> is the outline before the page cut it.
    /// </summary>
    public static BasicShape? RecognizeCutByPage(PolygonRegion region, PolygonRegion extended, RectD page)
    {
        PolygonRegion pageArea = PolygonRegion.FromRect(page);
        PolygonRegion visible = region.Intersect(pageArea);
        if (!visible.IsSimple || !TouchesEdge(visible.Bounds, page))
            return null;

        RectD box = extended.Bounds;
        double allowed = ShapeTolerance.Drawn.Relative * Math.Max(visible.Bounds.Width, visible.Bounds.Height) +
                         ShapeTolerance.Drawn.Absolute;
        double Distance(PolygonRegion candidate) => candidate.Intersect(pageArea).OutlineDistance(visible);

        if (Distance(PolygonRegion.FromRect(box)) < allowed)
            return new BasicShape(BasicShapeKind.Rectangle, box);
        if (Distance(Ellipse(box)) < allowed)
            return new BasicShape(BasicShapeKind.Ellipse, box);

        double low = 0, high = Math.Min(box.Width, box.Height) / 2;
        for (int i = 0; i < 30; i++)
        {
            double a = low + (high - low) / 3, b = high - (high - low) / 3;
            if (Distance(RoundedRectangle(box, a)) < Distance(RoundedRectangle(box, b)))
                high = b;
            else
                low = a;
        }
        double radius = (low + high) / 2;
        return radius > 0.5 && Distance(RoundedRectangle(box, radius)) < allowed
            ? new BasicShape(BasicShapeKind.RoundedRectangle, box, radius)
            : null;
    }

    private static double SharpCorner(ShapeTolerance tolerance, double side) =>
        tolerance.Absolute + Math.Min(tolerance.Relative * side, tolerance.Absolute);

    private static bool TouchesEdge(RectD visible, RectD page) =>
        Math.Min(
            Math.Min(Math.Abs(visible.X0 - page.X0), Math.Abs(visible.Y0 - page.Y0)),
            Math.Min(Math.Abs(visible.X1 - page.X1), Math.Abs(visible.Y1 - page.Y1))) <= PageEdgeSlack;

    private static PolygonRegion Ellipse(RectD box)
    {
        PointD center = box.Center;
        var ring = new PointD[EllipsePoints];
        for (int i = 0; i < EllipsePoints; i++)
        {
            double angle = 2 * Math.PI * i / EllipsePoints;
            ring[i] = new PointD(center.X + box.Width / 2 * Math.Cos(angle), center.Y + box.Height / 2 * Math.Sin(angle));
        }
        return PolygonRegion.FromSimpleRing(ring);
    }

    private static PolygonRegion RoundedRectangle(RectD box, double radius)
    {
        double r = Math.Clamp(radius, 0, Math.Min(box.Width, box.Height) / 2);
        if (r < 1e-3)
            return PolygonRegion.FromRect(box);
        PointD[] centers = [new(box.X1 - r, box.Y1 - r), new(box.X0 + r, box.Y1 - r), new(box.X0 + r, box.Y0 + r), new(box.X1 - r, box.Y0 + r)];
        var ring = new List<PointD>(4 * (CornerPoints + 1));
        for (int corner = 0; corner < 4; corner++)
        {
            for (int i = 0; i <= CornerPoints; i++)
            {
                double angle = Math.PI / 2 * (corner + (double)i / CornerPoints);
                ring.Add(new PointD(centers[corner].X + r * Math.Cos(angle), centers[corner].Y + r * Math.Sin(angle)));
            }
        }
        return PolygonRegion.FromSimpleRing(ring.ToArray());
    }
}
