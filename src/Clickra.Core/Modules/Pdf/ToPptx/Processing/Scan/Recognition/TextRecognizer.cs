using Clickra.Core.Modules.Pdf.ToPptx.Infrastructure;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;

/// <summary>Reads the text inside regions of a picture, with the recognition model of PP-OCR.</summary>
internal sealed class TextRecognizer
{
    private const int LineHeight = 48;
    private const int SmallestWidth = 320;
    private const int LongestBatch = 6;
    private const int WidestBatch = 6000;
    private const double TallShape = 1.5;
    private const string DictionaryKey = "character";

    private sealed record Candidate(int Region, TextTurn Turn, ColorImage Line);

    private readonly OnnxModel _model;
    private readonly string[] _characters;

    public TextRecognizer(OnnxModel model)
    {
        _model = model;
        string dictionary = model.ReadMetadata(DictionaryKey)
                            ?? throw new InvalidDataException("The text recognition model has no character list.");
        // The model counts "nothing" as 0 and the space after the last character.
        _characters = ["", .. dictionary.Split('\n').Select(line => line.TrimEnd('\r')), " "];
    }

    /// <summary>Reads every region; the result has the same order.</summary>
    public IReadOnlyList<RecognizedLine> Read(
        ColorImage image, IReadOnlyList<TextRegion> regions, CancellationToken cancellationToken)
    {
        Candidate[] candidates = regions.SelectMany((region, index) => Cut(image, region, index))
            .OrderBy(candidate => candidate.Line.Width)
            .ToArray();
        var best = new RecognizedLine?[regions.Count];
        for (int start = 0; start < candidates.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = BatchSize(candidates, start);
            RecognizedLine[] lines = ReadBatch(candidates.AsSpan(start, count), regions);
            for (int i = 0; i < count; i++)
            {
                int region = candidates[start + i].Region;
                if (best[region] is not { } known || lines[i].Score > known.Score)
                    best[region] = lines[i];
            }
            start += count;
        }
        return best.OfType<RecognizedLine>().ToArray();
    }

    /// <summary>A tall region can hold text turned to either side, or a single narrow character.</summary>
    private static IEnumerable<Candidate> Cut(ColorImage image, TextRegion region, int index)
    {
        double shape = region.Height / region.Width;
        if (shape < 2 * TallShape)
            yield return new Candidate(index, TextTurn.Upright, CutLine(image, region, TextTurn.Upright));
        if (shape < TallShape)
            yield break;
        yield return new Candidate(index, TextTurn.ReadsUp, CutLine(image, region, TextTurn.ReadsUp));
        yield return new Candidate(index, TextTurn.ReadsDown, CutLine(image, region, TextTurn.ReadsDown));
    }

    private static ColorImage CutLine(ColorImage image, TextRegion region, TextTurn turn)
    {
        // The corners go around clockwise; the text starts at another one when it is turned.
        PointD[] corners = [region.TopLeft, region.TopRight, region.BottomRight, region.BottomLeft];
        int first = turn switch
        {
            TextTurn.ReadsUp => 3,
            TextTurn.ReadsDown => 1,
            _ => 0,
        };
        var turned = new TextRegion(corners[first], corners[(first + 1) % 4], corners[(first + 2) % 4], corners[(first + 3) % 4]);
        var line = new ColorImage(Math.Max((int)turned.Width, 1), Math.Max((int)turned.Height, 1));
        for (int y = 0; y < line.Height; y++)
        {
            for (int x = 0; x < line.Width; x++)
                line[x, y] = Sample(image, turned.At((x + 0.5) / line.Width, (y + 0.5) / line.Height));
        }
        int width = Math.Max((int)Math.Ceiling((double)LineHeight * line.Width / line.Height), 1);
        return Resampler.Resize(line, width, LineHeight);
    }

    private static PixelColor Sample(ColorImage image, PointD at)
    {
        double x = Math.Clamp(at.X - 0.5, 0, image.Width - 1), y = Math.Clamp(at.Y - 0.5, 0, image.Height - 1);
        int left = (int)x, top = (int)y, right = Math.Min(left + 1, image.Width - 1), bottom = Math.Min(top + 1, image.Height - 1);
        float across = (float)(x - left), down = (float)(y - top);
        static PixelColor Mix(PixelColor a, PixelColor b, float share) =>
            new(a.R + (b.R - a.R) * share, a.G + (b.G - a.G) * share, a.B + (b.B - a.B) * share);
        return Mix(
            Mix(image[left, top], image[right, top], across), Mix(image[left, bottom], image[right, bottom], across), down);
    }

    private static int BatchSize(Candidate[] candidates, int start)
    {
        int count = 1;
        while (count < LongestBatch && start + count < candidates.Length &&
               candidates[start + count].Line.Width * (count + 1) <= WidestBatch)
        {
            count++;
        }
        return count;
    }

    private RecognizedLine[] ReadBatch(ReadOnlySpan<Candidate> batch, IReadOnlyList<TextRegion> regions)
    {
        int width = SmallestWidth;
        foreach (Candidate candidate in batch)
            width = Math.Max(width, candidate.Line.Width);
        int size = 3 * width * LineHeight;
        var input = new float[batch.Length * size];
        for (int i = 0; i < batch.Length; i++)
            ModelInput.Fill(input.AsSpan(i * size, size), batch[i].Line, width);

        Candidate[] candidates = batch.ToArray();
        return _model.Run(input, [batch.Length, 3, LineHeight, width], (values, shape) =>
        {
            int steps = (int)shape[1], classes = (int)shape[2];
            var lines = new RecognizedLine[candidates.Length];
            for (int i = 0; i < lines.Length; i++)
            {
                double stepWidth = (double)width / steps / candidates[i].Line.Width;
                (List<RecognizedCharacter> characters, double score) =
                    Decode(values.Slice(i * steps * classes, steps * classes), classes, stepWidth);
                lines[i] = new RecognizedLine(regions[candidates[i].Region], candidates[i].Turn, characters, score);
            }
            return lines;
        });
    }

    /// <summary>
    /// The model gives the likeliest character for every narrow step along the line. Repeats and empty steps drop out.
    /// </summary>
    private (List<RecognizedCharacter> Characters, double Score) Decode(ReadOnlySpan<float> values, int classes, double stepWidth)
    {
        var characters = new List<RecognizedCharacter>();
        double total = 0;
        int previous = 0;
        for (int step = 0; step * classes < values.Length; step++)
        {
            ReadOnlySpan<float> row = values.Slice(step * classes, classes);
            int likeliest = IndexOfHighest(row);
            if (likeliest != 0 && likeliest != previous && likeliest < _characters.Length)
            {
                characters.Add(new RecognizedCharacter(_characters[likeliest], Math.Min((step + 0.5) * stepWidth, 1)));
                total += row[likeliest];
            }
            previous = likeliest;
        }
        return (characters, characters.Count == 0 ? 0 : total / characters.Count);
    }

    private static int IndexOfHighest(ReadOnlySpan<float> values)
    {
        int highest = 0;
        for (int i = 1; i < values.Length; i++)
        {
            if (values[i] > values[highest])
                highest = i;
        }
        return highest;
    }
}
