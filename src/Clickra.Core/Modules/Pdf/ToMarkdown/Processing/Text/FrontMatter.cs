using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>The title of a paper and the names below it. They are centered or stand side by side, so they have an order of their own.</summary>
/// <param name="Title">The lines of the title; none when the document has no title that stands out.</param>
/// <param name="Groups">Lines that stand together, such as the name and address of one author.</param>
internal sealed record FrontMatter(List<TextLine> Title, List<List<TextLine>> Groups)
{
    private const double TitleSize = 1.25;
    private const double LowestTitle = 0.55;
    private const double GroupGap = 0.9;
    private const int ProseLines = 3;
    private const int ProseLength = 30;

    private static readonly Regex TextStart = new(
        @"^(?:abstract|summary|摘\s*要|中文摘要|(?:1|I)?\.?\s*introduction|1\.?\s*(?:緒論|前言|引言)|keywords|highlights)\b?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Takes these lines out of the blocks of the first page.</summary>
    public static FrontMatter? Take(PageLayout page, double bodySize)
    {
        List<TextLine> lines = page.Blocks.OfType<LineBlock>().Select(block => block.Line).OrderBy(line => line.Baseline).ToList();
        List<TextLine> title = FindTitle(lines, page.Objects.Height, bodySize);
        if (title.Count == 0) return null;
        double titleEnd = title[^1].Bounds.Bottom, textStart = FindTextStart(lines, titleEnd, bodySize);
        List<TextLine> names = lines.FindAll(line => line.Bounds.Top >= titleEnd - 1 && line.Bounds.Bottom <= textStart + 1 && !title.Contains(line));
        page.Blocks.RemoveAll(block => block is LineBlock line && (title.Contains(line.Line) || names.Contains(line.Line)));
        return new FrontMatter(title, Group(names));
    }

    private static List<TextLine> FindTitle(List<TextLine> lines, double height, double bodySize)
    {
        List<TextLine> top = lines.FindAll(line => line.Bounds.Top < LowestTitle * height && line.Text.Length > 3 && line.Text.Any(char.IsLetter));
        if (top.Count == 0) return [];
        double size = top.Max(line => line.Size);
        if (size < TitleSize * bodySize) return [];
        int first = top.FindIndex(line => line.Size > 0.97 * size);
        var title = new List<TextLine> { top[first] };
        foreach (TextLine line in top.Skip(first + 1))
        {
            if (Math.Abs(line.Size - size) > 0.05 * size || line.Bounds.Top - title[^1].Bounds.Bottom > size) break;
            title.Add(line);
        }
        return title;
    }

    private static double FindTextStart(List<TextLine> lines, double titleEnd, double bodySize)
    {
        List<TextLine> below = lines.FindAll(line => line.Bounds.Top >= titleEnd - 1);
        double start = below.Where(line => TextStart.IsMatch(line.Text)).Select(line => line.Bounds.Top).DefaultIfEmpty(double.MaxValue).Min();
        foreach (TextLine line in below)
        {
            if (line.Bounds.Top >= start) break;
            if (line.Text.Length < ProseLength || line.Size < 0.85 * bodySize || line.Size > 1.1 * bodySize) continue;
            // Several lines that begin at the same place and are as wide are running text.
            List<TextLine> same = below.FindAll(other => Math.Abs(other.Bounds.Left - line.Bounds.Left) < 1 && Math.Abs(other.Size - line.Size) < 0.3
                && other.Baseline >= line.Baseline && other.Baseline < line.Baseline + ProseLines * 1.6 * line.Size);
            if (same.Count >= ProseLines && same.Take(ProseLines - 1).All(other => Math.Abs(other.Bounds.Right - line.Bounds.Right) < 3 * line.Size && other.Text.Length >= ProseLength)) return line.Bounds.Top;
        }
        return start < double.MaxValue ? start : titleEnd;
    }

    private static List<List<TextLine>> Group(List<TextLine> lines)
    {
        var groups = new List<List<TextLine>>();
        foreach (TextLine line in lines)
        {
            List<TextLine>? group = groups.Find(other => Belongs(line, other));
            if (group is null) groups.Add([line]);
            else group.Add(line);
        }
        return groups.OrderBy(group => Math.Round(group[0].Baseline / 4)).ThenBy(group => group[0].Bounds.Left).ToList();
    }

    private static bool Belongs(TextLine line, List<TextLine> group)
    {
        Box last = group[^1].Bounds;
        bool isAligned = Math.Abs(last.CenterX - line.Bounds.CenterX) < 3 || Math.Abs(last.Left - line.Bounds.Left) < 3;
        return isAligned && line.Baseline > group[^1].Baseline + 1 && line.Bounds.Top - last.Bottom < GroupGap * line.Size;
    }
}
