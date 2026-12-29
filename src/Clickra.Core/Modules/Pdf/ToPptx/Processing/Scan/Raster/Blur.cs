namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>Averages over the neighbourhood of a pixel.</summary>
internal static class Blur
{
    /// <summary>The mean over a square with the given odd side; at the borders only the pixels inside count.</summary>
    public static float[] Box(float[] data, int width, int height, int side)
    {
        int reach = side / 2;
        var rows = new float[data.Length];
        Parallel.For(0, height, y => Average(data, rows, y * width, 1, width, reach));
        var result = new float[data.Length];
        Parallel.For(0, width, x => Average(rows, result, x, width, height, reach));
        return result;
    }

    public static float[] Gaussian(float[] data, int width, int height, double sigma)
    {
        int reach = (int)Math.Ceiling(3 * sigma);
        float[] weights = Enumerable.Range(-reach, 2 * reach + 1).Select(i => (float)Math.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        float total = weights.Sum();
        weights = Array.ConvertAll(weights, weight => weight / total);
        var rows = new float[data.Length];
        for (int y = 0; y < height; y++)
            Convolve(data, rows, y * width, 1, width, weights);
        var result = new float[data.Length];
        for (int x = 0; x < width; x++)
            Convolve(rows, result, x, width, height, weights);
        return result;
    }

    private static void Average(float[] source, float[] target, int start, int step, int length, int reach)
    {
        double sum = 0;
        int count = 0;
        for (int i = 0; i < Math.Min(reach, length); i++, count++)
            sum += source[start + i * step];
        for (int i = 0; i < length; i++)
        {
            if (i + reach < length)
            {
                sum += source[start + (i + reach) * step];
                count++;
            }
            if (i - reach - 1 >= 0)
            {
                sum -= source[start + (i - reach - 1) * step];
                count--;
            }
            target[start + i * step] = (float)(sum / count);
        }
    }

    private static void Convolve(float[] source, float[] target, int start, int step, int length, float[] weights)
    {
        int reach = weights.Length / 2;
        for (int i = 0; i < length; i++)
        {
            float sum = 0;
            for (int j = -reach; j <= reach; j++)
                sum += source[start + Math.Clamp(i + j, 0, length - 1) * step] * weights[j + reach];
            target[start + i * step] = sum;
        }
    }
}
