using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>Joins the lines and circle parts of a traced outline where they meet.</summary>
internal static class OutlineBuilder
{
    private const double Tolerance = OutlineTracer.Tolerance;

    /// <summary>The finished outline; when joining goes wrong, the outline stays a polygon.</summary>
    public static OutlinePath Build(TracedOutline outline)
    {
        if (outline.Finished is not null)
            return outline.Finished;
        OutlinePath? built = Join(outline.Primitives, outline.Samples);
        RectD bounds = RectD.Around(outline.Raw);
        double allowed = Math.Max(3, 0.01 * Math.Max(bounds.Width, bounds.Height));
        return built is not null && StaysClose(built, outline.Raw, allowed) ? built : OutlineTracer.Polygon(outline.Raw);
    }

    private static bool StaysClose(OutlinePath built, PointD[] raw, double allowed)
    {
        PointD[] points = [.. built.Flatten((_, _) => 8)];
        PolygonRegion clean = PolygonRegion.FromContours([points], false), traced = PolygonRegion.FromSimpleRing(raw);
        return clean.IsSimple && Math.Abs(clean.Area - Math.Abs(PolygonRegion.SignedArea(points))) < 1 &&
               clean.OutlineDistance(traced) <= allowed;
    }

    private static OutlinePath? Join(List<OutlinePrimitive> primitives, PointD[] samples)
    {
        List<OutlinePrimitive> parts = CombineArcs(primitives, samples.Length);
        int count = parts.Count;
        if (count < 2)
            return null;
        PointD[] joints = Enumerable.Range(0, count)
            .Select(i => Meet(parts[i], parts[(i + 1) % count], samples[(parts[i].End % samples.Length + samples.Length) % samples.Length]))
            .ToArray();

        var path = new OutlinePath(joints[^1]) { IsClosed = true };
        for (int i = 0; i < count; i++)
        {
            PointD start = joints[(i + count - 1) % count], end = joints[i];
            switch (parts[i].Kind)
            {
                case PrimitiveKind.Line:
                    path.Steps.Add(new OutlineStep(end));
                    break;
                case PrimitiveKind.Arc:
                    PointD middle = samples[((parts[i].Start + parts[i].End) / 2 + samples.Length) % samples.Length];
                    path.Steps.AddRange(ArcSteps(parts[i], start, middle, end));
                    break;
                default:
                    PointD[] points = [start, .. OutlineTracer.Points(samples, parts[i].Start, parts[i].End), end];
                    PointD? before = parts[(i + count - 1) % count].Kind == PrimitiveKind.Line
                        ? start - joints[(i + count - 2) % count]
                        : null;
                    PointD? after = parts[(i + 1) % count].Kind == PrimitiveKind.Line ? end - joints[(i + 1) % count] : null;
                    path.Steps.AddRange(CurveFitter.Fit(points, before, after, Tolerance));
                    break;
            }
        }
        return path;
    }

    /// <summary>Several arcs in a row are a curve that is no circle, such as an S-shaped edge.</summary>
    private static List<OutlinePrimitive> CombineArcs(List<OutlinePrimitive> primitives, int sampleCount)
    {
        var parts = new List<OutlinePrimitive>();
        foreach (OutlinePrimitive primitive in primitives)
        {
            bool continues = primitive.Kind == PrimitiveKind.Arc && parts.Count > 0 && parts[^1].Kind != PrimitiveKind.Line;
            bool sameCircle = continues && parts[^1].Kind == PrimitiveKind.Arc && parts[^1].Anchor == primitive.Anchor &&
                              Math.Abs(parts[^1].Radius - primitive.Radius) < 1e-9;
            if (continues && !sameCircle)
                parts[^1] = new OutlinePrimitive(PrimitiveKind.Curve, parts[^1].Start, primitive.End);
            else
                parts.Add(primitive);
        }
        if (parts.Count > 2 && parts[0].Kind != PrimitiveKind.Line && parts[^1].Kind == PrimitiveKind.Curve)
        {
            parts[0] = new OutlinePrimitive(PrimitiveKind.Curve, parts[^1].Start - sampleCount, parts[0].End);
            parts.RemoveAt(parts.Count - 1);
        }
        return parts;
    }

    /// <summary>The point where two neighbours meet, close to where the traced outline changes from one to the other.</summary>
    private static PointD Meet(OutlinePrimitive first, OutlinePrimitive second, PointD near)
    {
        PointD? meeting = (first.Kind, second.Kind) switch
        {
            (PrimitiveKind.Line, PrimitiveKind.Line) => CrossLines(first, second),
            (PrimitiveKind.Line, PrimitiveKind.Curve) => Foot(first, near),
            (PrimitiveKind.Curve, PrimitiveKind.Line) => Foot(second, near),
            (PrimitiveKind.Line, PrimitiveKind.Arc) => CrossLineAndCircle(first, second, near),
            (PrimitiveKind.Arc, PrimitiveKind.Line) => CrossLineAndCircle(second, first, near),
            (PrimitiveKind.Arc, PrimitiveKind.Arc) => CrossCircles(first, second, near),
            _ => near,
        };
        // A line runs into a circle part so gently that the traced change can lie well behind the real one.
        double radius = Math.Max(first.Radius, second.Radius);
        double allowed = Math.Max(8 * Tolerance, 2 * Math.Sqrt(2 * radius * Tolerance));
        return meeting is { } point && point.DistanceTo(near) <= allowed ? point : near;
    }

    private static PointD Foot(OutlinePrimitive line, PointD point) =>
        line.Anchor + line.Direction * (point - line.Anchor).Dot(line.Direction);

    private static PointD? CrossLines(OutlinePrimitive first, OutlinePrimitive second)
    {
        double cross = first.Direction.Cross(second.Direction);
        return Math.Abs(cross) < 1e-9
            ? null
            : first.Anchor + first.Direction * ((second.Anchor - first.Anchor).Cross(second.Direction) / cross);
    }

    private static PointD CrossLineAndCircle(OutlinePrimitive line, OutlinePrimitive circle, PointD near)
    {
        PointD foot = Foot(line, circle.Anchor);
        double away = foot.DistanceTo(circle.Anchor);
        // Where the line only touches the circle, as in rounded ends, the crossing points would be far off.
        if (Math.Abs(away - circle.Radius) <= Tolerance)
            return foot;
        double half = Math.Sqrt(Math.Max(circle.Radius * circle.Radius - away * away, 0));
        return Nearer(foot + line.Direction * half, foot - line.Direction * half, near);
    }

    private static PointD? CrossCircles(OutlinePrimitive first, OutlinePrimitive second, PointD near)
    {
        PointD between = second.Anchor - first.Anchor;
        double distance = between.Length;
        if (distance < 1e-9 || distance > first.Radius + second.Radius || distance < Math.Abs(first.Radius - second.Radius))
            return null;
        double along = (first.Radius * first.Radius - second.Radius * second.Radius + distance * distance) / (2 * distance);
        double half = Math.Sqrt(Math.Max(first.Radius * first.Radius - along * along, 0));
        PointD unit = between.Unit(), middle = first.Anchor + unit * along, aside = unit.QuarterTurn() * half;
        return Nearer(middle + aside, middle - aside, near);
    }

    private static PointD Nearer(PointD a, PointD b, PointD near) => a.DistanceTo(near) <= b.DistanceTo(near) ? a : b;

    /// <summary>A circle part as curves of at most a quarter turn. The ends are exact, so nothing gapes.</summary>
    private static IEnumerable<OutlineStep> ArcSteps(OutlinePrimitive arc, PointD start, PointD middle, PointD end)
    {
        double Angle(PointD point) => Math.Atan2(point.Y - arc.Anchor.Y, point.X - arc.Anchor.X);
        static double Positive(double angle) => (angle % (2 * Math.PI) + 2 * Math.PI) % (2 * Math.PI);
        double from = Angle(start), forward = Positive(Angle(end) - from);
        // The traced middle tells which way round the arc goes.
        double sweep = Positive(Angle(middle) - from) <= forward ? forward : forward - 2 * Math.PI;
        int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-6));
        double part = sweep / count, reach = 4.0 / 3 * Math.Tan(part / 4) * arc.Radius;
        PointD current = start;
        for (int i = 1; i <= count; i++)
        {
            double a = from + part * (i - 1), b = from + part * i;
            PointD target = i == count ? end : arc.Anchor + new PointD(Math.Cos(b), Math.Sin(b)) * arc.Radius;
            yield return new OutlineStep(
                target,
                current + new PointD(-Math.Sin(a), Math.Cos(a)) * reach,
                target - new PointD(-Math.Sin(b), Math.Cos(b)) * reach);
            current = target;
        }
    }
}
