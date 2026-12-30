namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>Changes the size of pictures.</summary>
internal static class Resampler
{
    /// <summary>
    /// The pixels that make up one target pixel, with their shares. Shrinking averages the covered pixels; enlarging
    /// mixes the two nearest.
    /// </summary>
    private readonly record struct Source(int First, float[] Shares);

    public static ColorImage Resize(ColorImage image, int width, int height)
    {
        if (width == image.Width && height == image.Height)
            return image;
        float[] values = Resize(Array.ConvertAll(image.Data, value => (float)value), image.Width, image.Height, 3, width, height);
        return new ColorImage(width, height, Array.ConvertAll(values, value => (byte)Math.Clamp(MathF.Round(value), 0, 255)));
    }

    /// <summary>Resizes a picture with one value per pixel.</summary>
    public static float[] Resize(float[] data, int width, int height, int newWidth, int newHeight) =>
        Resize(data, width, height, 1, newWidth, newHeight);

    /// <summary>The share of set pixels inside every target pixel.</summary>
    public static float[] Resize(Mask mask, int width, int height) =>
        Resize(Array.ConvertAll(mask.Bits, bit => (float)bit), mask.Width, mask.Height, width, height);

    private static float[] Resize(float[] data, int width, int height, int channels, int newWidth, int newHeight)
    {
        Source[] columns = Sources(width, newWidth), rows = Sources(height, newHeight);
        var narrow = new float[newWidth * height * channels];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < newWidth; x++)
            {
                for (int channel = 0; channel < channels; channel++)
                    narrow[(y * newWidth + x) * channels + channel] =
                        Mix(data, (y * width + columns[x].First) * channels + channel, channels, columns[x].Shares);
            }
        });
        var result = new float[newWidth * newHeight * channels];
        Parallel.For(0, newHeight, y =>
        {
            for (int i = 0; i < newWidth * channels; i++)
                result[y * newWidth * channels + i] = Mix(narrow, rows[y].First * newWidth * channels + i, newWidth * channels, rows[y].Shares);
        });
        return result;
    }

    private static float Mix(float[] data, int start, int step, float[] shares)
    {
        float sum = 0;
        for (int i = 0; i < shares.Length; i++)
            sum += data[start + i * step] * shares[i];
        return sum;
    }

    private static Source[] Sources(int length, int newLength)
    {
        double scale = (double)length / newLength;
        return Enumerable.Range(0, newLength).Select(i => scale > 1 ? Covered(i, scale, length) : Nearest(i, scale, length)).ToArray();
    }

    private static Source Covered(int index, double scale, int length)
    {
        double from = index * scale, to = Math.Min((index + 1) * scale, length);
        int first = (int)from, last = Math.Min((int)Math.Ceiling(to), length) - 1;
        var shares = new float[last - first + 1];
        for (int i = first; i <= last; i++)
            shares[i - first] = (float)((Math.Min(i + 1, to) - Math.Max(i, from)) / (to - from));
        return new Source(first, shares);
    }

    private static Source Nearest(int index, double scale, int length)
    {
        double middle = Math.Clamp((index + 0.5) * scale - 0.5, 0, length - 1);
        int first = Math.Min((int)middle, Math.Max(length - 2, 0));
        float share = (float)(middle - first);
        return length == 1 ? new Source(0, [1]) : new Source(first, [1 - share, share]);
    }
}
