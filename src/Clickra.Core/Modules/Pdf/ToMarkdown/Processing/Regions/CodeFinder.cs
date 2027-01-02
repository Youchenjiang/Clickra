using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Finds algorithms and program code, by their captions and by their letters of one width.</summary>
internal sealed class CodeFinder(PageObjects page, Columns columns)
{
    private const double SameEnd = 4;
    private const double CaptionToRule = 14;
    private const double LineGap = 1.4;
    private const double MostlyFixed = 0.6;
    private const double NumberBesideFrame = 20;
    private const int FewestLines = 2;

    private readonly List<Rule> _rules = page.Rules.Where(rule => rule.IsHorizontal).OrderBy(rule => rule.Position).ToList();

    /// <summary>The lines of the algorithm or code that a caption belongs to.</summary>
    public List<TextLine> FindLines(Caption caption, List<TextLine> lines)
    {
        List<TextLine> others = lines.FindAll(line => !caption.Lines.Contains(line));
        if (FindFrame(caption) is { } frame) return others.FindAll(line => IsInFrame(line, frame, caption));
        List<TextLine> below = Collect(caption, others, isBelow: true);
        return below.Count >= FewestLines ? below : Collect(caption, others, isBelow: false);
    }

    /// <summary>Line numbers can stand beside the frame.</summary>
    private static bool IsInFrame(TextLine line, Box frame, Caption caption) =>
        line.Bounds.CenterY > frame.Top && line.Bounds.CenterY < frame.Bottom
        && (line.Column == caption.Column || frame.HoldsCenterOf(line.Bounds)) && line.Bounds.Right > frame.Left - NumberBesideFrame && line.Bounds.Left < frame.Right;

    /// <summary>The area between the line next to the caption and the next one that is as wide.</summary>
    private Box? FindFrame(Caption caption)
    {
        List<Rule> wide = _rules.FindAll(rule => rule.Box.SharedWidth(caption.Bounds) > 0 && rule.Length > 0.7 * caption.Bounds.Width);
        Rule? first = wide.Find(rule => rule.Position >= caption.Bounds.Bottom - 3 && rule.Position < caption.Bounds.Bottom + CaptionToRule);
        if (first is not null && wide.Find(rule => rule.Position > first.Position + caption.Lines[0].Size && HasSameEnds(rule, first)) is { } end)
            return new Box(first.Start, first.Position, first.End, end.Position);
        Rule? last = wide.FindLast(rule => rule.Position <= caption.Bounds.Top + 3 && rule.Position > caption.Bounds.Top - CaptionToRule);
        if (last is not null && wide.FindLast(rule => rule.Position < last.Position - caption.Lines[0].Size && HasSameEnds(rule, last)) is { } start)
            return new Box(last.Start, start.Position, last.End, last.Position);
        return null;
    }

    private static bool HasSameEnds(Rule rule, Rule other) => Math.Abs(rule.Start - other.Start) < SameEnd && Math.Abs(rule.End - other.End) < SameEnd;

    private List<TextLine> Collect(Caption caption, List<TextLine> lines, bool isBelow)
    {
        (double left, double right) = columns.Range(caption.Column);
        List<TextLine> side = lines.FindAll(line => line.Bounds.Left >= left - 1 && line.Bounds.Right <= right + 1
            && (isBelow ? line.Bounds.Top > caption.Bounds.Bottom - 2 : line.Bounds.Bottom < caption.Bounds.Top + 2));
        var found = new List<TextLine>();
        List<List<TextLine>> rows = TableFinder.GroupRows(side);
        if (!isBelow) rows.Reverse();
        double edge = isBelow ? caption.Bounds.Bottom : caption.Bounds.Top;
        foreach (List<TextLine> row in rows)
        {
            Box box = Box.Around(row.Select(line => line.Bounds));
            double gap = isBelow ? box.Top - edge : edge - box.Bottom;
            if (gap > LineGap * row[0].Size || !Belongs(caption, row, found)) break;
            found.AddRange(row);
            edge = isBelow ? box.Bottom : box.Top;
        }
        return found;
    }

    /// <summary>A listing holds only code; the lines of an algorithm are all equally large.</summary>
    private static bool Belongs(Caption caption, List<TextLine> row, List<TextLine> found)
    {
        if (caption.Kind == CaptionKind.Listing) return IsCode(row);
        return found.Count == 0 || Math.Abs(row[0].Size - found[0].Size) < 1.5;
    }

    /// <summary>Program code without a caption.</summary>
    public static List<List<TextLine>> FindWithoutCaption(List<TextLine> lines)
    {
        var blocks = new List<List<TextLine>>();
        foreach (IGrouping<int, TextLine> column in lines.GroupBy(line => line.Column))
        {
            var block = new List<TextLine>();
            int rowCount = 0;
            double last = 0;
            void Close()
            {
                if (rowCount >= FewestLines) blocks.Add(block);
                (block, rowCount) = ([], 0);
            }
            foreach (List<TextLine> row in TableFinder.GroupRows(column))
            {
                if (!IsCode(row) || rowCount > 0 && row[0].Baseline - last > 3 * row[0].Size) Close();
                if (!IsCode(row)) continue;
                block.AddRange(row);
                rowCount++;
                last = row[0].Baseline;
            }
            Close();
        }
        return blocks;
    }

    /// <summary>Most of its letters are equally wide. Line numbers beside them can be in another font.</summary>
    private static bool IsCode(List<TextLine> row)
    {
        int count = 0, same = 0;
        foreach (Glyph glyph in row.SelectMany(line => line.Glyphs))
        {
            if (WordSpacing.IsWide(glyph)) continue;
            count++;
            if (glyph.IsFixed) same++;
        }
        bool isShort = count <= 4 && same > 0;
        return isShort || same > MostlyFixed * count && count > 0;
    }
}
