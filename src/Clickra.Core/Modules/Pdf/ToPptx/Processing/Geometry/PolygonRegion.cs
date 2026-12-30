namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

/// <summary>An area of the page made of rings that do not cross: outlines, and holes inside them.</summary>
internal sealed class PolygonRegion
{
    private const double MinRingArea = 1e-6;

    /// <summary>How far outside the page a shape may reach when only the page edge cuts it off.</summary>
    private const double OutsideReach = 20000;

    private readonly Lazy<double> _area;

    private PolygonRegion(IReadOnlyList<PointD[]> rings)
    {
        Rings = rings;
        Bounds = RectD.Around(rings.SelectMany(ring => ring));
        _area = new Lazy<double>(() => Math.Abs(Rings.Sum(SignedArea)));
    }

    public static PolygonRegion Empty { get; } = new([]);

    public IReadOnlyList<PointD[]> Rings { get; }
    public RectD Bounds { get; }
    public double Area => _area.Value;
    public bool IsEmpty => Rings.Count == 0;

    /// <summary>True for one outline without holes.</summary>
    public bool IsSimple => Rings.Count == 1;

    public bool IsRectangle => IsSimple && Bounds.Area > 0 && Area / Bounds.Area > 0.999;

    public static PolygonRegion FromRect(RectD rect) =>
        rect.Area > 0 ? new PolygonRegion([rect.ToRing()]) : Empty;

    /// <summary>A ring that is known not to cross itself.</summary>
    public static PolygonRegion FromSimpleRing(PointD[] ring) =>
        ring.Length >= 3 ? new PolygonRegion([ring]) : Empty;

    public static PolygonRegion FromContours(IReadOnlyList<IReadOnlyList<PointD>> contours, bool evenOdd) =>
        Combine(new PlanarOverlay.Operand(contours, evenOdd), new PlanarOverlay.Operand([], true), OverlayOperation.Union)
        ?? new PolygonRegion(contours.Where(ring => ring.Count >= 3).Select(ring => ring.ToArray()).ToArray());

    public PolygonRegion Intersect(PolygonRegion other)
    {
        if (IsEmpty || other.IsEmpty || !Bounds.Overlaps(other.Bounds))
            return Empty;
        if (other.IsRectangle && other.Bounds.Contains(Bounds))
            return this;
        if (IsRectangle && Bounds.Contains(other.Bounds))
            return other;
        return Combine(other, OverlayOperation.Intersection);
    }

    public PolygonRegion Union(PolygonRegion other)
    {
        if (IsEmpty)
            return other;
        return other.IsEmpty ? this : Combine(other, OverlayOperation.Union);
    }

    public PolygonRegion Subtract(PolygonRegion other) =>
        IsEmpty || other.IsEmpty || !Bounds.Overlaps(other.Bounds) ? this : Combine(other, OverlayOperation.Difference);

    /// <summary>
    /// The clip area without its effect at the page edges, so that shapes may still reach past the slide.
    /// </summary>
    public PolygonRegion OpenAtPageEdges(RectD page)
    {
        var everything = new RectD(
            page.X0 - OutsideReach, page.Y0 - OutsideReach, page.X1 + OutsideReach, page.Y1 + OutsideReach);
        return Union(FromRect(everything).Subtract(FromRect(page)));
    }

    public bool Contains(PointD point)
    {
        bool inside = false;
        foreach (PointD[] ring in Rings)
            inside ^= RingContains(ring, point);
        return inside;
    }

    /// <summary>The largest distance from a corner of either outline to the other outline.</summary>
    public double OutlineDistance(PolygonRegion other)
    {
        if (IsEmpty || other.IsEmpty)
            return double.MaxValue;
        return Math.Max(FarthestCorner(other), other.FarthestCorner(this));
    }

    private double FarthestCorner(PolygonRegion other)
    {
        double farthest = 0;
        foreach (PointD point in Rings.SelectMany(ring => ring))
            farthest = Math.Max(farthest, other.DistanceToOutline(point));
        return farthest;
    }

    private double DistanceToOutline(PointD point)
    {
        double nearest = double.MaxValue;
        foreach (PointD[] ring in Rings)
        {
            PointD from = ring[^1];
            foreach (PointD to in ring)
            {
                nearest = Math.Min(nearest, DistanceToSegment(point, from, to));
                from = to;
            }
        }
        return nearest;
    }

    public static double DistanceToSegment(PointD point, PointD from, PointD to)
    {
        PointD along = to - from;
        double squared = along.Dot(along);
        double t = squared < 1e-18 ? 0 : Math.Clamp((point - from).Dot(along) / squared, 0, 1);
        return point.DistanceTo(from + along * t);
    }

    /// <summary>Area of a ring; the sign tells its direction.</summary>
    public static double SignedArea(IReadOnlyList<PointD> ring)
    {
        double sum = 0;
        PointD previous = ring[^1];
        foreach (PointD point in ring)
        {
            sum += previous.Cross(point);
            previous = point;
        }
        return sum / 2;
    }

    private static bool RingContains(PointD[] ring, PointD point)
    {
        bool inside = false;
        PointD previous = ring[^1];
        foreach (PointD current in ring)
        {
            if ((current.Y > point.Y) != (previous.Y > point.Y) &&
                point.X < (previous.X - current.X) * (point.Y - current.Y) / (previous.Y - current.Y) + current.X)
            {
                inside = !inside;
            }
            previous = current;
        }
        return inside;
    }

    private PolygonRegion Combine(PolygonRegion other, OverlayOperation operation) =>
        Combine(new PlanarOverlay.Operand(Rings, true), new PlanarOverlay.Operand(other.Rings, true), operation) ?? this;

    private static PolygonRegion? Combine(
        PlanarOverlay.Operand first, PlanarOverlay.Operand second, OverlayOperation operation)
    {
        if (PlanarOverlay.Combine(first, second, operation) is not { } rings)
            return null;
        PointD[][] visible = rings.Where(ring => ring.Length >= 3 && Math.Abs(SignedArea(ring)) >= MinRingArea).ToArray();
        return visible.Length == 0 ? Empty : new PolygonRegion(visible);
    }
}
