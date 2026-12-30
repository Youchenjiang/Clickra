using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

internal enum PrimitiveKind
{
    Line,
    Arc,
    Curve,
}

/// <summary>
/// A stretch of a traced outline that is a line (<see cref="Anchor"/> and <see cref="Direction"/>) or part of a circle
/// (<see cref="Anchor"/> and <see cref="Radius"/>). It runs over the traced points from <see cref="Start"/> up to
/// <see cref="End"/>; a negative start lies before the first point, on the other side of the closed outline.
/// </summary>
internal sealed class OutlinePrimitive(PrimitiveKind kind, int start, int end)
{
    public PrimitiveKind Kind { get; } = kind;
    public PointD Anchor { get; set; }
    public PointD Direction { get; set; }
    public double Radius { get; set; }
    public int Start { get; } = start;
    public int End { get; } = end;

    public bool IsHorizontal => Kind == PrimitiveKind.Line && Direction.Y == 0;
    public bool IsVertical => Kind == PrimitiveKind.Line && Direction.X == 0;

    public double DistanceTo(PointD point) => Kind == PrimitiveKind.Line
        ? Math.Abs((point - Anchor).Cross(Direction))
        : Math.Abs(point.DistanceTo(Anchor) - Radius);

    /// <summary>The line that runs closest to the points.</summary>
    public static OutlinePrimitive FitLine(ReadOnlySpan<PointD> points, int start, int end)
    {
        PointD middle = default;
        foreach (PointD point in points)
            middle += point;
        middle *= 1.0 / points.Length;
        double xx = 0, xy = 0, yy = 0;
        foreach (PointD point in points)
        {
            PointD offset = point - middle;
            xx += offset.X * offset.X;
            xy += offset.X * offset.Y;
            yy += offset.Y * offset.Y;
        }
        double angle = Math.Atan2(2 * xy, xx - yy) / 2;
        return new OutlinePrimitive(PrimitiveKind.Line, start, end)
        {
            Anchor = middle,
            Direction = new PointD(Math.Cos(angle), Math.Sin(angle)),
        };
    }

    /// <summary>The circle that runs closest to the points; null when they do not bend.</summary>
    public static OutlinePrimitive? FitCircle(ReadOnlySpan<PointD> points, int start, int end)
    {
        PointD middle = default;
        foreach (PointD point in points)
            middle += point;
        middle *= 1.0 / points.Length;
        double uu = 0, uv = 0, vv = 0, uz = 0, vz = 0;
        foreach (PointD point in points)
        {
            PointD o = point - middle;
            double z = o.X * o.X + o.Y * o.Y;
            uu += o.X * o.X;
            uv += o.X * o.Y;
            vv += o.Y * o.Y;
            uz += o.X * z;
            vz += o.Y * z;
        }
        double determinant = 2 * (uu * vv - uv * uv);
        if (Math.Abs(determinant) < 1e-9)
            return null;
        var center = new PointD((uz * vv - vz * uv) / determinant, (vz * uu - uz * uv) / determinant);
        double radius = Math.Sqrt(center.Dot(center) + (uu + vv) / points.Length);
        return new OutlinePrimitive(PrimitiveKind.Arc, start, end) { Anchor = middle + center, Radius = radius };
    }
}
