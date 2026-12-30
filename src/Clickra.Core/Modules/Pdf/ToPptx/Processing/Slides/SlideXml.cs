using System.Xml.Linq;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Small pieces of slide XML that shapes, text and pictures share.</summary>
internal static class SlideXml
{
    public static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main"; // skipcq: CS-P1003 — XNamespace cannot be const.
    public static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main"; // skipcq: CS-P1003 — XNamespace cannot be const.
    public static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"; // skipcq: CS-P1003 — XNamespace cannot be const.

    private const double FullAngle = 360 * 60000.0;

    public static long Percent(double fraction) => (long)Math.Round(fraction * 100000);

    public static XElement Color(InkColor color)
    {
        var element = new XElement(A + "srgbClr", new XAttribute("val", color.Hex));
        if (color.Alpha < 0.999)
            element.Add(new XElement(A + "alpha", new XAttribute("val", Percent(color.Alpha))));
        return element;
    }

    public static XElement SolidFill(InkColor color) => new(A + "solidFill", Color(color));

    /// <summary>The fill of a shape whose bounds on the page are <paramref name="bounds"/>.</summary>
    public static XElement Fill(FillPaint? fill, RectD bounds) => fill switch
    {
        null => new XElement(A + "noFill"),
        { Gradient: { } gradient } => gradient.IsRadial ? RadialFill(gradient, bounds) : LinearFill(gradient, bounds),
        { } flat => SolidFill(flat.Color),
    };

    public static XElement Line(StrokePaint? stroke, double scale)
    {
        if (stroke is null)
            return new XElement(A + "ln", new XElement(A + "noFill"));
        var line = new XElement(
            A + "ln",
            new XAttribute("w", Math.Clamp((long)(stroke.Width * scale), 3175, 20116800)),
            stroke.RoundCaps ? new XAttribute("cap", "rnd") : null,
            SolidFill(stroke.Color));
        if (stroke.Dashes.Count > 0)
            line.Add(Dashes(stroke));
        return line;
    }

    /// <summary>Position, size and turn of a shape in slide units.</summary>
    public static XElement Transform(XName name, SlideFrame frame, RectD bounds, double degrees = 0, bool flipVertical = false)
    {
        double angle = degrees % 360;
        if (angle < 0)
            angle += 360;
        return new XElement(
            name,
            angle > 0.01 && angle < 359.99 ? new XAttribute("rot", (long)Math.Round(angle * 60000)) : null,
            flipVertical ? new XAttribute("flipV", 1) : null,
            new XElement(A + "off", new XAttribute("x", frame.X(bounds.X0)), new XAttribute("y", frame.Y(bounds.Y0))),
            new XElement(A + "ext", new XAttribute("cx", frame.Length(bounds.Width)), new XAttribute("cy", frame.Length(bounds.Height))));
    }

    public static XElement PresetGeometry(BasicShape shape)
    {
        var values = new XElement(A + "avLst");
        if (shape.Kind == BasicShapeKind.RoundedRectangle)
        {
            double share = Math.Min(0.5, shape.Radius / Math.Min(shape.Bounds.Width, shape.Bounds.Height));
            values.Add(new XElement(A + "gd", new XAttribute("name", "adj"), new XAttribute("fmla", $"val {Percent(share)}")));
        }
        string preset = shape.Kind switch
        {
            BasicShapeKind.Ellipse => "ellipse",
            BasicShapeKind.RoundedRectangle => "roundRect",
            _ => "rect",
        };
        return new XElement(A + "prstGeom", new XAttribute("prst", preset), values);
    }

    /// <summary>A free form; the points are given on the page and stored relative to <paramref name="bounds"/>.</summary>
    public static XElement CustomGeometry(IEnumerable<OutlinePath> outlines, RectD bounds, SlideFrame frame)
    {
        XElement Point(PointD point) => new(
            A + "pt",
            new XAttribute("x", (long)Math.Round((point.X - bounds.X0) * frame.Scale)),
            new XAttribute("y", (long)Math.Round((point.Y - bounds.Y0) * frame.Scale)));

        var path = new XElement(
            A + "path", new XAttribute("w", frame.Length(bounds.Width)), new XAttribute("h", frame.Length(bounds.Height)));
        foreach (OutlinePath outline in outlines)
        {
            path.Add(new XElement(A + "moveTo", Point(outline.Start)));
            foreach (OutlineStep step in outline.Steps)
            {
                path.Add(step.IsCurve
                    ? new XElement(A + "cubicBezTo", Point(step.Control1!.Value), Point(step.Control2!.Value), Point(step.End))
                    : new XElement(A + "lnTo", Point(step.End)));
            }
            if (outline.IsClosed)
                path.Add(new XElement(A + "close"));
        }
        return new XElement(
            A + "custGeom",
            new XElement(A + "avLst"),
            new XElement(A + "gdLst"),
            new XElement(A + "ahLst"),
            new XElement(A + "cxnLst"),
            new XElement(A + "rect", new XAttribute("l", 0), new XAttribute("t", 0), new XAttribute("r", "r"), new XAttribute("b", "b")),
            new XElement(A + "pathLst", path));
    }

    private static XElement Dashes(StrokePaint stroke)
    {
        // Dash lengths count in line widths here.
        var dashes = new XElement(A + "custDash");
        for (int i = 0; i + 1 < stroke.Dashes.Count; i += 2)
        {
            dashes.Add(new XElement(
                A + "ds",
                new XAttribute("d", Math.Max(Percent(stroke.Dashes[i] / stroke.Width), 1000)),
                new XAttribute("sp", Math.Max(Percent(stroke.Dashes[i + 1] / stroke.Width), 1000))));
        }
        return dashes;
    }

    private static XElement LinearFill(GradientPaint gradient, RectD bounds)
    {
        PointD direction = (gradient.To - gradient.From).Unit();
        double length = gradient.From.DistanceTo(gradient.To);
        // PowerPoint runs a gradient from corner to corner of the shape along its angle.
        double reach = Math.Abs(bounds.Width * direction.X) + Math.Abs(bounds.Height * direction.Y);
        double start = (bounds.Center - gradient.From).Dot(direction) - reach / 2;
        double angle = Math.Atan2(direction.Y, direction.X) / (2 * Math.PI) * FullAngle;
        return new XElement(
            A + "gradFill",
            new XAttribute("rotWithShape", 1),
            StopList(gradient, offset => (offset * length - start) / reach, position => (start + position * reach) / length),
            new XElement(
                A + "lin",
                new XAttribute("ang", (long)Math.Round((angle + FullAngle) % FullAngle)),
                new XAttribute("scaled", 0)));
    }

    private static XElement RadialFill(GradientPaint gradient, RectD bounds)
    {
        double radius = gradient.From.DistanceTo(gradient.To);
        double reach = Math.Sqrt(bounds.Width * bounds.Width + bounds.Height * bounds.Height) / 2;
        double left = Math.Clamp((gradient.From.X - bounds.X0) / bounds.Width, 0, 1);
        double top = Math.Clamp((gradient.From.Y - bounds.Y0) / bounds.Height, 0, 1);
        return new XElement(
            A + "gradFill",
            new XAttribute("rotWithShape", 1),
            StopList(gradient, offset => offset * radius / reach, position => position * reach / radius),
            new XElement(
                A + "path",
                new XAttribute("path", "circle"),
                new XElement(
                    A + "fillToRect",
                    new XAttribute("l", Percent(left)),
                    new XAttribute("t", Percent(top)),
                    new XAttribute("r", Percent(1 - left)),
                    new XAttribute("b", Percent(1 - top)))));
    }

    /// <summary>Moves the colour stops of the PDF to where they lie inside the shape.</summary>
    private static XElement StopList(GradientPaint gradient, Func<double, double> toShape, Func<double, double> toGradient)
    {
        var positions = gradient.Stops.Select(stop => toShape(stop.Offset)).Where(position => position is > 0 and < 1)
            .Prepend(0).Append(1);
        return new XElement(
            A + "gsLst",
            positions.Select(position => new XElement(
                A + "gs",
                new XAttribute("pos", Percent(position)),
                Color(ColorAt(gradient.Stops, toGradient(position))))));
    }

    private static InkColor ColorAt(IReadOnlyList<GradientStop> stops, double offset)
    {
        if (offset <= stops[0].Offset)
            return stops[0].Color;
        for (int i = 1; i < stops.Count; i++)
        {
            if (offset > stops[i].Offset)
                continue;
            GradientStop from = stops[i - 1], to = stops[i];
            double share = (offset - from.Offset) / Math.Max(to.Offset - from.Offset, 1e-9);
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * share);
            return new InkColor(
                Mix(from.Color.R, to.Color.R), Mix(from.Color.G, to.Color.G), Mix(from.Color.B, to.Color.B), from.Color.Alpha);
        }
        return stops[^1].Color;
    }
}
