using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>Blocks that follow each other without a jump to another place.</summary>
/// <param name="IsAside">Whether it stands in a narrow column beside the text, which goes on without it.</param>
internal sealed record ReadingRun(List<PageBlock> Blocks, bool IsAside);

/// <summary>Puts what is on a page in the order of reading.</summary>
internal static class ReadingOrder
{
    private const double SideColumn = 0.6;

    public static List<ReadingRun> Sort(PageLayout page)
    {
        var runs = new List<ReadingRun>();
        List<PageBlock> wide = page.Blocks.Where(block => block.Column == TextLine.AllColumns).OrderBy(block => block.Bounds.CenterY).ToList();
        List<PageBlock> narrow = page.Blocks.Where(block => block.Column != TextLine.AllColumns).ToList();
        (List<int> Text, List<int> Asides) columns = SortColumns(page);
        double top = double.MinValue;
        PageBlock? above = null;
        foreach (PageBlock block in wide)
        {
            runs.AddRange(ReadColumns(narrow, columns, top, block.Bounds.CenterY));
            // Lines across all columns that follow each other are one part.
            bool continues = above is not null && ReferenceEquals(runs[^1].Blocks[^1], above);
            if (continues) runs[^1].Blocks.Add(block);
            else runs.Add(new ReadingRun([block], false));
            above = block;
            top = block.Bounds.CenterY;
        }
        runs.AddRange(ReadColumns(narrow, columns, top, double.MaxValue));
        return runs;
    }

    /// <summary>What stands in the columns between two of the lines across them, one column after the other.</summary>
    private static IEnumerable<ReadingRun> ReadColumns(List<PageBlock> narrow, (List<int> Text, List<int> Asides) columns, double top, double bottom)
    {
        foreach (int column in (int[])[.. columns.Text, .. columns.Asides])
        {
            List<PageBlock> run = narrow.Where(block => block.Column == column && block.Bounds.CenterY >= top && block.Bounds.CenterY < bottom)
                .OrderBy(block => block is LineBlock line ? line.Line.Baseline - line.Line.Size : block.Bounds.Top).ToList();
            if (run.Count > 0) yield return new ReadingRun(run, columns.Asides.Contains(column));
        }
    }

    /// <summary>A narrow column beside the text, with notes on the paper for example, comes after it.</summary>
    private static (List<int> Text, List<int> Asides) SortColumns(PageLayout page)
    {
        List<int> columns = Enumerable.Range(0, page.Columns.Count).ToList();
        double[] widths = columns.Select(column => page.Blocks.Where(block => block.Column == column).Select(block => block.Bounds.Width).DefaultIfEmpty(0).Max()).ToArray();
        double widest = widths.Max();
        return (columns.FindAll(column => widths[column] >= SideColumn * widest), columns.FindAll(column => widths[column] < SideColumn * widest));
    }
}
