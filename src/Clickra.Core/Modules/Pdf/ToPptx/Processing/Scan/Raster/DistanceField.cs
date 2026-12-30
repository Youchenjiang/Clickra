namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>Exact straight-line distances between pixels, after Felzenszwalb and Huttenlocher (2012).</summary>
internal static class DistanceField
{
    private const float Far = 1e12f;

    /// <summary>The distance from every pixel to the nearest one that is set (or, with false, that is not set).</summary>
    public static float[] ToNearest(Mask mask, bool isSet)
    {
        int width = mask.Width, height = mask.Height;
        var field = new float[width * height];
        for (int i = 0; i < field.Length; i++)
            field[i] = mask.Bits[i] != 0 == isSet ? 0 : Far;

        Parallel.For(0, width, x => Transform(field, x, width, height));
        Parallel.For(0, height, y => Transform(field, y * width, 1, width));
        for (int i = 0; i < field.Length; i++)
            field[i] = MathF.Sqrt(field[i]);
        return field;
    }

    /// <summary>Replaces each value of one line by the lowest of all parabolas standing on the line.</summary>
    private static void Transform(float[] field, int start, int step, int length)
    {
        var values = new float[length];
        for (int i = 0; i < length; i++)
            values[i] = field[start + i * step];

        var centers = new int[length];
        var limits = new float[length + 1];
        int last = 0;
        limits[0] = float.NegativeInfinity;
        limits[1] = float.PositiveInfinity;
        for (int i = 1; i < length; i++)
        {
            float cross = Crossing(values, centers[last], i);
            while (last > 0 && cross <= limits[last])
                cross = Crossing(values, centers[--last], i);
            centers[++last] = i;
            limits[last] = cross;
            limits[last + 1] = float.PositiveInfinity;
        }

        int at = 0;
        for (int i = 0; i < length; i++)
        {
            while (limits[at + 1] < i)
                at++;
            float distance = i - centers[at];
            field[start + i * step] = Math.Min(distance * distance + values[centers[at]], Far);
        }
    }

    private static float Crossing(float[] values, int left, int right) =>
        (float)(((double)values[right] + (double)right * right - values[left] - (double)left * left) / (2.0 * (right - left)));
}
