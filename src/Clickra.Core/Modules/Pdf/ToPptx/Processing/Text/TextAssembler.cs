using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

/// <summary>Joins characters to lines, and lines to text boxes.</summary>
internal static class TextAssembler
{
    private const double SpaceGap = 0.18;

    public static List<TextLine> BuildLines(IEnumerable<GlyphItem> glyphs)
    {
        var lines = new List<TextLine>();
        TextLine? current = null;
        foreach (GlyphItem glyph in glyphs)
        {
            PointD direction = Snap(glyph.Direction);
            double start = glyph.Origin.Dot(direction), baseline = direction.Cross(glyph.Origin);
            var character = new TextCharacter(
                glyph.Text, start, start + glyph.Advance, baseline, glyph.Size, glyph.Font, glyph.Color);
            if (current is null || !Continues(current, character, direction))
            {
                current = new TextLine(direction, glyph.Sequence);
                lines.Add(current);
            }
            else if (Repeats(current, character))
            {
                continue;
            }
            current.Characters.Add(character);
        }
        foreach (TextLine line in lines)
        {
            line.TrimSpaces();
            line.AddMissingSpaces(SpaceGap);
        }
        lines.RemoveAll(line => line.Characters.Count == 0);
        return lines;
    }

    public static List<TextBlock> GroupBlocks(IReadOnlyList<TextLine> lines)
    {
        var blocks = new List<TextBlock>();
        foreach (TextLine line in lines)
        {
            (TextBlock Block, double Distance, TextAlignment Alignment)? best = null;
            foreach (TextBlock block in blocks)
            {
                if (FindAlignment(block, line, lines) is not { } alignment)
                    continue;
                double distance = line.Baseline - block.Lines[^1].Baseline;
                if (best is null || distance < best.Value.Distance)
                    best = (block, distance, alignment);
            }
            if (best is { } match)
            {
                match.Block.Lines.Add(line);
                match.Block.Alignment = match.Alignment;
            }
            else
            {
                blocks.Add(new TextBlock(line));
            }
        }
        return blocks;
    }

    /// <summary>Tiny rounding differences in the direction must not split a line.</summary>
    private static PointD Snap(PointD direction) =>
        new PointD(Math.Round(direction.X, 3), Math.Round(direction.Y, 3)).Unit();

    private static bool Continues(TextLine line, TextCharacter next, PointD direction)
    {
        TextCharacter last = line.Characters[^1];
        double size = Math.Max(next.Size, last.Size), gap = next.Start - last.End;
        bool follows = Math.Abs(next.Baseline - last.Baseline) < 0.35 * size && gap > -0.4 * next.Size && gap < 1.2 * size;
        return line.Direction == direction && (follows || Repeats(line, next));
    }

    /// <summary>Some files draw every character twice to make it look bold.</summary>
    private static bool Repeats(TextLine line, TextCharacter next)
    {
        TextCharacter last = line.Characters[^1];
        return last.Text == next.Text && !next.IsSpace && Math.Abs(next.Size - last.Size) < 0.01 * last.Size &&
               Math.Abs(next.Start - last.Start) < 0.08 * last.Size &&
               Math.Abs(next.Baseline - last.Baseline) < 0.08 * last.Size;
    }

    /// <summary>How the line lines up with the block, or null when it does not belong to it.</summary>
    private static TextAlignment? FindAlignment(TextBlock block, TextLine line, IReadOnlyList<TextLine> all)
    {
        TextLine last = block.Lines[^1], first = block.Lines[0];
        double size = Math.Max(last.Size, line.Size), distance = line.Baseline - last.Baseline;
        if (last.Direction != line.Direction || distance <= 0.8 * size || distance >= 1.9 * size ||
            Math.Abs(line.Size - last.Size) > 0.15 * size || HasLineBetween(last, line, all))
        {
            return null;
        }

        (TextAlignment Alignment, double Offset)[] offsets =
        [
            (TextAlignment.Left, Math.Abs(line.Start - first.Start)),
            (TextAlignment.Center, Math.Abs(line.Middle - first.Middle)),
            (TextAlignment.Right, Math.Abs(line.End - first.End)),
        ];
        // The second line decides; later ones have to keep to it. Left wins unless another side fits clearly better.
        var fitting = offsets
            .Where(entry => entry.Offset < 0.6 * size && (block.Lines.Count == 1 || entry.Alignment == block.Alignment))
            .OrderBy(entry => entry.Offset + (entry.Alignment == TextAlignment.Left ? 0 : 0.1 * size))
            .ToArray();
        return fitting.Length > 0 ? fitting[0].Alignment : null;
    }

    private static bool HasLineBetween(TextLine upper, TextLine lower, IReadOnlyList<TextLine> all)
    {
        double left = Math.Min(upper.Start, lower.Start), right = Math.Max(upper.End, lower.End);
        return all.Any(other =>
            other != upper && other != lower && other.Direction == lower.Direction &&
            other.Baseline > upper.Baseline && other.Baseline < lower.Baseline &&
            other.Start < right && other.End > left);
    }
}
