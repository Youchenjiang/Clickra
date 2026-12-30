using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>The few main colours of a page and which pixels have them.</summary>
internal sealed class ColorMap
{
    private const int MostColors = 12;
    private const float SameColor = 25;
    private const float NearColor = 30;
    private const float FlatDeviation = 6;
    private const int RefineRounds = 8;

    private ColorMap(int width, int height, PixelColor[] colors, int[] nearest, bool[] flat, int background) =>
        (Width, Height, Colors, Nearest, Flat, Background) = (width, height, colors, nearest, flat, background);

    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<PixelColor> Colors { get; }

    /// <summary>The index of the main colour of every pixel, or -1 when it has none of them.</summary>
    public int[] Nearest { get; private set; } // skipcq: CS-W1096 — one entry per pixel; a copy for every reader would be slow.

    /// <summary>True for pixels whose neighbourhood has a single even colour.</summary>
    public bool[] Flat { get; } // skipcq: CS-W1096 — one entry per pixel; a copy for every reader would be slow.

    /// <summary>The index of the colour that fills most of the page border.</summary>
    public int Background { get; }

    public Mask MaskOf(int color) => Mask.From(Width, Height, i => Nearest[i] == color);

    public static ColorMap Create(ColorImage image)
    {
        bool[] flat = FindFlat(image);
        PixelColor[] colors = FindColors(image, flat);
        int[] nearest = AssignColors(image, colors, NearColor);
        var map = new ColorMap(image.Width, image.Height, colors, nearest, flat, FindBackground(nearest, image.Width, image.Height, colors.Length));
        map.MergeDecorations();
        return map;
    }

    private static bool[] FindFlat(ColorImage image)
    {
        int count = image.Width * image.Height;
        var deviation = new float[count];
        for (int channel = 0; channel < 3; channel++)
        {
            var values = new float[count];
            for (int i = 0; i < count; i++)
                values[i] = image.Data[i * 3 + channel];
            float[] mean = Blur.Box(values, image.Width, image.Height, 5);
            float[] square = Blur.Box(Array.ConvertAll(values, value => value * value), image.Width, image.Height, 5);
            for (int i = 0; i < count; i++)
                deviation[i] += MathF.Sqrt(Math.Max(square[i] - mean[i] * mean[i], 0)) / 3;
        }
        return Array.ConvertAll(deviation, value => value < FlatDeviation);
    }

    /// <summary>Starts from the most frequent colours and moves each to the middle of the pixels closest to it.</summary>
    private static PixelColor[] FindColors(ColorImage image, bool[] flat)
    {
        var bins = new Dictionary<int, (double R, double G, double B, int Count)>();
        int total = 0;
        for (int i = 0; i < flat.Length; i++)
        {
            if (!flat[i])
                continue;
            (byte r, byte g, byte b) = (image.Data[i * 3], image.Data[i * 3 + 1], image.Data[i * 3 + 2]);
            int key = r >> 3 << 10 | g >> 3 << 5 | b >> 3;
            bins.TryGetValue(key, out var bin);
            bins[key] = (bin.R + r, bin.G + g, bin.B + b, bin.Count + 1);
            total++;
        }
        (PixelColor Color, int Count)[] samples = bins.Values
            .Select(bin => (new PixelColor((float)(bin.R / bin.Count), (float)(bin.G / bin.Count), (float)(bin.B / bin.Count)), bin.Count))
            .OrderByDescending(sample => sample.Count)
            .ToArray();
        if (samples.Length == 0)
            return [new PixelColor(255, 255, 255)];

        var colors = new List<PixelColor>();
        foreach ((PixelColor color, _) in samples)
        {
            if (colors.Count < MostColors && colors.TrueForAll(known => known.DistanceTo(color) >= SameColor))
                colors.Add(color);
        }
        for (int round = 0; round < RefineRounds; round++)
            colors = Refine(colors, samples);
        return colors.Where(color => samples.Where(sample => Closest(colors, sample.Color) == colors.IndexOf(color)).Sum(sample => sample.Count) >= 0.002 * total)
            .DefaultIfEmpty(colors[0])
            .ToArray();
    }

    private static List<PixelColor> Refine(List<PixelColor> colors, (PixelColor Color, int Count)[] samples)
    {
        var sums = new (double R, double G, double B, double Count)[colors.Count];
        foreach ((PixelColor color, int count) in samples)
        {
            ref var sum = ref sums[Closest(colors, color)];
            sum = (sum.R + color.R * count, sum.G + color.G * count, sum.B + color.B * count, sum.Count + count);
        }
        var refined = new List<PixelColor>();
        foreach (var sum in sums.Where(sum => sum.Count > 0))
        {
            var color = new PixelColor((float)(sum.R / sum.Count), (float)(sum.G / sum.Count), (float)(sum.B / sum.Count));
            if (refined.TrueForAll(known => known.DistanceTo(color) >= SameColor))
                refined.Add(color);
        }
        return refined;
    }

    private static int Closest(IReadOnlyList<PixelColor> colors, PixelColor color)
    {
        int closest = 0;
        for (int i = 1; i < colors.Count; i++)
        {
            if (color.DistanceTo(colors[i]) < color.DistanceTo(colors[closest]))
                closest = i;
        }
        return closest;
    }

    private static int[] AssignColors(ColorImage image, PixelColor[] colors, float limit)
    {
        var nearest = new int[image.Width * image.Height];
        Parallel.For(0, image.Height, y =>
        {
            for (int x = 0; x < image.Width; x++)
            {
                PixelColor color = image[x, y];
                int closest = Closest(colors, color);
                nearest[y * image.Width + x] = color.DistanceTo(colors[closest]) < limit ? closest : -1;
            }
        });
        return nearest;
    }

    private static int FindBackground(int[] nearest, int width, int height, int colorCount)
    {
        var counts = new int[colorCount];
        void Count(int index)
        {
            if (nearest[index] >= 0)
                counts[nearest[index]]++;
        }
        for (int x = 0; x < width; x++)
        {
            Count(x);
            Count((height - 1) * width + x);
        }
        for (int y = 0; y < height; y++)
        {
            Count(y * width);
            Count(y * width + width - 1);
        }
        return Array.IndexOf(counts, counts.Max());
    }

    /// <summary>
    /// A colour that lies mostly inside another one, such as a light pattern on a dark area, joins that colour.
    /// </summary>
    private void MergeDecorations()
    {
        int[] parents = Enumerable.Range(0, Colors.Count).Select(FindSurrounding).ToArray();
        int[] sizes = new int[Colors.Count];
        foreach (int color in Nearest.Where(color => color >= 0))
            sizes[color]++;
        for (int color = 0; color < parents.Length; color++)
        {
            // Two colours that surround each other join the larger one.
            int parent = parents[color];
            int larger = sizes[color] >= sizes[parent] ? color : parent;
            if (parents[parent] == color)
                parents[larger] = larger;
        }
        Nearest = Array.ConvertAll(Nearest, color => color < 0 ? -1 : FindRoot(parents, color));
    }

    private static int FindRoot(int[] parents, int color)
    {
        for (int step = 0; step < parents.Length && parents[color] != color; step++)
            color = parents[color];
        return color;
    }

    private int FindSurrounding(int color)
    {
        if (color == Background)
            return color;
        Mask own = MaskOf(color);
        Mask ring = own.Dilate(7).Minus(own);
        var counts = new int[Colors.Count];
        for (int i = 0; i < Nearest.Length; i++)
        {
            if (ring.Bits[i] != 0 && Nearest[i] >= 0)
                counts[Nearest[i]]++;
        }
        int most = Array.IndexOf(counts, counts.Max());
        return most != Background && counts[most] > 0.55 * counts.Sum() ? most : color;
    }
}
