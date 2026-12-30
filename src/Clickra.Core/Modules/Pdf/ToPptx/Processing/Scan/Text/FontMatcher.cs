using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>The installed font that looks most like the text, and how alike they are (1 is the same).</summary>
internal readonly record struct FontMatch(string Family, bool IsHeavy, double Score, GlyphPainter? Painter);

/// <summary>A piece of text cut out of the picture.</summary>
internal readonly record struct InkSample(Mask Ink, string Text);

/// <summary>
/// Text recognition does not tell the font. This draws the text with common fonts of the computer and keeps the one
/// that looks most alike.
/// </summary>
internal sealed class FontMatcher
{
    private const double LowestScore = 0.2;
    private const double HeavyPenalty = 0.06;
    private const int GlyphSide = 64;
    private const int GlyphMargin = 8;
    private const int WordHeight = 48;

    private static readonly string[] LatinFamilies =
    [
        "Arial", "Arial Black", "Segoe UI", "Segoe UI Semibold", "Segoe UI Black", "Calibri", "Verdana", "Tahoma",
        "Trebuchet MS", "Century Gothic", "Franklin Gothic Medium", "Bahnschrift", "Gill Sans MT", "Georgia",
        "Times New Roman", "Microsoft JhengHei", "Noto Sans TC", "Montserrat", "Roboto", "Open Sans", "Inter", "Lato",
        "Poppins", "Liberation Sans", "DejaVu Sans", "Microsoft YaHei", "Noto Sans CJK TC", "Source Han Sans TC",
        "Helvetica Neue", "PingFang TC",
    ];

    private static readonly string[] EastAsianFamilies =
    [
        "Microsoft JhengHei", "Microsoft YaHei", "PMingLiU", "MingLiU", "DFKai-SB", "Noto Sans TC", "Noto Sans CJK TC",
        "Source Han Sans TC", "Noto Serif TC", "Noto Serif CJK TC", "PingFang TC", "WenQuanYi Zen Hei",
    ];

    private sealed class Entry(InstalledFont font)
    {
        private readonly Lazy<GlyphPainter?> _painter = new(() => GlyphPainter.Open(font));

        public string Family { get; } = font.Family;
        public bool IsBold { get; } = font.Weight >= 600;
        public bool IsHeavy { get; } = font.Weight >= 800;
        public GlyphPainter? Painter => _painter.Value;
    }

    private readonly Entry[] _latin;
    private readonly Entry[] _eastAsian;

    public FontMatcher(InstalledFonts fonts)
    {
        _latin = Choose(fonts, LatinFamilies);
        _eastAsian = Choose(fonts, EastAsianFamilies);
    }

    /// <summary>True when there is any font to compare with.</summary>
    public bool CanMatch(bool eastAsian) => (eastAsian ? _eastAsian : _latin).Length > 0;

    /// <summary>Finds the most similar font among those of the same weight.</summary>
    public FontMatch? Find(IReadOnlyList<InkSample> samples, bool bold, bool eastAsian)
    {
        if (samples.Count == 0)
            return null;
        Entry[] entries = (eastAsian ? _eastAsian : _latin).Where(entry => entry.IsBold == bold).ToArray();
        if (entries.Length == 0)
            return null;
        var matches = new FontMatch[entries.Length];
        Parallel.For(0, entries.Length, index =>
        {
            Entry entry = entries[index];
            matches[index] = new FontMatch(entry.Family, entry.IsHeavy, Score(entry, samples, eastAsian), entry.Painter);
        });
        FontMatch best = matches.MaxBy(match => match.Score);
        return best.Score < LowestScore ? null : best;
    }

    private static Entry[] Choose(InstalledFonts fonts, string[] families)
    {
        var wanted = families.Select(FontNameParser.Normalize).ToHashSet(StringComparer.Ordinal);
        return fonts.Fonts
            .Where(font => !font.Italic && !System.IO.Path.GetFileName(font.Path).Contains('[') &&
                           font.Families.Any(family => wanted.Contains(FontNameParser.Normalize(family))))
            .GroupBy(font => (font.Family, font.Weight >= 600))
            .Select(group => new Entry(group.OrderBy(font => Math.Abs(font.Weight - (group.Key.Item2 ? 700 : 400))).First()))
            .ToArray();
    }

    private static double Score(Entry entry, IReadOnlyList<InkSample> samples, bool eastAsian)
    {
        if (entry.Painter is not { } painter)
            return -1;
        Func<Mask, Mask, double> compare = eastAsian ? CompareGlyphs : CompareWords;
        double[] scores = samples
            .Select(sample => painter.Paint(sample.Text) is { } drawn ? compare(drawn, sample.Ink) : -1)
            .Order().ToArray();
        // A few badly cut characters must not decide.
        double score = eastAsian ? scores[scores.Length / 2] : scores[0];
        return entry.IsHeavy ? score - HeavyPenalty : score;
    }

    /// <summary>Compares two single characters, each fitted into the same square.</summary>
    private static double CompareGlyphs(Mask a, Mask b) => Correlate(FitSquare(a), FitSquare(b));

    /// <summary>Compares two words at the same height and takes off for different proportions.</summary>
    private static double CompareWords(Mask drawn, Mask target)
    {
        double difference = Math.Abs(Math.Log((double)drawn.Width / drawn.Height * target.Height / target.Width));
        int width = Math.Max(8, (int)Math.Round((double)target.Width * WordHeight / target.Height));
        float[] Prepare(Mask mask) => Blur.Gaussian(Resampler.Resize(mask, width, WordHeight), width, WordHeight, 1.2);
        return Correlate(Prepare(drawn), Prepare(target)) - 0.8 * difference;
    }

    private static float[] FitSquare(Mask mask)
    {
        double scale = (double)GlyphSide / Math.Max(mask.Width, mask.Height);
        int width = Math.Max(1, (int)Math.Round(mask.Width * scale)), height = Math.Max(1, (int)Math.Round(mask.Height * scale));
        float[] small = Resampler.Resize(mask, width, height);
        const int side = GlyphSide + 2 * GlyphMargin;
        var square = new float[side * side];
        int left = (side - width) / 2, top = (side - height) / 2;
        for (int y = 0; y < height; y++)
            Array.Copy(small, y * width, square, (top + y) * side + left, width);
        return Blur.Gaussian(square, side, side, 2);
    }

    private static double Correlate(float[] a, float[] b)
    {
        double meanA = a.Average(), meanB = b.Average(), product = 0, squareA = 0, squareB = 0;
        for (int i = 0; i < a.Length; i++)
        {
            double x = a[i] - meanA, y = b[i] - meanB;
            product += x * y;
            squareA += x * x;
            squareB += y * y;
        }
        return product / Math.Max(Math.Sqrt(squareA * squareB), 1e-6);
    }
}
