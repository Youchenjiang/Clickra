using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>
/// Gives lines and circles that almost coincide in different outlines exactly the same place, so edges that were
/// aligned in the design are aligned again.
/// </summary>
internal static class OutlineAligner
{
    public static void Align(IEnumerable<TracedOutline> outlines)
    {
        OutlinePrimitive[] all = outlines.SelectMany(outline => outline.Primitives).ToArray();
        foreach (List<OutlinePrimitive> level in Group(all.Where(line => line.IsHorizontal), line => line.Anchor.Y))
        {
            double y = level.Average(line => line.Anchor.Y);
            level.ForEach(line => line.Anchor = line.Anchor with { Y = y });
        }
        foreach (List<OutlinePrimitive> upright in Group(all.Where(line => line.IsVertical), line => line.Anchor.X))
        {
            double x = upright.Average(line => line.Anchor.X);
            upright.ForEach(line => line.Anchor = line.Anchor with { X = x });
        }
        foreach (List<OutlinePrimitive> alike in Group(all.Where(arc => arc.Kind == PrimitiveKind.Arc), arc => arc.Radius))
            AlignCenters(alike);
    }

    private static void AlignCenters(List<OutlinePrimitive> arcs)
    {
        while (arcs.Count > 0)
        {
            PointD first = arcs[0].Anchor;
            List<OutlinePrimitive> same = arcs.FindAll(arc => arc.Anchor.DistanceTo(first) <= 2 * OutlineTracer.Tolerance);
            var center = new PointD(same.Average(arc => arc.Anchor.X), same.Average(arc => arc.Anchor.Y));
            double radius = same.Average(arc => arc.Radius);
            foreach (OutlinePrimitive arc in same)
            {
                arc.Anchor = center;
                arc.Radius = radius;
                arcs.Remove(arc);
            }
        }
    }

    private static List<List<OutlinePrimitive>> Group(IEnumerable<OutlinePrimitive> primitives, Func<OutlinePrimitive, double> place)
    {
        var groups = new List<List<OutlinePrimitive>>();
        foreach (OutlinePrimitive primitive in primitives.OrderBy(place))
        {
            if (groups.Count > 0 && place(primitive) - place(groups[^1][^1]) <= OutlineTracer.Tolerance)
                groups[^1].Add(primitive);
            else
                groups.Add([primitive]);
        }
        return groups;
    }
}
