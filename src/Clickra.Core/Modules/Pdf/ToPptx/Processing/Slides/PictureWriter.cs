using System.Xml.Linq;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Writes pictures; a clip path becomes PowerPoint's own cropping, so the full picture stays available.</summary>
internal static class PictureWriter
{
    /// <summary>How a picture lies on the page: its own axes, with the size of the whole picture.</summary>
    private readonly record struct Placement(PointD Origin, PointD Across, PointD Down, double Width, double Height)
    {
        public PointD ToLocal(PointD point) =>
            new((point - Origin).Dot(Across), (point - Origin).Dot(Down));

        public PointD ToPage(PointD point) => Origin + Across * point.X + Down * point.Y;
    }

    /// <summary>Returns false when the picture cannot be read.</summary>
    public static bool Write(SlideBuilder slide, PictureItem picture)
    {
        var placement = new Placement(
            picture.Origin, picture.XAxis.Unit(), picture.YAxis.Unit(), picture.XAxis.Length, picture.YAxis.Length);
        if (placement.Width < 0.1 || placement.Height < 0.1)
            return true;
        if (!TryCrop(picture.Clip, placement, slide.Frame, out RectD visible, out XElement? geometry))
            return true;
        if (PictureEncoder.Encode(picture) is not { } encoded)
            return false;

        Add(slide, encoded, placement, visible, geometry, picture.StencilColor.Alpha);
        return true;
    }

    /// <summary>Adds a picture that lies straight on the page.</summary>
    public static void WriteUpright(SlideBuilder slide, EncodedPicture picture, RectD bounds)
    {
        var placement = new Placement(
            new PointD(bounds.X0, bounds.Y0), new PointD(1, 0), new PointD(0, 1), bounds.Width, bounds.Height);
        Add(slide, picture, placement, new RectD(0, 0, bounds.Width, bounds.Height), null, 1);
    }

    /// <summary>Finds the visible part of the picture; false when the clip hides all of it.</summary>
    private static bool TryCrop(
        ClipArea? clip, Placement placement, SlideFrame frame, out RectD visible, out XElement? geometry)
    {
        visible = new RectD(0, 0, placement.Width, placement.Height);
        geometry = null;
        if (clip is null)
            return true;

        PolygonRegion whole = PolygonRegion.FromRect(visible);
        PolygonRegion local = Map(clip.Extended, placement);
        PolygonRegion shown = whole.Intersect(local);
        if (shown.Area < 0.05)
            return false;
        if (shown.Area > 0.995 * whole.Area)
            return true;

        visible = shown.Bounds;
        if (shown.IsRectangle)
            return true;
        if (ShapeRecognizer.Recognize(shown, ShapeTolerance.Drawn) is { } basic)
        {
            geometry = SlideXml.PresetGeometry(basic);
            return true;
        }
        bool keepsCurves = clip.Outlines is not null && Math.Abs(shown.Area - clip.Visible.Area) < 0.002 * shown.Area;
        IEnumerable<OutlinePath> outlines = keepsCurves
            ? clip.Outlines!.Select(outline => Map(outline, placement))
            : shown.Rings.Select(OutlinePath.FromRing);
        geometry = SlideXml.CustomGeometry(outlines, visible, frame);
        return true;
    }

    private static PolygonRegion Map(PolygonRegion region, Placement placement) => PolygonRegion.FromContours(
        region.Rings.Select(ring => ring.Select(placement.ToLocal).ToArray()).ToArray(), true);

    private static OutlinePath Map(OutlinePath outline, Placement placement)
    {
        var mapped = new OutlinePath(placement.ToLocal(outline.Start)) { IsClosed = true };
        mapped.Steps.AddRange(outline.Steps.Select(step => step.IsCurve
            ? new OutlineStep(
                placement.ToLocal(step.End), placement.ToLocal(step.Control1!.Value), placement.ToLocal(step.Control2!.Value))
            : new OutlineStep(placement.ToLocal(step.End))));
        return mapped;
    }

    private static void Add(
        SlideBuilder slide, EncodedPicture picture, Placement placement, RectD visible, XElement? geometry, double alpha)
    {
        PointD middle = placement.ToPage(visible.Center);
        var bounds = new RectD(
            middle.X - visible.Width / 2, middle.Y - visible.Height / 2, middle.X + visible.Width / 2, middle.Y + visible.Height / 2);
        double degrees = Math.Atan2(placement.Across.Y, placement.Across.X) * 180 / Math.PI;
        bool mirrored = placement.Across.Cross(placement.Down) < 0;

        XNamespace a = SlideXml.A, p = SlideXml.P;
        slide.Add(new XElement(
            p + "pic",
            slide.NonVisual("pic", slide.Names.Picture),
            new XElement(
                p + "blipFill",
                new XElement(
                    a + "blip",
                    new XAttribute(SlideXml.R + "embed", slide.AddMedia(picture)),
                    alpha < 0.999 ? new XElement(a + "alphaModFix", new XAttribute("amt", SlideXml.Percent(alpha))) : null),
                Crop(placement, visible),
                new XElement(a + "stretch", new XElement(a + "fillRect"))),
            new XElement(
                p + "spPr",
                SlideXml.Transform(a + "xfrm", slide.Frame, bounds, degrees, mirrored),
                geometry ?? new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst")))));
    }

    private static XElement? Crop(Placement placement, RectD visible)
    {
        long left = SlideXml.Percent(visible.X0 / placement.Width), top = SlideXml.Percent(visible.Y0 / placement.Height);
        long right = SlideXml.Percent(1 - visible.X1 / placement.Width);
        long bottom = SlideXml.Percent(1 - visible.Y1 / placement.Height);
        return left == 0 && top == 0 && right == 0 && bottom == 0
            ? null
            : new XElement(
                SlideXml.A + "srcRect",
                new XAttribute("l", left),
                new XAttribute("t", top),
                new XAttribute("r", right),
                new XAttribute("b", bottom));
    }
}
