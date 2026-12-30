namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

/// <summary>
/// One step of an outline from the current point to <paramref name="End"/>: a straight line, or a cubic curve
/// when the two control points are set.
/// </summary>
internal readonly record struct OutlineStep(PointD End, PointD? Control1 = null, PointD? Control2 = null)
{
    public bool IsCurve => Control1.HasValue && Control2.HasValue;
}

/// <summary>A single outline made of lines and cubic curves, as drawn in the PDF or fitted to a picture.</summary>
internal sealed class OutlinePath
{
    private const int LinesPerCurve = 12;

    public OutlinePath(PointD start) => Start = start;

    public PointD Start { get; }
    public List<OutlineStep> Steps { get; } = [];
    public bool IsClosed { get; set; }

    public PointD End => Steps.Count == 0 ? Start : Steps[^1].End;

    public static OutlinePath FromRing(IReadOnlyList<PointD> ring)
    {
        var path = new OutlinePath(ring[0]) { IsClosed = true };
        for (int i = 1; i < ring.Count; i++)
            path.Steps.Add(new OutlineStep(ring[i]));
        return path;
    }

    /// <summary>The outline as points; curves become short lines. The start is not repeated at the end.</summary>
    public List<PointD> Flatten(Func<PointD, OutlineStep, int>? linesPerCurve = null)
    {
        var points = new List<PointD> { Start };
        PointD current = Start;
        foreach (OutlineStep step in Steps)
        {
            if (step.IsCurve)
                AddCurve(points, current, step, linesPerCurve?.Invoke(current, step) ?? LinesPerCurve);
            else
                points.Add(step.End);
            current = step.End;
        }
        if (IsClosed && points.Count > 1 && points[^1].DistanceTo(points[0]) < 1e-6)
            points.RemoveAt(points.Count - 1);
        return points;
    }

    private static void AddCurve(List<PointD> points, PointD from, OutlineStep step, int count)
    {
        PointD c1 = step.Control1!.Value, c2 = step.Control2!.Value;
        for (int i = 1; i <= count; i++)
        {
            double t = (double)i / count, u = 1 - t;
            points.Add(from * (u * u * u) + c1 * (3 * u * u * t) + c2 * (3 * u * t * t) + step.End * (t * t * t));
        }
    }
}
