using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;

/// <summary>Turns measured lines into the text lines a slide is written from.</summary>
internal sealed class ScannedTextAssembler(double pointsPerPixel)
{
    private const double JoinGap = 1.2;
    private const double SpaceGap = 0.5;

    /// <summary>Joins the pieces that stand on one line and lie close together.</summary>
    public List<TextLine> Assemble(
        IEnumerable<(ScannedLine Line, LineFonts Fonts)> lines, PointD direction, PointD offset)
    {
        var joined = new List<TextLine>();
        var ordered = lines.OrderBy(entry => entry.Line.X0).ToArray();
        foreach ((ScannedLine line, LineFonts lineFonts) in ordered)
        {
            List<TextCharacter> characters = line.Tokens
                .Where(token => !lineFonts.Logo.Contains(token))
                .SelectMany(token => ToCharacters(token, line, lineFonts, offset))
                .ToList();
            if (characters.Count == 0)
                continue;
            TextLine? before = joined.Find(candidate => Continues(candidate, characters[0]));
            if (before is null)
            {
                before = new TextLine(direction, 0);
                joined.Add(before);
            }
            else if (characters[0].Start - before.End > SpaceGap * before.Size)
            {
                before.Characters.Add(before.Characters[^1] with { Text = " ", Start = before.End, End = characters[0].Start });
            }
            before.Characters.AddRange(characters);
        }
        joined.ForEach(line => line.TrimSpaces());
        joined.RemoveAll(line => line.Characters.Count == 0);
        return joined.OrderBy(line => line.Baseline).ThenBy(line => line.Start).ToList();
    }

    /// <summary>
    /// Measuring gives every line a slightly different size and colour; lines of one text box get the same.
    /// </summary>
    public static void Even(TextBlock block)
    {
        TextCharacter[] all = block.Lines.SelectMany(line => line.Characters).ToArray();
        double size = Statistics.Median(all.Select(character => character.Size));
        InkColor color = all.GroupBy(character => character.Color).MaxBy(group => group.Count())!.Key;
        foreach (List<TextCharacter> characters in block.Lines.Select(line => line.Characters))
        {
            for (int i = 0; i < characters.Count; i++)
            {
                TextCharacter character = characters[i];
                characters[i] = character with
                {
                    Size = Math.Abs(character.Size - size) < 0.12 * size ? size : character.Size,
                    Color = LooksLike(character.Color, color) ? color : character.Color,
                };
            }
        }
    }

    private static bool LooksLike(InkColor a, InkColor b) =>
        Math.Abs(a.R - b.R) < 24 && Math.Abs(a.G - b.G) < 24 && Math.Abs(a.B - b.B) < 24;

    private static bool Continues(TextLine line, TextCharacter next)
    {
        double size = Math.Max(line.Size, next.Size), gap = next.Start - line.End;
        return Math.Abs(line.Baseline - next.Baseline) < 0.3 * size && Math.Abs(line.Size - next.Size) < 0.2 * line.Size &&
               gap < JoinGap * size && gap > -0.4 * size;
    }

    private IEnumerable<TextCharacter> ToCharacters(ScannedToken token, ScannedLine line, LineFonts lineFonts, PointD offset)
    {
        FontMatch? match = token.IsEastAsian ? lineFonts.EastAsian : lineFonts.Latin;
        string family = match?.Family ?? (token.IsEastAsian ? FontSubstitution.EastAsianFallback : FontSubstitution.LatinFallback);
        // Fonts such as Arial Black are heavy by themselves.
        var face = new FontFace(family, token.Bold == true && match?.IsHeavy != true, false);
        TextCharacter Place(string text, double x0, double x1, PixelColor color) => new(
            text,
            (x0 + offset.X) * pointsPerPixel,
            (x1 + offset.X) * pointsPerPixel,
            (token.Baseline + offset.Y) * pointsPerPixel,
            token.Size * pointsPerPixel,
            face,
            new InkColor(PictureCutter.ToByte(color.R), PictureCutter.ToByte(color.G), PictureCutter.ToByte(color.B)));

        PixelColor own = token.Color ?? line.Color;
        if (token.SpaceBefore)
            yield return Place(" ", token.X0 - 0.28 * token.Size, token.X0, own);
        if (token.Parts is null)
        {
            yield return Place(token.Text, token.X0, token.X1, own);
            yield break;
        }
        foreach (ColoredCharacter part in token.Parts)
            yield return Place(part.Text, part.X0, part.X1, part.Color);
    }
}
