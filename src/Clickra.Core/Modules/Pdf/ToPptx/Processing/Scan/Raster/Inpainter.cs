namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>
/// Fills marked pixels from the picture around them. Colours run smoothly across the gap, so gradients behind text
/// stay gradients.
/// </summary>
internal static class Inpainter
{
    private const int SmoothingRounds = 40;

    /// <summary>One size of the picture; <paramref name="Known"/> is 0 where nothing is known yet.</summary>
    private sealed record Level(int Width, int Height, float[] Colors, float[] Known);

    public static void Fill(ColorImage image, Mask unknown)
    {
        if (unknown.IsEmpty)
            return;
        Level full = FromImage(image, unknown);
        var levels = new List<Level> { full };
        while (levels[^1].Width > 1 || levels[^1].Height > 1)
            levels.Add(Halve(levels[^1]));
        for (int i = levels.Count - 2; i >= 0; i--)
            FillFrom(levels[i], levels[i + 1]);

        int[] gaps = Enumerable.Range(0, unknown.Bits.Length).Where(i => unknown.Bits[i] != 0).ToArray();
        for (int round = 0; round < SmoothingRounds; round++)
            Smooth(full, gaps);
        foreach (int i in gaps)
        {
            for (int channel = 0; channel < 3; channel++)
                image.Data[i * 3 + channel] = (byte)Math.Clamp(MathF.Round(full.Colors[i * 3 + channel]), 0, 255);
        }
    }

    private static Level FromImage(ColorImage image, Mask unknown) => new(
        image.Width,
        image.Height,
        Array.ConvertAll(image.Data, value => (float)value),
        Array.ConvertAll(unknown.Bits, bit => 1f - bit));

    /// <summary>Half the size, made only of the pixels that are known.</summary>
    private static Level Halve(Level level)
    {
        int width = (level.Width + 1) / 2, height = (level.Height + 1) / 2;
        var half = new Level(width, height, new float[width * height * 3], new float[width * height]);
        for (int y = 0; y < level.Height; y++)
        {
            for (int x = 0; x < level.Width; x++)
            {
                int from = y * level.Width + x, to = y / 2 * width + x / 2;
                if (level.Known[from] == 0)
                    continue;
                half.Known[to]++;
                for (int channel = 0; channel < 3; channel++)
                    half.Colors[to * 3 + channel] += level.Colors[from * 3 + channel];
            }
        }
        for (int i = 0; i < half.Known.Length; i++)
        {
            if (half.Known[i] == 0)
                continue;
            for (int channel = 0; channel < 3; channel++)
                half.Colors[i * 3 + channel] /= half.Known[i];
            half.Known[i] = 1;
        }
        return half;
    }

    private static void FillFrom(Level level, Level coarse)
    {
        for (int i = 0; i < level.Known.Length; i++)
        {
            if (level.Known[i] != 0)
                continue;
            double x = Math.Clamp((i % level.Width + 0.5) / 2 - 0.5, 0, coarse.Width - 1);
            double y = Math.Clamp((i / level.Width + 0.5) / 2 - 0.5, 0, coarse.Height - 1);
            int left = (int)x, top = (int)y, right = Math.Min(left + 1, coarse.Width - 1), bottom = Math.Min(top + 1, coarse.Height - 1);
            float across = (float)(x - left), down = (float)(y - top);
            for (int channel = 0; channel < 3; channel++)
            {
                float At(int column, int row) => coarse.Colors[(row * coarse.Width + column) * 3 + channel];
                float upper = At(left, top) + (At(right, top) - At(left, top)) * across;
                float lower = At(left, bottom) + (At(right, bottom) - At(left, bottom)) * across;
                level.Colors[i * 3 + channel] = upper + (lower - upper) * down;
            }
        }
    }

    private static void Smooth(Level level, int[] gaps)
    {
        foreach (int i in gaps)
        {
            int x = i % level.Width, y = i / level.Width;
            int left = x > 0 ? i - 1 : i, right = x < level.Width - 1 ? i + 1 : i;
            int up = y > 0 ? i - level.Width : i, below = y < level.Height - 1 ? i + level.Width : i;
            for (int channel = 0; channel < 3; channel++)
            {
                level.Colors[i * 3 + channel] = (level.Colors[left * 3 + channel] + level.Colors[right * 3 + channel] +
                                                 level.Colors[up * 3 + channel] + level.Colors[below * 3 + channel]) / 4;
            }
        }
    }
}
