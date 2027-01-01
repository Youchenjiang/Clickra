using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;

/// <summary>Puts the letters of a page together to lines. Lines end at the gutter between columns and at wide gaps.</summary>
internal static class LineBuilder
{
    private const double SameBaseline = 0.12;
    private const double MostlySmall = 0.6;
    private const double WidestGap = 2.5;
    private const double MostOfGutter = 0.6;
    private const double NearLines = 1.8;
    private const double SameEdge = 1.5;
    private const double SmallestGap = 0.2;

    public static List<TextLine> Build(List<Glyph> letters, Columns columns)
    {
        List<Glyph> glyphs = DropCapitals.Place(letters);
        Dictionary<Glyph, Glyph> hosts = ScriptFinder.Find(glyphs);
        var rows = new Dictionary<Glyph, List<Glyph>>(ReferenceEqualityComparer.Instance);
        var lines = new List<List<Glyph>>();
        foreach (List<Glyph> row in GroupByBaseline(glyphs.Where(glyph => !hosts.ContainsKey(glyph) && !glyph.IsLargeSign)))
        {
            foreach (List<Glyph> part in SplitAtGaps(row, hosts, columns))
            {
                lines.Add(part);
                foreach (Glyph glyph in part) rows[glyph] = part;
            }
        }
        foreach ((Glyph small, Glyph host) in hosts)
        {
            if (rows.TryGetValue(host, out List<Glyph>? row)) row.Add(small);
        }
        // The root of some fonts hangs below its baseline, so it seems to be a line of its own above the one it belongs to.
        List<List<Glyph>> roots = lines.FindAll(line => line.TrueForAll(glyph => glyph is { Text: "√", IsFormula: true }));
        lines.RemoveAll(roots.Contains);
        AddLargeSigns([.. glyphs.Where(glyph => glyph.IsLargeSign), .. roots.SelectMany(line => line)], lines);

        lines.ForEach(ClearWrongScripts);
        List<TextLine> result = lines.ConvertAll(line => new TextLine(line));
        foreach (TextLine line in result) line.Column = columns.Find(line.Bounds.Left, line.Bounds.Right);
        SplitNeighbors(result, columns);
        result.Sort((first, second) => first.Baseline.CompareTo(second.Baseline));
        return result;
    }

    /// <summary>
    /// A sign at the end of a line can reach far into a narrow gutter, so that the line beside it seems to go on with it.
    /// A line that really runs across has no lines of the columns right above and below it.
    /// </summary>
    private static void SplitNeighbors(List<TextLine> lines, Columns columns)
    {
        foreach (TextLine line in lines.FindAll(line => line.Column == TextLine.AllColumns))
        {
            List<TextLine> near = lines.FindAll(other => !ReferenceEquals(other, line) && Math.Abs(other.Baseline - line.Baseline) < NearLines * line.Size
                && other.Bounds.SharedWidth(line.Bounds) > 0);
            if (near.Count == 0 || near.Exists(other => other.Column == TextLine.AllColumns)) continue;
            int start = line.Glyphs.FindIndex(glyph => columns.Gutters.Any(gutter => Math.Abs(glyph.Left - gutter.Right) < SameEdge));
            if (start <= 0 || line.Glyphs[start].Left - line.Glyphs[start - 1].Right < SmallestGap * line.Size) continue;
            lines.Remove(line);
            foreach (TextLine part in (TextLine[])[new(line.Glyphs.GetRange(0, start)), new(line.Glyphs.GetRange(start, line.Glyphs.Count - start))])
            {
                part.Column = columns.Find(part.Bounds.Left, part.Bounds.Right);
                lines.Add(part);
            }
        }
    }

    /// <summary>When nearly all letters of a line are small, the few larger ones are what differs, such as strokes between keywords.</summary>
    private static void ClearWrongScripts(List<Glyph> line)
    {
        int small = line.Count(glyph => glyph.Script != ScriptPosition.None);
        if (line.Count < 8 || small < MostlySmall * line.Count || line.Exists(glyph => glyph.IsFormula)) return;
        foreach (Glyph glyph in line) glyph.Script = ScriptPosition.None;
    }

    private static IEnumerable<List<Glyph>> GroupByBaseline(IEnumerable<Glyph> glyphs)
    {
        var row = new List<Glyph>();
        foreach (Glyph glyph in glyphs.OrderBy(glyph => glyph.Baseline))
        {
            if (row.Count > 0 && glyph.Baseline - row[^1].Baseline > Math.Max(0.6, SameBaseline * Math.Min(glyph.Size, row[^1].Size)))
            {
                yield return row;
                row = [];
            }
            row.Add(glyph);
        }
        if (row.Count > 0) yield return row;
    }

    private static IEnumerable<List<Glyph>> SplitAtGaps(List<Glyph> row, Dictionary<Glyph, Glyph> hosts, Columns columns)
    {
        // Raised and lowered letters fill the gap between the letters beside them.
        List<Glyph> filled = [.. row, .. hosts.Where(pair => row.Contains(pair.Value)).Select(pair => pair.Key)];
        filled.Sort((first, second) => first.Left.CompareTo(second.Left));
        var part = new List<Glyph>();
        double right = filled[0].Left, size = filled[0].Size;
        foreach (Glyph glyph in filled)
        {
            if (part.Count > 0 && IsBreak(right, glyph, size, columns))
            {
                yield return part;
                part = [];
            }
            if (!hosts.ContainsKey(glyph)) part.Add(glyph);
            (right, size) = (Math.Max(right, glyph.Right), glyph.Size);
        }
        if (part.Count > 0) yield return part;
    }

    private static bool IsBreak(double right, Glyph next, double size, Columns columns) =>
        next.Left - right > WidestGap * Math.Max(size, next.Size)
        || columns.Gutters.Any(gutter => Math.Min(next.Left, gutter.Right) - Math.Max(right, gutter.Left) > MostOfGutter * gutter.Width);

    /// <summary>A large bracket or root belongs to the line it stands in; its own baseline says nothing.</summary>
    private static void AddLargeSigns(IEnumerable<Glyph> signs, List<List<Glyph>> lines)
    {
        foreach (Glyph sign in signs)
        {
            List<Glyph>? nearest = null;
            double distance = 2 * sign.Size;
            foreach (List<Glyph> line in lines)
            {
                foreach (Glyph glyph in line)
                {
                    if (glyph.Bounds.SharedHeight(sign.Ink) <= 0 || glyph.Ink.GapTo(sign.Ink) >= distance) continue;
                    (nearest, distance) = (line, glyph.Ink.GapTo(sign.Ink));
                }
            }
            if (nearest is null) lines.Add([sign]);
            else nearest.Add(sign);
        }
    }
}
