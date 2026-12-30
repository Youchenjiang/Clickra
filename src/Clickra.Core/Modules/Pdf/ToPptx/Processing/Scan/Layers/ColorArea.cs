using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>An area of one colour with clean outlines: the outer one first, then the holes.</summary>
internal sealed record ColorArea(IReadOnlyList<OutlinePath> Outlines, BasicShape? Basic, PixelColor Color)
{
    /// <summary>The outlines as points, for painting the area.</summary>
    public IReadOnlyList<PointD[]> Rings { get; } = Outlines.Select(outline => outline.Flatten((_, _) => 16).ToArray()).ToArray();

    public double Size => Math.Abs(PolygonRegion.SignedArea(Rings[0])) - Rings.Skip(1).Sum(ring => Math.Abs(PolygonRegion.SignedArea(ring)));
}

/// <summary>Finds the areas of a page that have one even colour and a clean edge.</summary>
internal sealed class ColorAreaFinder(ColorMap map)
{
    private const double SmallestArea = 0.0012;
    private const double RaggedEdge = 4.5;
    private const int Margin = 8;

    private readonly int _total = map.Width * map.Height;
    private readonly int _side = Math.Max(map.Width, map.Height);

    private sealed record Draft(TracedOutline Outer, List<TracedOutline> Holes, PixelColor Color);

    /// <summary>The areas from the largest to the smallest.</summary>
    public IReadOnlyList<ColorArea> Find()
    {
        Mask restless = FindRestless();
        Mask busy = SpreadRestless(restless);
        int[] major = FindMajor(restless, busy);
        var drafts = new List<Draft>();
        for (int color = 0; color < map.Colors.Count; color++)
        {
            if (color != map.Background)
                drafts.AddRange(TraceColor(color, major));
        }
        OutlineAligner.Align(drafts.SelectMany(draft => draft.Holes.Prepend(draft.Outer)));
        return drafts.Select(Finish).OrderByDescending(area => area.Size).ToArray();
    }

    private static ColorArea Finish(Draft draft)
    {
        BasicShape? basic = draft.Holes.Count == 0 ? draft.Outer.Simple : null;
        return new ColorArea(draft.Holes.Prepend(draft.Outer).Select(ToPath).ToArray(), basic, draft.Color);
    }

    private static OutlinePath ToPath(TracedOutline outline) =>
        outline.Simple is { } simple ? BasicOutline.Create(simple) : OutlineBuilder.Build(outline);

    /// <summary>
    /// Pixels that look like a photo: many without a main colour, or areas whose edge is ragged.
    /// </summary>
    private Mask FindRestless()
    {
        float[] unknown = Blur.Box(Array.ConvertAll(map.Nearest, color => color < 0 ? 1f : 0f), map.Width, map.Height, 15);
        Mask restless = Mask.From(map.Width, map.Height, i => unknown[i] > 0.35f);
        for (int color = 0; color < map.Colors.Count; color++)
        {
            if (color == map.Background)
                continue;
            Components components = Components.Find(map.MaskOf(color).Open(3));
            foreach (Component component in components.Items.Where(item => item.Area >= 0.0003 * _total))
            {
                Mask cut = components.Cut(component);
                if (Raggedness(cut) > RaggedEdge)
                    restless.Add(cut, component.Bounds.X0, component.Bounds.Y0);
            }
        }
        return restless;
    }

    private Mask SpreadRestless(Mask restless)
    {
        int side = Math.Max(9, (int)(0.012 * _side) | 1);
        return restless.Dilate(side).Close(side);
    }

    /// <summary>Corners per 100 pixels of edge. Drawn shapes have few, photos many.</summary>
    private static double Raggedness(Mask mask)
    {
        Contour[] outer = ContourTracer.Trace(mask).Where(contour => !contour.IsHole).ToArray();
        return 100.0 * outer.Sum(contour => PolygonSimplifier.Simplify(contour.Points, 1.5).Length) /
               Math.Max(outer.Sum(contour => contour.Length), 1);
    }

    /// <summary>The colour of every pixel that belongs to the background or a large clean area; -1 elsewhere.</summary>
    private int[] FindMajor(Mask restless, Mask busy)
    {
        int[] major = Array.ConvertAll(map.Nearest, color => color == map.Background ? color : -1);
        for (int color = 0; color < map.Colors.Count; color++)
        {
            if (color == map.Background)
                continue;
            Components components = Components.Find(map.MaskOf(color).Open(3));
            HashSet<int> clean = components.Items
                .Where(item => item.Area >= SmallestArea * _total && IsClean(components.Cut(item), item, restless, busy))
                .Select(item => item.Label)
                .ToHashSet();
            for (int i = 0; i < major.Length && clean.Count > 0; i++)
            {
                if (components.Labels[i] != 0 && clean.Contains(components.Labels[i]))
                    major[i] = color;
            }
        }
        return major;
    }

    private bool IsClean(Mask cut, Component component, Mask restless, Mask busy)
    {
        double edge = ContourTracer.Trace(cut).Where(contour => !contour.IsHole).Sum(contour => contour.Length);
        // Lines and letters are too thin, and what lies in or around a photo belongs to it.
        if (component.Area / Math.Max(edge, 1) < 3 || Share(cut, component.Bounds, i => busy.Bits[i] != 0) > 0.3 ||
            Raggedness(cut) > RaggedEdge)
        {
            return false;
        }
        var padded = new Mask(cut.Width + 2 * Margin, cut.Height + 2 * Margin);
        padded.Add(cut, Margin, Margin);
        Mask ring = padded.Dilate(15).Minus(padded.Dilate(7));
        return Share(ring, component.Bounds.Grow(Margin), i => restless.Bits[i] != 0 || map.Nearest[i] < 0) <= 0.25 &&
               Share(cut, component.Bounds, i => map.Flat[i]) > 0.6;
    }

    /// <summary>The share of the set pixels of a cut-out for which the page pixel has a property.</summary>
    private double Share(Mask cut, PixelRect place, Func<int, bool> hasProperty)
    {
        int all = 0, matching = 0;
        for (int y = 0; y < cut.Height; y++)
        {
            for (int x = 0; x < cut.Width; x++)
            {
                int pageX = place.X0 + x, pageY = place.Y0 + y;
                if (!cut[x, y] || pageX < 0 || pageY < 0 || pageX >= map.Width || pageY >= map.Height)
                    continue;
                all++;
                if (hasProperty(pageY * map.Width + pageX))
                    matching++;
            }
        }
        return all == 0 ? 0 : (double)matching / all;
    }

    /// <summary>
    /// Closes small patterns inside the areas of a colour, without growing into the background or other areas, and
    /// traces what comes out.
    /// </summary>
    private IEnumerable<Draft> TraceColor(int color, int[] major)
    {
        Mask own = Mask.From(map.Width, map.Height, i => major[i] == color);
        if (own.IsEmpty)
            yield break;
        int side = Math.Max(5, (int)(0.012 * _side) | 1);
        Mask closed = own.CloseRound(side);
        Mask blocked = Mask.From(map.Width, map.Height, i => major[i] >= 0 && major[i] != color);
        Components components = Components.Find(closed.Minus(blocked).Open(3));
        foreach (Component component in components.Items.Where(item => item.Area >= SmallestArea * _total))
        {
            foreach (Mask part in SplitNecks(components.Cut(component)))
            {
                if (TraceArea(part, component.Bounds, map.Colors[color]) is { } draft)
                    yield return draft;
            }
        }
    }

    private Draft? TraceArea(Mask part, PixelRect place, PixelColor color)
    {
        List<Contour> contours = ContourTracer.Trace(part);
        PointD[] Move(PointD[] points) => Array.ConvertAll(points, point => point + new PointD(place.X0, place.Y0));
        Contour? outer = contours.Where(contour => !contour.IsHole).MaxBy(contour => contour.Area);
        if (outer is null || outer.Area < SmallestArea * _total)
            return null;
        List<TracedOutline> holes = contours
            .Where(contour => contour.IsHole && contour.Area > 0.02 * outer.Area && contour.Area > 150)
            .Select(contour => OutlineTracer.Trace(Move(contour.Points)))
            .ToList();
        return new Draft(OutlineTracer.Trace(Move(outer.Points)), holes, color);
    }

    /// <summary>
    /// Two areas of the same colour that touch only at a corner or a thin neck are separated before tracing.
    /// </summary>
    private IEnumerable<Mask> SplitNecks(Mask area)
    {
        Components cores = Components.Find(area.OpenRound(7), joinCorners: false);
        Component[] seeds = cores.Items.Where(item => item.Area >= SmallestArea * _total).ToArray();
        if (seeds.Length < 2)
            return [area];
        // Every pixel goes to the closest core.
        float[][] distances = seeds.Select(seed => DistanceField.ToNearest(cores.Select(new HashSet<int> { seed.Label }), true)).ToArray();
        return seeds.Select((_, index) => Mask.From(area.Width, area.Height, i =>
            area.Bits[i] != 0 && distances[index][i] < 12 && Array.TrueForAll(distances, other => distances[index][i] <= other[i])));
    }
}
