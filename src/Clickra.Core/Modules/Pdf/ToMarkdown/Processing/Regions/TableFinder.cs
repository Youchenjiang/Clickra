using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Finds the area of a table from the lines drawn in it, or from rows with gaps when it has none.</summary>
internal sealed class TableFinder(PageObjects page, Columns columns, List<TextLine> lines, List<Caption> captions)
{
    private const double SameEnd = 4;
    private const double FarthestRule = 45;
    private const double Edge = 1.5;
    private const double LargestRowGap = 1.6;
    private const double SmallestTable = 80;
    private const int LongestPiece = 3;
    private const double ProseWidth = 0.6;
    private const int ProseLength = 40;
    private const int ProseLines = 3;
    private const int FewestRows = 2;
    private const int FewestRulesAlone = 3;

    private readonly List<Rule> _rules = JoinPieces(page.Rules);

    public Box? Find(Caption caption) =>
        FindRuled(caption, isBelow: true) ?? FindRuled(caption, isBelow: false) ?? FindRows(caption);

    /// <summary>Tables without a caption. They need more lines to be told from a frame around text.</summary>
    public List<Box> FindWithoutCaption(List<Box> used)
    {
        var tables = new List<Box>();
        foreach (Rule first in _rules)
        {
            if (used.Exists(area => area.Overlaps(first.Box.Grow(0, 1))) || tables.Exists(area => area.Overlaps(first.Box.Grow(0, 1)))) continue;
            List<Rule> same = [first];
            foreach (Rule rule in _rules.Where(rule => rule.Position > first.Position && HasSameEnds(rule, first)))
            {
                if (HoldsText(same[^1].Position, rule.Position, first.Start, first.End)) break;
                same.Add(rule);
            }
            int distinct = same.Select(rule => (int)Math.Round(rule.Position / 2)).Distinct().Count();
            if (distinct < FewestRulesAlone) continue;
            var area = new Box(first.Start, first.Position, first.End, same[^1].Position);
            if (area.Width > SmallestTable && !used.Exists(area.Overlaps) && !captions.Exists(caption => caption.Bounds.Overlaps(area))) tables.Add(area.Grow(Edge, Edge));
        }
        return tables;
    }

    private Box? FindRuled(Caption caption, bool isBelow)
    {
        double Distance(Rule rule) => isBelow ? rule.Position - caption.Bounds.Bottom : caption.Bounds.Top - rule.Position;
        List<Rule> side = _rules.FindAll(rule => Distance(rule) > -3 && rule.Box.SharedWidth(caption.Bounds) > 0 && rule.Length > 2 * caption.Lines[0].Size);
        if (!isBelow) side.Reverse();
        Rule? first = side.Find(rule => Distance(rule) < FarthestRule && !IsTextBetween(caption, rule, isBelow));
        if (first is null) return null;
        (double left, double right) = (first.Start, first.End);
        double limit = FindLimit(caption, isBelow, left, right);
        double end = first.Position;
        foreach (Rule rule in side)
        {
            bool isPast = isBelow ? rule.Position > limit : rule.Position < limit;
            if (isPast || HoldsText(end, rule.Position, left, right)) break;
            if (HasSameEnds(rule, first)) end = rule.Position;
        }
        double top = Math.Min(first.Position, end), bottom = Math.Max(first.Position, end);
        return bottom - top < 2 * caption.Lines[0].Size ? null : new Box(left, top, right, bottom).Grow(Edge, Edge);
    }

    /// <summary>A line further down the page can have the same ends, such as the one above its foot; then text lies between both.</summary>
    private bool HoldsText(double from, double to, double left, double right)
    {
        (double top, double bottom) = (Math.Min(from, to), Math.Max(from, to));
        int count = lines.Count(line => line.Bounds.Top > top && line.Bounds.Bottom < bottom + 1 && line.Bounds.Left > left - SameEnd && line.Bounds.Right < right + SameEnd
            && line.Bounds.Width > ProseWidth * (right - left) && line.Text.Length > ProseLength && !HasWideGap(line));
        return count >= ProseLines;
    }

    /// <summary>A line that was drawn in pieces, one for each column, becomes one.</summary>
    private static List<Rule> JoinPieces(List<Rule> rules)
    {
        var joined = new List<Rule>();
        foreach (Rule rule in rules.Where(rule => rule.IsHorizontal).OrderBy(rule => Math.Round(rule.Position)).ThenBy(rule => rule.Start))
        {
            Rule? last = joined.Count > 0 ? joined[^1] : null;
            if (last is not null && Math.Abs(last.Position - rule.Position) < 1 && rule.Start < last.End + SameEnd) joined[^1] = last with { Box = last.Box.Join(rule.Box) };
            else joined.Add(rule);
        }
        return joined.OrderBy(rule => rule.Position).ToList();
    }

    private static bool HasSameEnds(Rule rule, Rule other) => Math.Abs(rule.Start - other.Start) < SameEnd && Math.Abs(rule.End - other.End) < SameEnd;

    /// <summary>Lines of text that are not part of the caption and stand between it and the first line of the table.</summary>
    private bool IsTextBetween(Caption caption, Rule rule, bool isBelow) => lines.Exists(line =>
        !caption.Lines.Contains(line) && line.Bounds.SharedWidth(rule.Box) > 0
        && (isBelow
            ? line.Baseline > caption.Bounds.Bottom && line.Baseline < rule.Position
            : line.Baseline < caption.Bounds.Top && line.Baseline > rule.Position));

    private double FindLimit(Caption caption, bool isBelow, double left, double right)
    {
        double limit = isBelow ? page.Height : 0;
        foreach (Caption other in captions)
        {
            if (ReferenceEquals(other, caption) || other.Bounds.Left > right || other.Bounds.Right < left) continue;
            if (isBelow && other.Bounds.Top > caption.Bounds.Bottom) limit = Math.Min(limit, other.Bounds.Top);
            else if (!isBelow && other.Bounds.Bottom < caption.Bounds.Top) limit = Math.Max(limit, other.Bounds.Bottom);
        }
        return limit;
    }

    private Box? FindRows(Caption caption)
    {
        (double left, double right) = columns.Range(caption.Column);
        List<TextLine> below = lines.FindAll(line =>
            line.Bounds.Top >= caption.Bounds.Bottom - 1 && line.Bounds.Left >= left - 1 && line.Bounds.Right <= right + 1 && !caption.Lines.Contains(line));
        Box? area = null, waiting = null;
        double last = caption.Bounds.Bottom;
        int rows = 0;
        foreach (List<TextLine> row in GroupRows(below))
        {
            double gap = row.Min(line => line.Bounds.Top) - last;
            if (gap > LargestRowGap * row[0].Size || row.Exists(line => captions.Exists(other => other.Lines.Contains(line)))) break;
            Box box = Box.Around(row.Select(line => line.Bounds));
            if (row.Count < 2 && !HasWideGap(row[0]))
            {
                // A short piece can be part of a cell, such as one half of a fraction, when more rows follow.
                if (row[0].Text.Length > LongestPiece || waiting is not null) break;
                waiting = box;
                continue;
            }
            if (waiting is not null) box = box.Join(waiting);
            waiting = null;
            area = area?.Join(box) ?? box;
            last = box.Bottom;
            rows++;
        }
        return rows < FewestRows ? null : area!.Grow(Edge, 0);
    }

    private static bool HasWideGap(TextLine line)
    {
        for (int i = 1; i < line.Glyphs.Count; i++)
        {
            if (line.Glyphs[i].Left - line.Glyphs[i - 1].Right > 0.8 * line.Size) return true;
        }
        return false;
    }

    internal static List<List<TextLine>> GroupRows(IEnumerable<TextLine> lines)
    {
        var rows = new List<List<TextLine>>();
        foreach (TextLine line in lines.OrderBy(line => line.Baseline))
        {
            if (rows.Count > 0 && Math.Abs(line.Baseline - rows[^1][0].Baseline) < 0.35 * line.Size) rows[^1].Add(line);
            else rows.Add([line]);
        }
        foreach (List<TextLine> row in rows) row.Sort((first, second) => first.Bounds.Left.CompareTo(second.Bounds.Left));
        return rows;
    }
}
