using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>
/// A traced outline on its way to clean lines and curves. Either <see cref="Simple"/> or <see cref="Finished"/> is set
/// at once, or <see cref="Primitives"/> still have to be aligned with the other outlines and joined.
/// </summary>
internal sealed class TracedOutline(PointD[] raw)
{
    /// <summary>The outline as walked along the pixels.</summary>
    public PointD[] Raw { get; } = raw; // skipcq: CS-W1096 — shared on purpose; an outline has thousands of points.

    /// <summary>The outline is a rectangle, ellipse or rounded rectangle.</summary>
    public BasicShape? Simple { get; init; }

    public OutlinePath? Finished { get; init; }

    public List<OutlinePrimitive> Primitives { get; init; } = [];

    /// <summary>The points the primitives refer to, about one per pixel.</summary>
    public PointD[] Samples { get; init; } = []; // skipcq: CS-W1096 — shared on purpose; an outline has thousands of points.
}

/// <summary>Splits a traced outline into straight lines and parts of circles.</summary>
internal static class OutlineTracer
{
    public const double Tolerance = 1.5;

    private const double SnapDegrees = 2;
    private const int ShortestOutline = 20;
    private const int Step = 4;

    public static TracedOutline Trace(PointD[] raw)
    {
        PolygonRegion region = PolygonRegion.FromSimpleRing(raw);
        if (ShapeRecognizer.Recognize(region, ShapeTolerance.Traced) is { } simple)
            return new TracedOutline(raw) { Simple = simple };

        PointD[] samples = StartAtSharpestCorner(Resample(raw));
        if (samples.Length < ShortestOutline)
            return AsPolygon(raw);
        if (OutlinePrimitive.FitCircle(samples, 0, samples.Length) is { } circle && Fits(circle, samples))
        {
            double r = circle.Radius;
            return new TracedOutline(raw)
            {
                Simple = new BasicShape(BasicShapeKind.Ellipse, new RectD(
                    circle.Anchor.X - r, circle.Anchor.Y - r, circle.Anchor.X + r, circle.Anchor.Y + r)),
            };
        }

        List<OutlinePrimitive> primitives = Merge(Split(samples), samples);
        double size = Math.Max(region.Bounds.Width, region.Bounds.Height);
        // A tiny arc between two stretches is a corner that the pixels rounded off.
        primitives.RemoveAll(primitive =>
            primitive.Kind == PrimitiveKind.Arc && primitive.Radius < Math.Max(10, 0.03 * size) && primitive.End - primitive.Start < 40);
        if (primitives.Count < 2)
            return AsPolygon(raw);
        foreach (OutlinePrimitive line in primitives.Where(primitive => primitive.Kind == PrimitiveKind.Line))
            Straighten(line, Points(samples, line.Start, line.End));
        return new TracedOutline(raw) { Primitives = primitives, Samples = samples };
    }

    /// <summary>The points from start to end; the outline is closed, so a negative start wraps around.</summary>
    public static PointD[] Points(PointD[] samples, int start, int end) =>
        start >= 0 ? samples[start..end] : [.. samples[^-start..], .. samples[..end]];

    public static OutlinePath Polygon(PointD[] raw) => OutlinePath.FromRing(PolygonSimplifier.Simplify(raw, 0.8));

    private static TracedOutline AsPolygon(PointD[] raw) => new(raw) { Finished = Polygon(raw) };

    private static PointD[] Resample(PointD[] ring)
    {
        double total = ring.Select((point, i) => point.DistanceTo(ring[(i + 1) % ring.Length])).Sum();
        int count = (int)total;
        var samples = new PointD[count];
        int edge = 0;
        double passed = 0;
        for (int i = 0; i < count; i++)
        {
            double at = total * i / count;
            double length = ring[edge].DistanceTo(ring[(edge + 1) % ring.Length]);
            while (edge < ring.Length - 1 && passed + length < at)
            {
                passed += length;
                edge++;
                length = ring[edge].DistanceTo(ring[(edge + 1) % ring.Length]);
            }
            PointD from = ring[edge], to = ring[(edge + 1) % ring.Length];
            samples[i] = from + (to - from) * Math.Clamp((at - passed) / Math.Max(length, 1e-9), 0, 1);
        }
        return samples;
    }

    /// <summary>Starting at a corner keeps the first stretch from running across it.</summary>
    private static PointD[] StartAtSharpestCorner(PointD[] samples)
    {
        if (samples.Length == 0)
            return samples;
        int count = samples.Length, reach = Math.Max(3, count / 100), sharpest = 0;
        double most = -1;
        for (int i = 0; i < count; i++)
        {
            PointD before = samples[i] - samples[(i - reach + count) % count], after = samples[(i + reach) % count] - samples[i];
            double turn = Math.Abs(Math.Atan2(before.Cross(after), before.Dot(after)));
            if (turn > most)
                (most, sharpest) = (turn, i);
        }
        return [.. samples[sharpest..], .. samples[..sharpest]];
    }

    /// <summary>Goes along the outline and makes every stretch as long as one line or circle still fits it.</summary>
    private static List<OutlinePrimitive> Split(PointD[] samples)
    {
        var primitives = new List<OutlinePrimitive>();
        int start = 0, count = samples.Length;
        while (start < count - 1)
        {
            OutlinePrimitive best = OutlinePrimitive.FitLine(samples.AsSpan(start, Math.Min(Step, count - start)), start, Math.Min(start + Step, count));
            int end = Math.Min(start + Step, count);
            bool canGrow = true;
            while (canGrow && FitEither(samples, start, end) is { } longer)
            {
                best = longer;
                canGrow = end < count;
                end = Math.Min(end + Step, count);
            }
            best = CutOverrun(best, samples);
            primitives.Add(best);
            start = best.End - 1 > start ? best.End - 1 : best.End;
        }
        return primitives;
    }

    private static OutlinePrimitive? FitEither(PointD[] samples, int start, int end)
    {
        ReadOnlySpan<PointD> points = samples.AsSpan(start, end - start);
        OutlinePrimitive line = OutlinePrimitive.FitLine(points, start, end);
        if (Fits(line, points))
            return line;
        return OutlinePrimitive.FitCircle(points, start, end) is { } arc && arc.Radius < 20.0 * samples.Length && Fits(arc, points)
            ? arc
            : null;
    }

    /// <summary>The last points may already lie behind the corner.</summary>
    private static OutlinePrimitive CutOverrun(OutlinePrimitive primitive, PointD[] samples)
    {
        int end = primitive.End;
        while (end > primitive.Start + 3 && primitive.DistanceTo(samples[end - 1]) > Tolerance)
            end--;
        return new OutlinePrimitive(primitive.Kind, primitive.Start, end)
        {
            Anchor = primitive.Anchor,
            Direction = primitive.Direction,
            Radius = primitive.Radius,
        };
    }

    /// <summary>Nine of ten points must lie close, which leaves room for small dents in the traced outline.</summary>
    private static bool Fits(OutlinePrimitive primitive, ReadOnlySpan<PointD> points)
    {
        int near = 0;
        foreach (PointD point in points)
        {
            double distance = primitive.DistanceTo(point);
            if (distance > 4 * Tolerance)
                return false;
            if (distance <= Tolerance)
                near++;
        }
        return near >= 0.9 * points.Length;
    }

    private static List<OutlinePrimitive> Merge(List<OutlinePrimitive> primitives, PointD[] samples)
    {
        var merged = new List<OutlinePrimitive>();
        foreach (OutlinePrimitive primitive in primitives)
        {
            if (merged.Count > 0 && Join(merged[^1].Kind, primitive.Kind, merged[^1].Start, primitive.End, samples) is { } joined)
                merged[^1] = joined;
            else
                merged.Add(primitive);
        }
        // The outline is closed: its end can continue in its beginning.
        if (merged.Count > 2 &&
            Join(merged[^1].Kind, merged[0].Kind, merged[^1].Start - samples.Length, merged[0].End, samples) is { } closing)
        {
            merged[0] = closing;
            merged.RemoveAt(merged.Count - 1);
        }
        return merged;
    }

    private static OutlinePrimitive? Join(PrimitiveKind first, PrimitiveKind second, int start, int end, PointD[] samples)
    {
        if (first != second)
            return null;
        PointD[] points = Points(samples, start, end);
        OutlinePrimitive? joined = first == PrimitiveKind.Line
            ? OutlinePrimitive.FitLine(points, start, end)
            : OutlinePrimitive.FitCircle(points, start, end);
        return joined is not null && Fits(joined, points) ? joined : null;
    }

    /// <summary>Lines that are almost level or upright become exactly so.</summary>
    private static void Straighten(OutlinePrimitive line, PointD[] points)
    {
        double angle = Math.Atan2(Math.Abs(line.Direction.Y), Math.Abs(line.Direction.X)) * 180 / Math.PI;
        if (angle < SnapDegrees)
        {
            line.Direction = new PointD(1, 0);
            line.Anchor = line.Anchor with { Y = points.Average(point => point.Y) };
        }
        else if (angle > 90 - SnapDegrees)
        {
            line.Direction = new PointD(0, 1);
            line.Anchor = line.Anchor with { X = points.Average(point => point.X) };
        }
    }
}

/// <summary>Leaves out points that hardly change an outline (Douglas and Peucker).</summary>
internal static class PolygonSimplifier
{
    public static PointD[] Simplify(PointD[] ring, double tolerance)
    {
        if (ring.Length < 4)
            return ring;
        int far = Enumerable.Range(0, ring.Length).MaxBy(i => ring[i].DistanceTo(ring[0]));
        var keep = new bool[ring.Length + 1];
        keep[0] = keep[far] = true;
        PointD[] closed = [.. ring, ring[0]];
        var pending = new Stack<(int From, int To)>([(0, far), (far, ring.Length)]);
        while (pending.TryPop(out (int From, int To) part))
        {
            int furthest = -1;
            double most = tolerance;
            for (int i = part.From + 1; i < part.To; i++)
            {
                double distance = PolygonRegion.DistanceToSegment(closed[i], closed[part.From], closed[part.To]);
                if (distance > most)
                    (most, furthest) = (distance, i);
            }
            if (furthest < 0)
                continue;
            keep[furthest] = true;
            pending.Push((part.From, furthest));
            pending.Push((furthest, part.To));
        }
        return ring.Where((_, i) => keep[i]).ToArray();
    }
}
