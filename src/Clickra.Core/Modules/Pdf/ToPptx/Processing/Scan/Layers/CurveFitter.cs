using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>Fits smooth cubic curves to traced points (after Schneider, Graphics Gems, 1990).</summary>
internal static class CurveFitter
{
    private const int FewestPoints = 20;
    private const int DeepestSplit = 3;

    /// <summary>
    /// Curves through the first and the last point. <paramref name="startDirection"/> and
    /// <paramref name="endDirection"/> point along the curve at both ends, inwards from the end; without them the
    /// points decide.
    /// </summary>
    public static List<OutlineStep> Fit(PointD[] points, PointD? startDirection, PointD? endDirection, double tolerance)
    {
        int reach = Math.Clamp(points.Length / 20, 2, points.Length - 1);
        PointD start = (startDirection ?? points[reach] - points[0]).Unit();
        PointD end = (endDirection ?? points[^(reach + 1)] - points[^1]).Unit();
        var steps = new List<OutlineStep>();
        Fit(points, start, end, tolerance, 0, steps);
        return steps;
    }

    private static void Fit(ReadOnlySpan<PointD> points, PointD start, PointD end, double tolerance, int depth, List<OutlineStep> steps)
    {
        double[] places = Places(points);
        OutlineStep step = FitOne(points, places, start, end);
        (double error, int worst) = WorstError(points, places, step);
        if (error <= 2 * tolerance || points.Length < FewestPoints || depth >= DeepestSplit)
        {
            steps.Add(step);
            return;
        }
        worst = Math.Clamp(worst, 5, points.Length - 6);
        PointD along = (points[worst + 3] - points[worst - 3]).Unit();
        Fit(points[..(worst + 1)], start, along * -1, tolerance, depth + 1, steps);
        Fit(points[worst..], along, end, tolerance, depth + 1, steps);
    }

    /// <summary>The place of every point along the curve, from 0 to 1, by its distance from the start.</summary>
    private static double[] Places(ReadOnlySpan<PointD> points)
    {
        var places = new double[points.Length];
        for (int i = 1; i < points.Length; i++)
            places[i] = places[i - 1] + points[i].DistanceTo(points[i - 1]);
        double total = Math.Max(places[^1], 1e-9);
        return Array.ConvertAll(places, place => place / total);
    }

    /// <summary>Both ends and their directions are given; only the lengths of the two handles are free.</summary>
    private static OutlineStep FitOne(ReadOnlySpan<PointD> points, double[] places, PointD startDirection, PointD endDirection)
    {
        PointD start = points[0], end = points[^1];
        double ss = 0, se = 0, ee = 0, sr = 0, er = 0;
        for (int i = 0; i < points.Length; i++)
        {
            double t = places[i], u = 1 - t, b1 = 3 * t * u * u, b2 = 3 * t * t * u;
            PointD a = startDirection * b1, b = endDirection * b2;
            PointD rest = points[i] - (start * (u * u * u + b1) + end * (t * t * t + b2));
            ss += a.Dot(a);
            se += a.Dot(b);
            ee += b.Dot(b);
            sr += a.Dot(rest);
            er += b.Dot(rest);
        }
        double determinant = ss * ee - se * se, chord = start.DistanceTo(end);
        double first = (sr * ee - er * se) / determinant, second = (er * ss - sr * se) / determinant;
        if (Math.Abs(determinant) < 1e-12 || !(first > 1e-3 * chord) || !(second > 1e-3 * chord))
            first = second = chord / 3;
        return new OutlineStep(end, start + startDirection * first, end + endDirection * second);
    }

    private static (double Error, int Index) WorstError(ReadOnlySpan<PointD> points, double[] places, OutlineStep step)
    {
        (double Error, int Index) worst = (0, 0);
        for (int i = 0; i < points.Length; i++)
        {
            double t = places[i], u = 1 - t;
            PointD on = points[0] * (u * u * u) + step.Control1!.Value * (3 * u * u * t) + step.Control2!.Value * (3 * u * t * t) +
                        step.End * (t * t * t);
            double error = on.DistanceTo(points[i]);
            if (error > worst.Error)
                worst = (error, i);
        }
        return worst;
    }
}
