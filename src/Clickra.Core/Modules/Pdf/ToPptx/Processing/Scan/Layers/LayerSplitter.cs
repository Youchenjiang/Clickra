using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>A flat page taken apart: background colour, colour areas from back to front, and pictures.</summary>
/// <param name="Scale">Pixels of the analysed picture per pixel of the page.</param>
/// <param name="Rendering">The background and the colour areas alone, in the analysed size.</param>
/// <param name="IsPhoto">True when everything stands on a photo; it has no layers and stays one picture.</param>
internal sealed record PageLayers(
    double Scale,
    PixelColor Background,
    IReadOnlyList<ColorArea> Areas,
    IReadOnlyList<PictureRegion> Pictures,
    ColorImage Rendering,
    bool IsPhoto = false);

internal static class LayerSplitter
{
    private const int LongestSide = 2000;
    private const float VisibleDifference = 25;

    /// <summary>A photo leaves much of the background unexplained, and even the rest is not one colour.</summary>
    private const double PhotoShare = 0.35;
    private const double PhotoUnevenness = 8;

    public static PageLayers Split(ColorImage page, CancellationToken cancellationToken)
    {
        double scale = Math.Min(1, (double)LongestSide / Math.Max(page.Width, page.Height));
        ColorImage image = Resampler.Resize(page, (int)(page.Width * scale), (int)(page.Height * scale));
        ColorMap map = ColorMap.Create(image);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ColorArea> areas = new ColorAreaFinder(map).Find();
        cancellationToken.ThrowIfCancellationRequested();

        int[] owners = PaintAreas(image, areas, map.Colors[map.Background], out ColorImage rendering);
        Mask leftover = FindLeftover(image, rendering, owners);
        if (IsPhoto(image, leftover, owners, map.Colors[map.Background]))
            return new PageLayers(scale, map.Colors[map.Background], [], [], rendering, IsPhoto: true);
        return new PageLayers(scale, map.Colors[map.Background], areas, FindPictures(leftover, owners, areas), rendering);
    }

    /// <summary>Paints the areas like PowerPoint would and returns the topmost area of every pixel, or -1.</summary>
    private static int[] PaintAreas(ColorImage image, IReadOnlyList<ColorArea> areas, PixelColor background, out ColorImage rendering)
    {
        int width = image.Width, height = image.Height;
        var owners = new int[width * height];
        Array.Fill(owners, -1);
        for (int index = 0; index < areas.Count; index++)
        {
            Mask covered = PolygonFill.Fill(areas[index].Rings, width, height);
            for (int i = 0; i < owners.Length; i++)
            {
                if (covered.Bits[i] != 0)
                    owners[i] = index;
            }
        }
        rendering = new ColorImage(width, height);
        for (int i = 0; i < owners.Length; i++)
            rendering[i % width, i / width] = owners[i] < 0 ? background : areas[owners[i]].Color;
        return owners;
    }

    /// <summary>Marks where the page differs from the painted areas, apart from the soft edges of the areas.</summary>
    private static Mask FindLeftover(ColorImage image, ColorImage rendering, int[] owners)
    {
        int width = image.Width, height = image.Height;
        Mask different = Mask.From(width, height, i =>
            image[i % width, i / width].LargestGap(rendering[i % width, i / width]) > VisibleDifference);
        Mask edges = Mask.From(width, height, i =>
            (i % width > 0 && owners[i - 1] != owners[i]) || (i >= width && owners[i - width] != owners[i]) ||
            (i % width < width - 1 && owners[i + 1] != owners[i]) || (i < owners.Length - width && owners[i + width] != owners[i]));
        return different.Minus(edges.Dilate(5)).Open(3);
    }

    private static bool IsPhoto(ColorImage image, Mask leftover, int[] owners, PixelColor background)
    {
        int unexplained = 0, even = 0;
        double difference = 0;
        for (int i = 0; i < owners.Length; i++)
        {
            if (owners[i] >= 0)
                continue;
            if (leftover.Bits[i] != 0)
            {
                unexplained++;
                continue;
            }
            even++;
            difference += image[i % image.Width, i / image.Width].LargestGap(background);
        }
        return unexplained > PhotoShare * (unexplained + even) && difference > PhotoUnevenness * even;
    }

    private static List<PictureRegion> FindPictures(Mask leftover, int[] owners, IReadOnlyList<ColorArea> areas)
    {
        var pictures = new List<PictureRegion>();
        // A pattern on a colour area becomes one picture per area.
        for (int index = 0; index < areas.Count; index++)
        {
            int owner = index;
            if (RegionGrouper.Cut(Mask.From(leftover.Width, leftover.Height, i => leftover.Bits[i] != 0 && owners[i] == owner), areas[index]) is { } pattern)
                pictures.Add(pattern);
        }
        pictures.AddRange(RegionGrouper.Group(Mask.From(leftover.Width, leftover.Height, i => leftover.Bits[i] != 0 && owners[i] < 0)));
        return pictures;
    }
}
