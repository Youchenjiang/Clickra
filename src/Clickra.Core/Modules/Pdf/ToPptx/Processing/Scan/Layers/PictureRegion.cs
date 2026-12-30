using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>
/// Something on the page that is no even colour area: a photo, an icon or a pattern. <paramref name="Area"/> is the
/// colour area it lies on, or null on the background.
/// </summary>
internal sealed record PictureRegion(PixelRect Bounds, Mask Silhouette, ColorArea? Area);

/// <summary>Puts leftover pixels on the background together to objects.</summary>
internal static class RegionGrouper
{
    private const int FewestPixels = 30;

    public static IEnumerable<PictureRegion> Group(Mask rest)
    {
        int side = Math.Max(rest.Width, rest.Height), total = rest.Width * rest.Height;
        // Small gaps first, to join the pieces of one object such as the strokes of a logo.
        Components joined = Components.Find(rest.CloseRound(Math.Max(3, (int)(0.006 * side) | 1)));
        var small = new Mask(rest.Width, rest.Height);
        foreach (List<Component> group in GroupInside(joined.Items))
        {
            Mask pixels = joined.Select(group.Select(item => item.Label).ToHashSet()).And(rest);
            if (group[0].Area < 0.0004 * total)
                small.Add(pixels, 0, 0);
            else if (Cut(pixels, null) is { } region)
                yield return region;
        }
        // Tiny objects that lie close together, such as dots and stars, become one picture.
        Components clusters = Components.Find(small.DilateRound(Math.Max(9, (int)(0.025 * side) | 1)));
        foreach (Component cluster in clusters.Items)
        {
            if (Cut(clusters.Select(new HashSet<int> { cluster.Label }).And(small), null) is { } region)
                yield return region;
        }
    }

    public static PictureRegion? Cut(Mask pixels, ColorArea? area)
    {
        PixelRect bounds = pixels.Bounds();
        if (bounds.IsEmpty)
            return null;
        Mask silhouette = pixels.Crop(bounds);
        return silhouette.Count < FewestPixels ? null : new PictureRegion(bounds, silhouette, area);
    }

    /// <summary>Pieces that lie inside the box of a larger one belong to it. The largest comes first.</summary>
    private static List<List<Component>> GroupInside(IReadOnlyList<Component> items)
    {
        var groups = new List<List<Component>>();
        foreach (Component item in items.OrderByDescending(item => item.Area))
        {
            List<Component>? around = groups.Find(group =>
                group[0].Bounds.X0 <= item.Bounds.X0 && group[0].Bounds.Y0 <= item.Bounds.Y0 &&
                group[0].Bounds.X1 >= item.Bounds.X1 && group[0].Bounds.Y1 >= item.Bounds.Y1);
            if (around is null)
                groups.Add([item]);
            else
                around.Add(item);
        }
        return groups;
    }
}
