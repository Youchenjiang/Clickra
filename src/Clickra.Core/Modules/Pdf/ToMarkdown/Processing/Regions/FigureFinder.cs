using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>
/// Finds the area of a figure from its caption. It starts with the drawings next to the caption and takes in all that is
/// close, up to running text or another caption. Labels such as those of an axis come last.
/// </summary>
internal sealed class FigureFinder(PageObjects page, Columns columns, List<TextLine> lines, List<Caption> captions)
{
    private const double FirstRange = 45;
    private const double WiderRange = 60;
    private const double LargestGap = 24;
    private const double LabelBeside = 30;
    private const double LabelAbove = 12;
    private const double OutsideColumn = 8;
    private const double SmallestFigure = 30;
    private const double FlattestFigure = 14;
    private const double Margin = 3;
    private const int ProseLength = 30;

    private readonly List<Box> _drawn = [.. page.Drawings, .. page.Pictures.Select(picture => picture.Box)];

    private sealed record Zone(double Left, double Right)
    {
        public bool Holds(Box box) => box.Left >= Left - OutsideColumn && box.Right <= Right + OutsideColumn;
        public bool Touches(Box box) => box.Right > Left && box.Left < Right;
    }

    private sealed record Found(Box Box, Zone Zone, double Limit);

    public Box? Find(Caption caption) => Find(caption, isBelow: false) ?? Find(caption, isBelow: true);

    private Box? Find(Caption caption, bool isBelow)
    {
        Zone sides = FindSides(caption);
        (double left, double right) = columns.Range(caption.Column);
        var zone = new Zone(Math.Max(left, sides.Left), Math.Min(right, sides.Right));
        Found? found = Locate(caption, zone, isBelow);
        if (zone != sides && (found is null || _drawn.Exists(drawing => ReachesOut(drawing, found, caption, isBelow))))
            found = PickWider(caption, found, Locate(caption, sides, isBelow));
        if (found is null || found.Box.Width < SmallestFigure || found.Box.Height < FlattestFigure) return null;
        Box area = AddLabels(found, caption, isBelow);
        return area.Grow(Margin, Margin).Limit(isBelow
            ? new Box(0, caption.Bounds.Bottom, page.Width, page.Height)
            : new Box(0, 0, page.Width, caption.Bounds.Top));
    }

    /// <summary>Another caption beside this one marks where the next figure begins, and text beside it where the text runs around the figure.</summary>
    private Zone FindSides(Caption caption)
    {
        double left = 0, right = page.Width;
        IEnumerable<Box> text = lines.Where(line => line.Column == caption.Column && !caption.Lines.Contains(line) && IsProse(line)).Select(line => line.Bounds);
        foreach (Box other in captions.Where(other => !ReferenceEquals(other, caption)).Select(other => other.Bounds).Concat(text))
        {
            if (other.SharedHeight(caption.Bounds) <= 0) continue;
            if (other.Left >= caption.Bounds.Right - 2) right = Math.Min(right, (caption.Bounds.Right + other.Left) / 2);
            else if (other.Right <= caption.Bounds.Left + 2) left = Math.Max(left, (other.Right + caption.Bounds.Left) / 2);
        }
        return new Zone(left, right);
    }

    private Found? Locate(Caption caption, Zone zone, bool isBelow)
    {
        double limit = FindLimit(caption, zone, isBelow);
        bool IsBetween(Box box) => zone.Holds(box) && (isBelow
            ? box.Top >= caption.Bounds.Bottom - Margin && box.Bottom <= limit + 1
            : box.Top >= limit - 1 && box.Bottom <= caption.Bounds.Top + Margin);
        List<Box> parts = _drawn.FindAll(IsBetween);
        if (parts.Count == 0) return null;
        // Text inside the figure bridges the gap between its drawings.
        parts.AddRange(lines.Where(line => IsBetween(line.Bounds) && !IsProse(line) && IsInsideDrawing(line.Bounds)).Select(line => line.Bounds));
        Box? box = Grow(parts, part => isBelow ? part.Top - caption.Bounds.Bottom : caption.Bounds.Top - part.Bottom);
        return box is null ? null : new Found(box, zone, limit);
    }

    /// <summary>The nearest running text or caption; a figure does not reach past it.</summary>
    private double FindLimit(Caption caption, Zone zone, bool isBelow)
    {
        double limit = isBelow ? page.Height : 0;
        void Stop(Box box)
        {
            if (!zone.Touches(box)) return;
            if (isBelow && box.Top >= caption.Bounds.Bottom - 1) limit = Math.Min(limit, box.Top);
            else if (!isBelow && box.Bottom <= caption.Bounds.Top + 1) limit = Math.Max(limit, box.Bottom);
        }
        foreach (Box other in captions.Where(other => !ReferenceEquals(other, caption)).Select(other => other.Bounds)) Stop(other);
        foreach (Box text in lines.Where(line => IsProse(line) && !IsInsideDrawing(line.Bounds)).Select(line => line.Bounds)) Stop(text);
        return limit;
    }

    private static Box? Grow(List<Box> parts, Func<Box, double> distance)
    {
        List<Box> near = parts.FindAll(part => distance(part) <= FirstRange);
        if (near.Count == 0)
        {
            Box nearest = parts.MinBy(distance)!;
            if (distance(nearest) > WiderRange) return null;
            near = [nearest];
        }
        Box box = Box.Around(near);
        var rest = new List<Box>(parts);
        for (bool grows = true; grows;)
        {
            grows = false;
            for (int i = rest.Count - 1; i >= 0; i--)
            {
                if (box.GapTo(rest[i]) > LargestGap) continue;
                grows |= !box.Holds(rest[i]);
                box = box.Join(rest[i]);
                rest.RemoveAt(i);
            }
        }
        return box;
    }

    /// <summary>A drawing next to the one found goes on beyond the column.</summary>
    private static bool ReachesOut(Box drawing, Found found, Caption caption, bool isBelow)
    {
        if (found.Zone.Holds(drawing)) return false;
        bool isBeside = drawing.SharedHeight(found.Box) > 0 && found.Box.GapTo(drawing) <= LargestGap;
        bool isBetween = isBelow
            ? drawing.Top >= caption.Bounds.Bottom - Margin && drawing.Bottom <= found.Box.Top + 2
            : drawing.Top >= found.Box.Bottom - 2 && drawing.Bottom <= caption.Bounds.Top + Margin;
        return isBeside || isBetween && found.Zone.Touches(drawing);
    }

    private static Found? PickWider(Caption caption, Found? narrow, Found? wide)
    {
        if (wide is null) return narrow;
        bool fits = narrow is null ? wide.Box.SharedWidth(caption.Bounds) > 0 : wide.Box.Holds(narrow.Box, 2);
        return fits ? wide : narrow;
    }

    private Box AddLabels(Found found, Caption caption, bool isBelow)
    {
        Box area = found.Box;
        List<Box> labels = lines.Where(line => !IsProse(line) && !captions.Exists(other => other.Lines.Contains(line))).Select(line => line.Bounds).ToList();
        labels.AddRange(page.TurnedText);
        for (bool grows = true; grows;)
        {
            grows = false;
            foreach (Box label in labels)
            {
                if (!IsInRange(label, found, caption, isBelow) || !found.Zone.Holds(label) || area.Holds(label)) continue;
                if (-area.SharedWidth(label) > LabelBeside || -area.SharedHeight(label) > LabelAbove) continue;
                area = area.Join(label);
                grows = true;
            }
        }
        return area;
    }

    /// <summary>Whether something stands between the caption and the text on the other side of the figure.</summary>
    private static bool IsInRange(Box label, Found found, Caption caption, bool isBelow) => isBelow
        ? label.Top >= caption.Bounds.Bottom - 1 && label.Bottom <= found.Limit + 1
        : label.Top >= found.Limit - 1 && label.Bottom <= caption.Bounds.Top + 1;

    /// <summary>A line of a paragraph: long, and nearly as wide as its column.</summary>
    private bool IsProse(TextLine line)
    {
        bool hasWords = line.Text.Contains(' ', StringComparison.Ordinal) || line.Text.Any(WordSpacing.IsWide);
        if (line.Text.Length < ProseLength || !hasWords) return false;
        return lines.Exists(other => !ReferenceEquals(other, line) && Math.Abs(other.Size - line.Size) < 0.3 && other.Text.Length >= ProseLength
            && Math.Abs(other.Bounds.Left - line.Bounds.Left) < 2 && Math.Abs(other.Baseline - line.Baseline) < 2 * line.Size);
    }

    private bool IsInsideDrawing(Box text) =>
        _drawn.Exists(drawing => drawing.Width > 2 && drawing.Height > 2 && drawing.Overlaps(text))
        || _drawn.Exists(drawing => IsNear(drawing, text, text.Top - drawing.Bottom)) && _drawn.Exists(drawing => IsNear(drawing, text, drawing.Top - text.Bottom));

    private static bool IsNear(Box drawing, Box text, double gap) =>
        gap is > -Margin and < LargestGap && drawing.SharedWidth(text) > text.Width / 2;
}
