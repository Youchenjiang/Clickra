using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>
/// Measures size, baseline, colour and weight of recognized text in the picture, and marks its ink for erasing.
/// </summary>
internal sealed class LineAnalyzer(ColorImage image, Mask eraser, int dpi)
{
    private const double BoldLatin = 0.115;
    private const double BoldEastAsian = 0.095;

    /// <summary>The ink of one line box: how far each pixel is from the background, and which count as ink.</summary>
    private sealed record LineInk(PixelRect Box, float[] Distance, Mask Ink);

    public ScannedLine? Analyze(RecognizedLine recognized, RectD bounds)
    {
        var box = new PixelRect((int)bounds.X0, (int)bounds.Y0, (int)bounds.X1, (int)bounds.Y1).ClampTo(image.Width, image.Height);
        if (box.Width < 3 || box.Height < 3)
            return null;
        PixelRect surroundings = box.Grow(Math.Max(3, box.Height / 8)).ClampTo(image.Width, image.Height);
        PixelColor background = MedianAround(box, surroundings);

        float[] distance = Distances(box, background);
        float threshold = Math.Max(45, 0.4f * distance.Max());
        var ink = new LineInk(box, distance, Mask.From(box.Width, box.Height, i => distance[i] > threshold));
        if (ink.Ink.Count < 5)
            return null;
        MarkForErasing(ink, threshold);

        List<ScannedToken> tokens = SplitTokens(recognized, ink);
        foreach (ScannedToken token in tokens)
            Measure(token, ink);
        var line = new ScannedLine(tokens, background, threshold);
        return Harmonize(line) ? line : null;
    }

    private PixelColor MedianAround(PixelRect box, PixelRect surroundings)
    {
        var ring = new List<PixelColor>();
        for (int y = surroundings.Y0; y < surroundings.Y1; y++)
        {
            for (int x = surroundings.X0; x < surroundings.X1; x++)
            {
                if (y < box.Y0 || y >= box.Y1 || x < box.X0 || x >= box.X1)
                    ring.Add(image[x, y]);
            }
        }
        return ring.Count > 0 ? PixelColor.Median(ring) : image[box.X0, box.Y0];
    }

    private float[] Distances(PixelRect box, PixelColor background)
    {
        var distance = new float[box.Width * box.Height];
        for (int i = 0; i < distance.Length; i++)
            distance[i] = image[box.X0 + i % box.Width, box.Y0 + i / box.Width].DistanceTo(background);
        return distance;
    }

    /// <summary>Marks the letters with their soft edges and faint glow, so no trace of them stays behind.</summary>
    private void MarkForErasing(LineInk ink, float threshold)
    {
        int reach = Math.Max(Math.Max(3, (int)Math.Round(dpi / 60.0)), (int)(0.06 * ink.Box.Height));
        float faint = Math.Max(18, 0.2f * threshold);
        Mask near = Mask.From(ink.Box.Width, ink.Box.Height, i => ink.Distance[i] > faint).Dilate(2 * reach + 1);
        eraser.Add(near, ink.Box.X0, ink.Box.Y0);
    }

    /// <summary>Joins Latin letters to words and keeps Chinese characters single.</summary>
    private static List<ScannedToken> SplitTokens(RecognizedLine recognized, LineInk ink)
    {
        IReadOnlyList<RecognizedCharacter> characters = recognized.Characters;
        var tokens = new List<ScannedToken>();
        double[] borders = FindBorders(characters, ink);
        for (int i = 0; i < characters.Count;)
        {
            if (string.IsNullOrWhiteSpace(characters[i].Text))
            {
                i++;
                continue;
            }
            int end = i + 1;
            if (IsLatin(characters[i].Text))
            {
                while (end < characters.Count && IsLatin(characters[end].Text) && !string.IsNullOrWhiteSpace(characters[end].Text))
                    end++;
            }
            string text = string.Concat(characters.Take(i..end).Select(character => character.Text));
            bool spaceBefore = tokens.Count > 0 && string.IsNullOrWhiteSpace(characters[i - 1].Text);
            tokens.Add(new ScannedToken(CharacterFixer.Fix(text), borders[i], borders[end], spaceBefore));
            i = end;
        }
        return tokens;
    }

    private static bool IsLatin(string text) => text.All(c => c < 0x2E80);

    /// <summary>The borders between the characters in pixels, moved to the nearest gap in the ink.</summary>
    private static double[] FindBorders(IReadOnlyList<RecognizedCharacter> characters, LineInk ink)
    {
        int[] columnInk = Enumerable.Range(0, ink.Box.Width).Select(x => ColumnCount(ink.Ink, x)).ToArray();
        var borders = new double[characters.Count + 1];
        borders[0] = ink.Box.X0;
        borders[^1] = ink.Box.X1;
        for (int i = 1; i < characters.Count; i++)
        {
            double middle = (characters[i - 1].Position + characters[i].Position) / 2 * ink.Box.Width;
            int reach = (int)(0.3 * (characters[i].Position - characters[i - 1].Position) * ink.Box.Width);
            int best = Math.Clamp((int)middle, 0, ink.Box.Width - 1);
            for (int step = 1; step <= reach && columnInk[best] > 0; step++)
            {
                foreach (int x in new[] { (int)middle - step, (int)middle + step })
                {
                    if (x >= 0 && x < ink.Box.Width && columnInk[x] < columnInk[best])
                        best = x;
                }
            }
            borders[i] = ink.Box.X0 + best;
        }
        return borders;
    }

    private static int ColumnCount(Mask mask, int x) => Enumerable.Range(0, mask.Height).Count(y => mask[x, y]);

    private void Measure(ScannedToken token, LineInk ink)
    {
        PixelRect box = ink.Box;
        int from = Math.Clamp((int)token.X0 - box.X0, 0, box.Width), to = Math.Clamp((int)Math.Ceiling(token.X1) - box.X0, 0, box.Width);
        if (to <= from)
            return;
        Mask part = ink.Ink.Crop(new PixelRect(from, 0, to, box.Height));
        PixelRect bounds = part.Bounds();
        if (bounds.IsEmpty)
            return;

        token.X0 = box.X0 + from + bounds.X0;
        token.X1 = box.X0 + from + bounds.X1;
        if (TextMetrics.Measure(token.Text, box.Y0 + bounds.Y0, box.Y0 + bounds.Y1, bounds.Width) is { } metrics)
            (token.Size, token.Baseline) = metrics;

        var origin = new PixelRect(box.X0 + from, box.Y0, box.X0 + to, box.Y1);
        float DistanceAt(int x, int y) => ink.Distance[y * box.Width + from + x];
        token.Color = InkColorReader.StrongestColor(image, part, origin, DistanceAt);
        token.Parts = InkColorReader.SplitByColor(token.Text, image, part, origin, DistanceAt);
        token.Stroke = StrokeMeter.Measure(token, part);
    }

    /// <summary>Gives the tokens of a line a common size, baseline and weight. False when nothing can be measured.</summary>
    private static bool Harmonize(ScannedLine line)
    {
        List<ScannedToken> tokens = line.Tokens;
        ScannedToken[] measured = tokens.Where(token => token.HasSize && !token.IsPunctuation).ToArray();
        if (measured.Length == 0)
            return false;
        line.Size = Statistics.Median(measured.Select(token => token.Size));
        line.Baseline = Statistics.Median(measured.Select(token => token.Baseline));
        line.Color = PixelColor.Median(tokens.Select(token => token.Color).OfType<PixelColor>().ToArray());
        foreach (ScannedToken token in tokens)
        {
            // Only clearly different words keep their own size, such as a large logo beside small text.
            bool differs = token.HasSize && !token.IsPunctuation && Math.Abs(token.Size - line.Size) >= 0.25 * line.Size;
            if (!differs || token is { IsEastAsian: true } && token.Size < line.Size)
                (token.Size, token.Baseline) = (line.Size, line.Baseline);
            token.Color ??= line.Color;
            // The box around a character often takes in the comma after it.
            if (token.IsEastAsian && token.Text.Length == 1)
                token.X1 = Math.Min(token.X1, token.X0 + 1.02 * token.Size);
        }
        ChooseWeight(tokens);
        FindSpaces(line);
        return true;
    }

    private static void ChooseWeight(List<ScannedToken> tokens)
    {
        // Single Chinese characters differ too much, but the whole line is reliable.
        ScannedToken[] eastAsian = tokens.Where(token => token is { IsEastAsian: true, Stroke: not null }).ToArray();
        bool isBold = eastAsian.Length > 0 && Statistics.Median(eastAsian.Select(StrokeShare)) > BoldEastAsian;
        foreach (ScannedToken token in tokens.Where(token => token.IsEastAsian))
            token.Bold = isBold;

        ScannedToken[] latin = tokens.Where(token => token is { IsEastAsian: false, Stroke: not null }).ToArray();
        ScannedToken[] reliable = latin.Where(token => token.Text.Count(char.IsLetterOrDigit) >= 3).ToArray();
        foreach (ScannedToken token in reliable.Length > 0 || eastAsian.Length > 0 ? reliable : latin)
            token.Bold = StrokeShare(token) > BoldLatin;

        // Short words and signs follow the nearest word that could be measured.
        for (int i = 0; i < tokens.Count; i++)
        {
            tokens[i].Bold ??= Enumerable.Range(0, tokens.Count).Where(j => tokens[j].Bold is not null)
                .OrderBy(j => Math.Abs(i - j)).Select(j => tokens[j].Bold).FirstOrDefault() ?? false;
        }
    }

    private static double StrokeShare(ScannedToken token) => token.Stroke!.Value / token.Size;

    /// <summary>A clear gap between Chinese characters is a space that the recognition left out.</summary>
    private static void FindSpaces(ScannedLine line)
    {
        foreach ((ScannedToken last, ScannedToken next) in line.Tokens.Zip(line.Tokens.Skip(1)))
            next.SpaceBefore |= !last.IsPunctuation && !next.IsPunctuation && next.X0 - last.X1 > 0.4 * line.Size;
    }
}
