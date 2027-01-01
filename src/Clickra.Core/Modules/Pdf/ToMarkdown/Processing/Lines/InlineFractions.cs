using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;

/// <summary>Brings both halves of a fraction in running text into the line that it stands in.</summary>
internal static class InlineFractions
{
    private const double LongestLine = 140;
    private const double AxisHeight = 0.25;
    private const double Tolerance = 0.12;
    private const double FarthestHalf = 1.1;

    public static List<TextLine> Join(List<TextLine> lines, List<Rule> rules)
    {
        foreach (Rule rule in rules.Where(rule => rule.IsHorizontal && rule.Length < LongestLine))
        {
            if (FindHost(rule, lines) is not { } host) continue;
            List<Glyph> halves = lines.Where(line => line.Bounds.SharedWidth(rule.Box) > 0).SelectMany(line => line.Glyphs).Where(glyph => IsHalf(glyph, rule, host.Size)).ToList();
            if (!halves.Exists(glyph => glyph.Ink.CenterY < rule.Position) || !halves.Exists(glyph => glyph.Ink.CenterY > rule.Position)) continue;
            foreach (Glyph glyph in halves) glyph.IsInFraction = true;
            lines = lines.ConvertAll(line => ReferenceEquals(line, host) ? line : Without(line, halves)).OfType<TextLine>().ToList();
            int index = lines.IndexOf(host);
            lines[index] = new TextLine([.. host.Glyphs.Except(halves), .. halves]) { Column = host.Column, Rules = [.. host.Rules, rule] };
        }
        return lines;
    }

    /// <summary>The line of a fraction stands as high as a minus sign, right beside the text.</summary>
    private static TextLine? FindHost(Rule rule, List<TextLine> lines) => lines.Find(line =>
        Math.Abs(line.Baseline - AxisHeight * line.Size - rule.Position) < Tolerance * line.Size
        && line.Glyphs.Exists(glyph => glyph.Script == ScriptPosition.None && !glyph.IsInFraction && Math.Abs(glyph.Baseline - line.Baseline) < 1 && glyph.Ink.SharedWidth(rule.Box) is > -12 and < 1)
        && !line.Glyphs.Exists(glyph => glyph.Script == ScriptPosition.None && Math.Abs(glyph.Baseline - line.Baseline) < 1 && glyph.Ink.SharedWidth(rule.Box) > 1));

    private static bool IsHalf(Glyph glyph, Rule rule, double size) =>
        glyph.Ink.CenterX > rule.Start - 1 && glyph.Ink.CenterX < rule.End + 1 && Math.Abs(glyph.Ink.CenterY - rule.Position) < FarthestHalf * size;

    private static TextLine? Without(TextLine line, List<Glyph> glyphs)
    {
        if (!line.Glyphs.Exists(glyphs.Contains)) return line;
        List<Glyph> rest = line.Glyphs.FindAll(glyph => !glyphs.Contains(glyph));
        return rest.Count == 0 ? null : new TextLine(rest) { Column = line.Column, Rules = line.Rules };
    }
}
