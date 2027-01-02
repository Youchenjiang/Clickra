using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;

/// <summary>Brings the large first letter of a text, which is several lines high, to the line that its word is in.</summary>
internal static class DropCapitals
{
    private const double LeastHeight = 1.9;
    private const double FarthestWord = 1.2;

    public static List<Glyph> Place(List<Glyph> glyphs)
    {
        if (glyphs.Count == 0) return glyphs;
        double usual = TextLine.Median(glyphs.Select(glyph => glyph.Size));
        return glyphs.ConvertAll(glyph => glyph.Size > LeastHeight * usual && char.IsLetter(glyph.Text[0]) && !glyph.IsLargeSign ? Place(glyph, glyphs) : glyph);
    }

    private static Glyph Place(Glyph capital, List<Glyph> glyphs)
    {
        bool isAlone = !glyphs.Exists(other => !ReferenceEquals(other, capital) && other.Size > capital.Size / LeastHeight && other.Ink.GapTo(capital.Ink) < capital.Size / 2);
        if (!isAlone) return capital;
        List<Glyph> beside = glyphs.FindAll(other => other.Size < capital.Size / LeastHeight && other.Left >= capital.Right - 1
            && other.Left - capital.Right < FarthestWord * other.Size && other.Ink.CenterY > capital.Ink.Top - 1 && other.Ink.CenterY < capital.Ink.Bottom + 1);
        if (beside.Count < 2) return capital;
        Glyph first = beside.MinBy(glyph => glyph.Baseline)!;
        double right = Math.Min(capital.Right, first.Left);
        return capital with { Baseline = first.Baseline, Size = first.Size, Right = first.Left, Ink = new Box(capital.Left, first.Ink.Top, right, first.Ink.Bottom), FollowsSpace = true, IsDropCapital = true };
    }
}
