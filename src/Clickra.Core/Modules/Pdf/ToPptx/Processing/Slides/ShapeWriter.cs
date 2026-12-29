using System.Xml.Linq;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Writes drawn paths as PowerPoint shapes and lines.</summary>
internal static class ShapeWriter
{
    private const double MinArea = 0.05;
    private const int MaxSeparateLines = 40;

    private readonly record struct ShapeForm(BasicShape? Basic, IReadOnlyList<OutlinePath> Outlines, RectD Bounds);

    public static void Write(SlideBuilder slide, PathItem path, RectD page)
    {
        if (path.Fill is not null && FindForm(path, page) is { } form)
        {
            if (slide is { IsEmpty: true, IsPageSized: true } && IsPageBackground(path, form, page))
                slide.SetBackground(path.Fill.Value.Color);
            else
                AddShape(slide, form, path.Fill, path.Stroke);
        }
        else if (path.Stroke is not null)
        {
            WriteStroke(slide, path);
        }
    }

    /// <summary>Adds a free form that was traced from a picture.</summary>
    public static void WriteTraced(SlideBuilder slide, IReadOnlyList<OutlinePath> outlines, BasicShape? basic, InkColor color)
    {
        RectD bounds = basic?.Bounds ?? BoundsOf(outlines);
        AddShape(slide, new ShapeForm(basic, outlines, bounds), new FillPaint(color), null);
    }

    private static bool IsPageBackground(PathItem path, ShapeForm form, RectD page) =>
        form.Basic?.Kind == BasicShapeKind.Rectangle && form.Bounds.Contains(page, 0.5) &&
        path.Fill is { Gradient: null, Color.Alpha: > 0.999 } && path.Stroke is null;

    /// <summary>The visible form of a filled path, or null when nothing of it can be seen.</summary>
    private static ShapeForm? FindForm(PathItem path, RectD page)
    {
        List<PointD>[] contours = path.Outlines.Select(outline => outline.Flatten()).ToArray();
        PolygonRegion region = PolygonRegion.FromContours(contours, path.EvenOdd);
        PolygonRegion visible = path.Clip is null ? region : region.Intersect(path.Clip.Visible);
        if (visible.Area < MinArea || !visible.Bounds.Overlaps(page))
            return null;

        PolygonRegion extended = path.Clip is null ? region : region.Intersect(path.Clip.Extended);
        BasicShape? basic = ShapeRecognizer.Recognize(visible, ShapeTolerance.Drawn)
                            ?? ShapeRecognizer.RecognizeCutByPage(visible, extended, page);
        IReadOnlyList<OutlinePath> outlines = basic is null
            ? PickOutlines(path, region, visible)
            : [];
        return new ShapeForm(basic, outlines, basic?.Bounds ?? BoundsOf(outlines));
    }

    /// <summary>Keeps the drawn curves where the visible form is the path itself or its clip, and lines otherwise.</summary>
    private static IReadOnlyList<OutlinePath> PickOutlines(PathItem path, PolygonRegion region, PolygonRegion visible)
    {
        if (IsSameArea(region, visible) && FillsAlike(path.Outlines, visible))
            return Close(path.Outlines);
        if (path.Clip is { Outlines: { } clipOutlines } clip && IsSameArea(clip.Visible, visible) &&
            FillsAlike(clipOutlines, visible))
        {
            return Close(clipOutlines);
        }
        return visible.Rings.Select(OutlinePath.FromRing).ToArray();
    }

    /// <summary>PowerPoint fills overlapping outlines by turns, so they must give the same area that way.</summary>
    private static bool FillsAlike(IReadOnlyList<OutlinePath> outlines, PolygonRegion region) =>
        outlines.Count == 1 && region.IsSimple ||
        IsSameArea(PolygonRegion.FromContours(outlines.Select(outline => outline.Flatten()).ToArray(), true), region);

    private static bool IsSameArea(PolygonRegion a, PolygonRegion b) =>
        Math.Abs(a.Area - b.Area) <= 0.002 * Math.Max(a.Area, b.Area);

    private static OutlinePath[] Close(IReadOnlyList<OutlinePath> outlines) =>
        outlines.Where(outline => outline.Steps.Count > 0).Select(outline =>
        {
            var closed = new OutlinePath(outline.Start) { IsClosed = true };
            closed.Steps.AddRange(outline.Steps);
            return closed;
        }).ToArray();

    private static void AddShape(SlideBuilder slide, ShapeForm form, FillPaint? fill, StrokePaint? stroke)
    {
        XElement geometry = form.Basic is { } basic
            ? SlideXml.PresetGeometry(basic)
            : SlideXml.CustomGeometry(form.Outlines, form.Bounds, slide.Frame);
        slide.Add(new XElement(
            SlideXml.P + "sp",
            slide.NonVisual("sp", slide.Names.Shape),
            new XElement(
                SlideXml.P + "spPr",
                SlideXml.Transform(SlideXml.A + "xfrm", slide.Frame, form.Bounds),
                geometry,
                SlideXml.Fill(fill, form.Bounds),
                SlideXml.Line(stroke, slide.Frame.Scale))));
    }

    private static void WriteStroke(SlideBuilder slide, PathItem path)
    {
        OutlinePath[] outlines = path.Outlines.Where(outline => outline.Steps.Count > 0).ToArray();
        if (outlines.Length == 0 || path.Clip is { } clip && !clip.Visible.Bounds.Overlaps(Grow(BoundsOf(outlines), 0.5)))
            return;

        if (outlines is [var single] && IsClosed(single) && RecognizeClosed(single) is { } basic)
        {
            AddShape(slide, new ShapeForm(basic, [], basic.Bounds), null, path.Stroke);
            return;
        }
        if (outlines.Length <= MaxSeparateLines && Array.TrueForAll(outlines, IsStraight))
        {
            foreach (OutlinePath outline in outlines)
                AddLine(slide, outline.Start, outline.End, path.Stroke!);
            return;
        }
        AddShape(slide, new ShapeForm(null, outlines, BoundsOf(outlines)), null, path.Stroke);
    }

    private static void AddLine(SlideBuilder slide, PointD from, PointD to, StrokePaint stroke)
    {
        RectD bounds = RectD.Around([from, to]);
        bool rises = (to.X - from.X) * (to.Y - from.Y) < 0;
        slide.Add(new XElement(
            SlideXml.P + "cxnSp",
            slide.NonVisual("cxnSp", slide.Names.Line),
            new XElement(
                SlideXml.P + "spPr",
                SlideXml.Transform(SlideXml.A + "xfrm", slide.Frame, bounds, flipVertical: rises),
                new XElement(SlideXml.A + "prstGeom", new XAttribute("prst", "line"), new XElement(SlideXml.A + "avLst")),
                SlideXml.Line(stroke, slide.Frame.Scale))));
    }

    private static BasicShape? RecognizeClosed(OutlinePath outline) =>
        ShapeRecognizer.Recognize(PolygonRegion.FromContours([outline.Flatten()], true), ShapeTolerance.Drawn);

    private static bool IsClosed(OutlinePath outline) =>
        outline.IsClosed || outline.Steps.Count > 1 && outline.End.DistanceTo(outline.Start) < 0.01;

    private static bool IsStraight(OutlinePath outline)
    {
        PointD along = outline.End - outline.Start;
        return !IsClosed(outline) && along.Length > 1e-6 &&
               outline.Flatten().TrueForAll(point => Math.Abs(along.Cross(point - outline.Start)) / along.Length < 0.3);
    }

    private static RectD BoundsOf(IEnumerable<OutlinePath> outlines) =>
        RectD.Around(outlines.SelectMany(outline => outline.Flatten()));

    private static RectD Grow(RectD rect, double by) => new(rect.X0 - by, rect.Y0 - by, rect.X1 + by, rect.Y1 + by);
}
