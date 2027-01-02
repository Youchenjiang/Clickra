using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;
using UglyToad.PdfPig.Graphics.Colors;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>Finds the drawn lines and shapes of a page.</summary>
internal static class DrawingReader
{
    private const double ThickestRule = 2.5;
    private const double ShortestRule = 2.5;
    private const double Straight = 0.5;
    private const double White = 0.97;
    private const double WholePage = 0.9;

    public static (List<Rule> Rules, List<Box> Drawings) Read(Page page)
    {
        var rules = new List<Rule>();
        var drawings = new List<Box>();
        foreach (PdfPath path in page.Paths)
        {
            if (path.IsClipping || !IsVisible(path)) continue;
            foreach (PdfSubpath part in path)
            {
                if (part.GetBoundingRectangle() is not { } bounds) continue;
                Box box = PageGeometry.ToBox(bounds, page.Height);
                if (IsOutside(box, page) || IsBackground(box, page)) continue;
                drawings.Add(box);
                AddRules(part, path, box, page.Height, rules);
            }
        }
        return (rules, drawings);
    }

    private static bool IsVisible(PdfPath path) =>
        path.IsStroked && !IsWhite(path.StrokeColor) || path.IsFilled && !IsWhite(path.FillColor);

    public static bool IsWhite(IColor? color)
    {
        if (color is null or PatternColor) return false;
        (double red, double green, double blue) = color.ToRGBValues();
        return red > White && green > White && blue > White;
    }

    private static bool IsOutside(Box box, Page page) => box.Right < 0 || box.Left > page.Width || box.Bottom < 0 || box.Top > page.Height;

    private static bool IsBackground(Box box, Page page) => box.Width > WholePage * page.Width && box.Height > WholePage * page.Height;

    /// <summary>A line is drawn as a stroke or as a very thin filled shape.</summary>
    private static void AddRules(PdfSubpath part, PdfPath path, Box box, double pageHeight, List<Rule> rules)
    {
        if (box.Height <= ThickestRule && box.Width >= Math.Max(ShortestRule, 3 * box.Height))
            rules.Add(new Rule(true, box));
        else if (box.Width <= ThickestRule && box.Height >= Math.Max(ShortestRule, 3 * box.Width))
            rules.Add(new Rule(false, box));
        else if (path.IsStroked && !IsWhite(path.StrokeColor))
            AddEdges(part, pageHeight, rules);
    }

    /// <summary>The frame of a cell is drawn in one go and gives four lines.</summary>
    private static void AddEdges(PdfSubpath part, double pageHeight, List<Rule> rules)
    {
        PdfPoint? start = null, current = null;
        foreach (PdfSubpath.IPathCommand command in part.Commands)
        {
            switch (command)
            {
                case PdfSubpath.Move move:
                    start = current = move.Location;
                    break;
                case PdfSubpath.Line line:
                    AddEdge(line.From, line.To, pageHeight, rules);
                    current = line.To;
                    break;
                case PdfSubpath.Close when start is { } first && current is { } last:
                    AddEdge(last, first, pageHeight, rules);
                    break;
                default:
                    // Curves are not part of a table or a frame.
                    break;
            }
        }
    }

    private static void AddEdge(PdfPoint from, PdfPoint to, double pageHeight, List<Rule> rules)
    {
        var box = new Box(
            Math.Min(from.X, to.X), pageHeight - Math.Max(from.Y, to.Y), Math.Max(from.X, to.X), pageHeight - Math.Min(from.Y, to.Y));
        if (box.Height <= Straight && box.Width >= ShortestRule) rules.Add(new Rule(true, box));
        else if (box.Width <= Straight && box.Height >= ShortestRule) rules.Add(new Rule(false, box));
    }
}
