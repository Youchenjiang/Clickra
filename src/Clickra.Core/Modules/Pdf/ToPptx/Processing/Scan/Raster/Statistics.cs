namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

internal static class Statistics
{
    public static float Median(IEnumerable<float> values) => Percentile(values, 50);

    public static double Median(IEnumerable<double> values) => Percentile(values.Select(value => (float)value), 50);

    /// <summary>The value below which the given share (0 to 100) of the values lies; 0 when there are none.</summary>
    public static float Percentile(IEnumerable<float> values, double percent)
    {
        float[] sorted = values.ToArray();
        if (sorted.Length == 0)
            return 0;
        Array.Sort(sorted);
        double position = (sorted.Length - 1) * percent / 100;
        int low = (int)position, high = Math.Min(low + 1, sorted.Length - 1);
        return (float)(sorted[low] + (sorted[high] - sorted[low]) * (position - low));
    }
}
