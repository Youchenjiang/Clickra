using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>
/// The height of the ink gives only a rough font size. The width of whole words is much more exact, once the font is
/// known.
/// </summary>
internal static class LineSizer
{
    private const double LargestCorrection = 0.2;
    private const double ReliableScore = 0.8;
    private const double SameSize = 1e-6;

    /// <summary>A line that is even wider for its height has spaced out letters rather than larger ones.</summary>
    private const double LargestGrowth = 1.35;

    public static void Fit(ScannedLine line, LineFonts fonts)
    {
        double[] sizes = [.. SizesFromWords(line, fonts.Latin), .. SizesFromPitch(line)];
        sizes = Array.FindAll(sizes, size => Math.Abs(size - line.Size) < LargestCorrection * line.Size);
        if (sizes.Length > 0)
            Scale(line, Statistics.Median(sizes) / line.Size);
        else
            FitToWidth(line);
    }

    private static IEnumerable<double> SizesFromWords(ScannedLine line, FontMatch? font)
    {
        if (font is not { Score: >= ReliableScore, Painter: { } painter })
            yield break;
        foreach (ScannedToken token in line.Tokens.Where(token => token.IsLatinWord && Math.Abs(token.Size - line.Size) < SameSize))
        {
            if (painter.MeasureWidth(token.Text) is { } width)
                yield return (token.X1 - token.X0) / width;
        }
    }

    /// <summary>Chinese characters are all as wide as the font size, so their distance shows it.</summary>
    private static IEnumerable<double> SizesFromPitch(ScannedLine line)
    {
        for (int i = 0; i + 2 < line.Tokens.Count; i++)
        {
            ScannedToken[] run = [.. line.Tokens.Skip(i).Take(3)];
            if (Array.TrueForAll(run, token => token is { IsEastAsian: true, IsPunctuation: false, Text.Length: 1 }) &&
                !run[1].SpaceBefore && !run[2].SpaceBefore)
            {
                yield return ((run[2].X0 + run[2].X1) - (run[0].X0 + run[0].X1)) / 4;
            }
        }
    }

    /// <summary>
    /// Without a known font, usual letter widths show a size that is clearly off, as on tilted or noisy scans.
    /// </summary>
    private static void FitToWidth(ScannedLine line)
    {
        double expected = line.Tokens.Sum(token =>
            TextMetrics.Width(token.Text) * token.Size + (token.SpaceBefore ? 0.28 * token.Size : 0));
        double actual = line.X1 - line.X0;
        if (actual <= 0 || expected <= 0)
            return;
        double factor = actual / expected;
        if (factor < 0.98)
            Scale(line, factor);
        else if (factor is > 1.1 and < LargestGrowth)
            Scale(line, 0.95 * factor);
    }

    private static void Scale(ScannedLine line, double factor)
    {
        foreach (ScannedToken token in line.Tokens)
            token.Size *= factor;
        line.Size *= factor;
    }
}
