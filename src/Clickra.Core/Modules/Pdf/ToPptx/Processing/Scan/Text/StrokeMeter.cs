using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>Measures how thick the strokes of letters are.</summary>
internal static class StrokeMeter
{
    /// <summary>
    /// The thickness along the middle of the strokes. The thicker strokes count, because slants and dots are thin in
    /// every font.
    /// </summary>
    public static double? Measure(ScannedToken token, Mask ink)
    {
        if (token.Text.All(c => !char.IsLetterOrDigit(c)))
            return null;
        // A border of empty pixels, so that strokes at the edge are measured too.
        var padded = new Mask(ink.Width + 2, ink.Height + 2);
        padded.Add(ink, 1, 1);
        float[] depth = DistanceField.ToNearest(padded, false);
        var middle = new List<float>();
        for (int y = 1; y <= ink.Height; y++)
        {
            for (int x = 1; x <= ink.Width; x++)
            {
                float here = depth[y * padded.Width + x];
                if (here > 0.5f && IsHighest(depth, padded.Width, x, y, here))
                    middle.Add(here);
            }
        }
        if (middle.Count == 0)
            return null;
        return 2 * Statistics.Percentile(middle, token.IsEastAsian ? 50 : 75) - 1;
    }

    private static bool IsHighest(float[] depth, int width, int x, int y, float here)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (depth[(y + dy) * width + x + dx] > here)
                    return false;
            }
        }
        return true;
    }
}
