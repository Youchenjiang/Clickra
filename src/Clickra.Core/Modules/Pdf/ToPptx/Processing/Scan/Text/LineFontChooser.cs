using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>The fonts of a line, and the words that look like a logo and should stay a picture.</summary>
internal sealed record LineFonts(FontMatch? Latin, FontMatch? EastAsian, IReadOnlyList<ScannedToken> Logo);

/// <summary>Chooses fonts line by line from the longest word and the longest run of Chinese characters.</summary>
internal sealed class LineFontChooser(FontMatcher matcher)
{
    private const double LatinLogo = 0.85;
    private const double EastAsianLogo = 0.7;
    private const int LongestRun = 8;

    public LineFonts Choose(ScannedLine line, ColorImage image)
    {
        List<ScannedToken> run = LongestEastAsianRun(line.Tokens);
        ScannedToken? word = line.Tokens.Where(token => token.IsLatinWord).MaxBy(token => token.Text.Length);
        FontMatch? eastAsian = run.Count > 0 ? matcher.Find(SampleRun(run, line, image), run[0].Bold ?? false, true) : null;
        FontMatch? latin = word is not null ? matcher.Find(SampleWord(word, line, image), word.Bold ?? false, false) : null;
        return new LineFonts(latin, eastAsian, FindLogo(line, latin, eastAsian));
    }

    /// <summary>
    /// Text that no font comes close to is most likely a logo, and another font would only distort it: the only Latin
    /// word of a line, or a line of a few Chinese characters.
    /// </summary>
    private IReadOnlyList<ScannedToken> FindLogo(ScannedLine line, FontMatch? latin, FontMatch? eastAsian)
    {
        ScannedToken[] words = line.Tokens.Where(token => token.IsLatinWord).ToArray();
        int characters = line.Tokens.Where(token => token.IsEastAsian && !token.IsPunctuation).Sum(token => token.Text.Length);
        if (words.Length == 1 && words[0].Text.Count(char.IsLetter) >= 3)
            return matcher.CanMatch(false) && (latin?.Score ?? 0) < LatinLogo ? words : [];
        return words.Length == 0 && characters is >= 2 and <= 6 && matcher.CanMatch(true) && (eastAsian?.Score ?? 0) < EastAsianLogo
            ? line.Tokens
            : [];
    }

    private static List<ScannedToken> LongestEastAsianRun(List<ScannedToken> tokens)
    {
        List<ScannedToken> longest = [], current = [];
        foreach (ScannedToken token in tokens)
        {
            if (token.IsEastAsian && !token.IsPunctuation)
                current.Add(token);
            else
                current = [];
            if (current.Count > longest.Count)
                longest = [.. current];
        }
        return longest.Take(LongestRun).ToList();
    }

    private static List<InkSample> SampleRun(List<ScannedToken> run, ScannedLine line, ColorImage image)
    {
        var samples = new List<InkSample>();
        foreach (ScannedToken token in run)
        {
            if (CutInk(token, line, image, 0.1) is { } ink)
                samples.Add(new InkSample(ink, token.Text));
        }
        return samples;
    }

    private static List<InkSample> SampleWord(ScannedToken word, ScannedLine line, ColorImage image) =>
        CutInk(word, line, image, 0.5) is { } ink ? [new InkSample(ink, word.Text)] : [];

    /// <summary>The ink of a word without the lines above and below it or the neighbouring letters.</summary>
    private static Mask? CutInk(ScannedToken token, ScannedLine line, ColorImage image, double margin)
    {
        double size = token.Size;
        var area = new PixelRect(
            (int)(token.X0 - margin * size),
            (int)(token.Baseline - 1.2 * size),
            (int)(token.X1 + margin * size),
            (int)(token.Baseline + 0.35 * size)).ClampTo(image.Width, image.Height);
        if (area.Width < 4 || area.Height < 4)
            return null;
        Components components = Components.Find(image.FurtherThan(line.Background, line.Threshold, area));
        double top = token.Baseline - 0.6 * size - area.Y0, bottom = token.Baseline - 0.15 * size - area.Y0;
        HashSet<int> kept = components.Items
            .Where(item => (token.IsEastAsian || (item.Bounds.Y0 <= bottom && item.Bounds.Y1 >= top)) &&
                           area.X0 + (item.Bounds.X0 + item.Bounds.X1) / 2.0 is var middle && middle >= token.X0 && middle <= token.X1)
            .Select(item => item.Label)
            .ToHashSet();
        Mask ink = components.Select(kept);
        PixelRect bounds = ink.Bounds();
        return bounds.IsEmpty || ink.Count < 10 ? null : ink.Crop(bounds);
    }
}
