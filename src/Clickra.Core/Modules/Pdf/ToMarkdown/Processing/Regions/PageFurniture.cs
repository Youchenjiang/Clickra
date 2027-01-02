using System.Globalization;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Finds what stands at the edge of every page: page numbers, the name of the journal and the like.</summary>
internal static class PageFurniture
{
    private const double EdgeOfPage = 0.1;
    private const double OuterPart = 0.25;
    private const double SamePlace = 4;
    private const int FewestRepeats = 3;
    private const int LongestNumber = 30;
    private const int ShortestCode = 8;

    private static readonly Regex Digits = new(@"\d+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex PageNumber = new(
        @"^(?:page\s*|第\s*|p\.\s*)?[-–—]?\s*(?:\d{1,4}|[ivxl]{1,6})\s*[-–—]?(?:\s*(?:of|/)\s*\d{1,4})?(?:\s*頁|\s*页)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private static readonly Regex Stamp = new(
        @"^arXiv:\d|^Authorized licensed use|^Downloaded (?:from|on)|personal use is permitted", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private sealed record EdgeLine(int Page, TextLine Line, string Text, double Distance, bool IsNear);

    /// <summary>Takes these lines out of every page.</summary>
    public static void Remove(IReadOnlyList<List<TextLine>> pages, IReadOnlyList<double> heights)
    {
        var edges = new List<EdgeLine>();
        for (int i = 0; i < pages.Count; i++) AddEdgeLines(i, pages[i], heights[i], edges);
        for (int i = 0; i < pages.Count; i++)
        {
            int page = i;
            pages[i].RemoveAll(line => IsFurniture(line, page, pages[page], edges));
            HashSet<string> hidden = [.. pages[i].Where(IsPlaceholder).GroupBy(line => line.Text).Where(group => group.Count() >= FewestRepeats).Select(group => group.Key)];
            pages[i].RemoveAll(line => IsPlaceholder(line) && hidden.Contains(line.Text));
        }
    }

    private static void AddEdgeLines(int page, List<TextLine> lines, double height, List<EdgeLine> edges)
    {
        foreach (TextLine line in lines)
        {
            bool isNear = line.Bounds.Bottom < EdgeOfPage * height || line.Bounds.Top > (1 - EdgeOfPage) * height;
            // Wide margins move the running heads inwards. Then they are the lines that nothing stands beyond.
            bool isOuter = line.Bounds.Bottom < OuterPart * height && !lines.Exists(other => other.Bounds.Bottom < line.Bounds.Top)
                || line.Bounds.Top > (1 - OuterPart) * height && !lines.Exists(other => other.Bounds.Top > line.Bounds.Bottom);
            if (!isNear && !isOuter) continue;
            double distance = line.Baseline < height / 2 ? line.Baseline : line.Baseline - height;
            edges.Add(new EdgeLine(page, line, Digits.Replace(line.Text, "#"), distance, isNear));
        }
    }

    /// <summary>Publishers keep the place of a badge with the same white code over and over, which nobody sees.</summary>
    private static bool IsPlaceholder(TextLine line) =>
        line.Text.Length >= ShortestCode && !line.Text.Contains(' ', StringComparison.Ordinal) && line.Glyphs.TrueForAll(glyph => glyph.IsWhite);

    /// <summary>Takes out the logo and the lines at the edges of every page, which would otherwise count as part of a figure next to them.</summary>
    public static void RemoveDrawings(IReadOnlyList<PageObjects> pages)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (PageObjects page in pages)
        {
            foreach (string place in page.Drawings.Concat(page.Pictures.Select(picture => picture.Box)).Where(box => IsAtEdge(box, page)).Select(ReadPlace).Distinct())
                counts[place] = counts.GetValueOrDefault(place) + 1;
        }
        bool IsRepeated(Box box, PageObjects page) => IsAtEdge(box, page) && counts.GetValueOrDefault(ReadPlace(box)) >= FewestRepeats;
        foreach (PageObjects page in pages)
        {
            page.Drawings.RemoveAll(box => IsRepeated(box, page));
            page.Pictures.RemoveAll(picture => IsRepeated(picture.Box, page));
            page.Rules.RemoveAll(rule => IsRepeated(rule.Box, page));
        }
    }

    private static bool IsAtEdge(Box box, PageObjects page) => box.Bottom < EdgeOfPage * page.Height || box.Top > (1 - EdgeOfPage) * page.Height;

    private static string ReadPlace(Box box) => string.Create(CultureInfo.InvariantCulture, $"{box.Left:F0} {box.Top:F0} {box.Right:F0} {box.Bottom:F0}");

    private static bool IsFurniture(TextLine line, int page, List<TextLine> lines, List<EdgeLine> edges)
    {
        if (Stamp.IsMatch(line.Text)) return true;
        EdgeLine? edge = edges.Find(other => ReferenceEquals(other.Line, line));
        if (edge is null || CaptionFinder.IsStart(line.Text)) return false;
        if (edge.IsNear && line.Text.Length <= LongestNumber && PageNumber.IsMatch(line.Text) && IsOutermost(line, lines)) return true;
        int repeats = 0;
        foreach (EdgeLine other in edges)
        {
            // Left and right pages often have different ones, so the page before or after the next one counts as well.
            bool isSame = other.Page != page && Math.Abs(other.Page - page) <= 4 && other.Text == edge.Text && Math.Abs(other.Distance - edge.Distance) < SamePlace;
            if (isSame) repeats++;
        }
        return repeats >= (edge.IsNear ? 1 : FewestRepeats - 1) && (edge.Text != "#" || IsOutermost(line, lines));
    }

    /// <summary>A number at the edge can also be the last row of a table; then something else stands beside it or beyond it.</summary>
    private static bool IsOutermost(TextLine line, List<TextLine> lines) =>
        !lines.Exists(other => !ReferenceEquals(other, line) && other.Bounds.Top > line.Bounds.Top + 1 && other.Text.Length > LongestNumber)
        || !lines.Exists(other => !ReferenceEquals(other, line) && other.Bounds.Bottom < line.Bounds.Bottom - 1);
}
