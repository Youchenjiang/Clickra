using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;

/// <summary>The empty stretch between two columns of text.</summary>
internal sealed record Gutter(double Left, double Right)
{
    public double Width => Right - Left;
}

/// <summary>The columns of a page.</summary>
internal sealed class Columns(IReadOnlyList<Gutter> gutters, double pageWidth)
{
    private const double Tolerance = 2;

    public static Columns One(double pageWidth) => new([], pageWidth);

    public IReadOnlyList<Gutter> Gutters => gutters;
    public int Count => gutters.Count + 1;

    /// <summary>The column a stretch lies in, or <see cref="TextLine.AllColumns"/> when it reaches across a gutter.</summary>
    public int Find(double left, double right)
    {
        for (int i = 0; i < gutters.Count; i++)
        {
            if (left < gutters[i].Left - Tolerance && right > gutters[i].Right + Tolerance) return TextLine.AllColumns;
            if ((left + right) / 2 < (gutters[i].Left + gutters[i].Right) / 2) return i;
        }
        return gutters.Count;
    }

    /// <summary>From where to where a column can reach.</summary>
    public (double Left, double Right) Range(int column)
    {
        if (column == TextLine.AllColumns) return (0, pageWidth);
        double left = column == 0 ? 0 : gutters[column - 1].Right;
        double right = column == gutters.Count ? pageWidth : gutters[column].Left;
        return (left, right);
    }
}

/// <summary>A stretch of letters on one baseline without a wide gap.</summary>
internal sealed record TextStretch(double Left, double Right)
{
    public double Width => Right - Left;
}

/// <summary>Finds columns by the upright stripes of a page that hardly any line reaches into.</summary>
internal static class ColumnFinder
{
    private const double NarrowestGutter = 7;
    private const double OuterPart = 0.15;
    private const double MostCrossing = 0.2;
    private const double MostCrossingSide = 0.05;
    private const double MostInGutter = 0.03;
    private const double NarrowestColumn = 0.15;
    private const double LeastBeside = 0.3;
    private const double LeastBesideEmpty = 0.2;
    private const double LargestWordGap = 0.75;
    private const double WideLine = 0.6;
    private const double LeastNarrowText = 0.35;
    private const double FullLine = 0.7;
    private const int FewestFullLines = 6;
    private const int FewestBesideFigure = 20;
    private const double NarrowestText = 110;
    private const double LeastFullLines = 0.5;
    private const double LeastFullBesideFigure = 0.8;
    private const double LeastAtEdge = 0.1;
    private const int FewestLines = 8;

    public static List<TextStretch> FindStretches(PageObjects page)
    {
        var stretches = new List<TextStretch>();
        foreach (IGrouping<int, Glyph> row in page.Glyphs.Where(glyph => !glyph.IsLargeSign).GroupBy(glyph => (int)Math.Round(glyph.Baseline)))
        {
            List<Glyph> letters = row.OrderBy(glyph => glyph.Left).ToList();
            double left = letters[0].Left, right = letters[0].Right;
            foreach (Glyph letter in letters)
            {
                if (letter.Left - right > LargestWordGap * letter.Size)
                {
                    stretches.Add(new TextStretch(left, right));
                    left = letter.Left;
                }
                right = Math.Max(right, letter.Right);
            }
            stretches.Add(new TextStretch(left, right));
        }
        return stretches;
    }

    /// <summary>The gutters that these pages have in common.</summary>
    public static List<Gutter> FindGutters(List<TextStretch> all)
    {
        if (all.Count == 0) return [];
        // Lines across the whole page, such as the names of the authors, say nothing about the columns below them.
        double width = all.Max(stretch => stretch.Right) - all.Min(stretch => stretch.Left);
        List<TextStretch> stretches = all.FindAll(stretch => stretch.Width < WideLine * width);
        bool isNarrow = stretches.Sum(stretch => stretch.Width) >= LeastNarrowText * all.Sum(stretch => stretch.Width);
        List<Gutter> gutters = isNarrow ? FindGutters(stretches, MostCrossing) : [];
        if (gutters.Count > 0) return gutters;
        // Beside a narrow column with notes, the lines of the text are wide as well.
        gutters = FindGutters(all, MostCrossingSide);
        return gutters.Count == 1 && Math.Min(gutters[0].Left - all.Min(stretch => stretch.Left), all.Max(stretch => stretch.Right) - gutters[0].Right) > NarrowestColumn * width ? gutters : [];
    }

    private static List<Gutter> FindGutters(List<TextStretch> stretches, double mostCrossing)
    {
        var gutters = new List<Gutter>();
        int[] counts = CountLines(stretches);
        int most = counts.DefaultIfEmpty(0).Max();
        if (most < FewestLines) return gutters;
        int start = (int)(OuterPart * counts.Length), end = counts.Length - start;
        int limit = (int)Math.Ceiling(mostCrossing * most);
        int x = start;
        while (x < end)
        {
            int first = x++;
            if (counts[first] > limit) continue;
            while (x < end && counts[x] <= limit) x++;
            if (x - first >= NarrowestGutter && HasTextBeside(counts, first, x, most)) gutters.Add(Narrow(counts, first, x, most));
        }
        return gutters.Count > 0 && HasFullLines(gutters, stretches) ? gutters : [];
    }

    /// <summary>Where paragraphs or references begin farther out than their other lines, the gutter ends at those few lines.</summary>
    private static Gutter Narrow(int[] counts, int first, int end, int most)
    {
        int limit = counts.Skip(first).Take(end - first).Min() + (int)(MostInGutter * most);
        int left = first, right = first;
        int x = first;
        while (x < end)
        {
            int start = x;
            while (x < end && counts[x] <= limit) x++;
            if (x - start > right - left) (left, right) = (start, x);
            x++;
        }
        return right - left >= NarrowestGutter ? new Gutter(left, right) : new Gutter(first, end);
    }

    /// <summary>How many lines cover each point from left to right.</summary>
    private static int[] CountLines(List<TextStretch> stretches)
    {
        if (stretches.Count == 0) return [];
        var counts = new int[(int)Math.Ceiling(Math.Max(1, stretches.Max(stretch => stretch.Right))) + 1];
        foreach (TextStretch stretch in stretches)
        {
            for (int x = Math.Max(0, (int)stretch.Left); x < stretch.Right; x++) counts[x]++;
        }
        return counts;
    }

    private static bool HasTextBeside(int[] counts, int first, int end, int most)
    {
        int width = counts.Length / 8;
        double before = counts.Skip(Math.Max(0, first - width)).Take(Math.Min(width, first)).Average();
        double after = counts.Skip(end).Take(width).DefaultIfEmpty(0).Average();
        double least = (counts.Skip(first).Take(end - first).All(count => count == 0) ? LeastBesideEmpty : LeastBeside) * most;
        return before > least && after > least;
    }

    /// <summary>Whether each column is filled with text, or one is and a figure stands beside it.</summary>
    private static bool HasFullLines(List<Gutter> gutters, List<TextStretch> stretches)
    {
        List<int> columns = Enumerable.Range(0, gutters.Count + 1).ToList();
        return columns.TrueForAll(column => FullPart(gutters, column, stretches, FewestFullLines) >= LeastFullLines)
            || columns.Exists(column => FullPart(gutters, column, stretches, FewestBesideFigure) >= LeastFullBesideFigure);
    }

    /// <summary>Text fills its column. The cells of a table, which have gaps between them as well, mostly don't.</summary>
    private static double FullPart(List<Gutter> gutters, int column, List<TextStretch> stretches, int fewest)
    {
        double left = column == 0 ? 0 : gutters[column - 1].Right, right = column == gutters.Count ? stretches.Max(stretch => stretch.Right) : gutters[column].Left;
        List<TextStretch> inside = stretches.FindAll(stretch => stretch.Left > left - 2 && stretch.Right < right + 2);
        if (inside.Count == 0) return 0;
        // Many lines begin at the edge of the first column. A figure or a mark in the margin can stand farther out.
        if (column == 0) left = inside.GroupBy(stretch => (int)Math.Round(stretch.Left / 2)).Where(group => group.Count() >= LeastAtEdge * inside.Count)
            .Select(group => group.Min(stretch => stretch.Left)).DefaultIfEmpty(0).Min();
        if (right - left < NarrowestText) return 0;
        List<TextStretch> full = inside.FindAll(stretch => stretch.Width > FullLine * (right - left));
        return full.Count < fewest ? 0 : full.Sum(stretch => stretch.Width) / inside.Sum(stretch => stretch.Width);
    }

    /// <summary>The columns of every page. A page full of tables, figures or formulas takes those of the other pages.</summary>
    public static List<Columns> ForPages(List<List<TextStretch>> pages, List<double> widths)
    {
        // Columns and page numbers show only when the pages are compared.
        List<Gutter> usual = FindGutters(pages.SelectMany(page => page).ToList());
        List<List<Gutter>> own = pages.ConvertAll(FindGutters);
        var columns = new List<Columns>();
        for (int i = 0; i < pages.Count; i++)
        {
            List<Gutter> gutters = own[i];
            if (gutters.Count == 0) gutters = usual.Count > 0 ? Fit(usual, pages[i]) : TakeFromNeighbor(i, own, pages[i]);
            columns.Add(new Columns(gutters, widths[i]));
        }
        return columns;
    }

    private static List<Gutter> Fit(List<Gutter> usual, List<TextStretch> stretches)
    {
        bool fits = stretches.Count < FewestLines || usual.TrueForAll(gutter =>
            stretches.Count(stretch => stretch.Left < gutter.Left - 2 && stretch.Right > gutter.Right + 2) <= stretches.Count / 3);
        return fits ? usual : [];
    }

    /// <summary>Notes beside the text can end with a few lines on the next page, and formulas don't fill their column.</summary>
    private static List<Gutter> TakeFromNeighbor(int page, List<List<Gutter>> own, List<TextStretch> stretches)
    {
        foreach (int other in (int[])[page - 1, page + 1])
        {
            if (other >= 0 && other < own.Count && own[other].Count > 0 && own[other].TrueForAll(gutter => IsFree(gutter, stretches))
                && Enumerable.Range(0, own[other].Count + 1).Any(column => FullPart(own[other], column, stretches, FewestFullLines) >= LeastFullLines)) return own[other];
        }
        return [];
    }

    private static bool IsFree(Gutter gutter, List<TextStretch> stretches) =>
        stretches.Count(stretch => stretch.Right < gutter.Left + 2) > 1 && stretches.Count(stretch => stretch.Left > gutter.Right - 2) > 1
        && stretches.Count(stretch => stretch.Left < gutter.Left - 2 && stretch.Right > gutter.Right + 2) <= Math.Max(1, MostCrossingSide * stretches.Count);
}
