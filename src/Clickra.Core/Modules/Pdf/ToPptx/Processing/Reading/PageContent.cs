using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using UglyToad.PdfPig.Content;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>Everything visible on one PDF page, in drawing order. The origin is the top left corner.</summary>
internal sealed record PageContent(double Width, double Height, IReadOnlyList<PageItem> Items, LayerRanges Layers)
{
    public RectD Bounds => new(0, 0, Width, Height);

    public List<ReadingIssue> Issues { get; } = [];
}

/// <summary>Something on the page that could not be carried over exactly.</summary>
internal enum ReadingIssue
{
    ImageSkipped,
}

/// <summary>One drawn object; a higher <paramref name="Sequence"/> lies on top.</summary>
internal abstract record PageItem(int Sequence);

/// <summary>A colour with 8 bits per channel and an opacity from 0 to 1.</summary>
internal readonly record struct InkColor(byte R, byte G, byte B, double Alpha = 1)
{
    public string Hex => $"{R:X2}{G:X2}{B:X2}";

    public bool IsInvisible => Alpha <= 0.001;
}

/// <summary>The family name and style of a font, taken from its PostScript name.</summary>
internal readonly record struct FontFace(string Family, bool Bold, bool Italic);

/// <summary>One character. <paramref name="Direction"/> is the unit vector along the text line.</summary>
internal sealed record GlyphItem(
    int Sequence,
    string Text,
    FontFace Font,
    PointD Origin,
    PointD Direction,
    double Advance,
    double Size,
    InkColor Color) : PageItem(Sequence);

internal readonly record struct GradientStop(double Offset, InkColor Color);

/// <summary>
/// A gradient along the line from <paramref name="From"/> to <paramref name="To"/>, or for
/// <paramref name="IsRadial"/> from the centre <paramref name="From"/> outwards to the distance of <paramref name="To"/>.
/// </summary>
internal sealed record GradientPaint(PointD From, PointD To, bool IsRadial, IReadOnlyList<GradientStop> Stops);

/// <summary>A flat colour, or a gradient when one is set.</summary>
internal readonly record struct FillPaint(InkColor Color, GradientPaint? Gradient = null);

/// <summary>An outline stroke; dash lengths are in points, alternating line and gap.</summary>
internal sealed record StrokePaint(InkColor Color, double Width, IReadOnlyList<double> Dashes, bool RoundCaps);

/// <summary>
/// The area a drawing is limited to. <paramref name="Extended"/> is the same area with every side that lies on the
/// page edge opened up, so a shape cut only by the page can keep its original form. <paramref name="Outlines"/> are the
/// drawn outlines of the area with their curves, when a single path of the PDF describes it.
/// </summary>
internal sealed record ClipArea(PolygonRegion Visible, PolygonRegion Extended, IReadOnlyList<OutlinePath>? Outlines)
{
    public ClipArea Narrow(ClipArea next)
    {
        PolygonRegion visible = Visible.Intersect(next.Visible);
        return new ClipArea(visible, Extended.Intersect(next.Extended), PickOutlines(next, visible.Area));
    }

    private IReadOnlyList<OutlinePath>? PickOutlines(ClipArea next, double area)
    {
        if (next.Outlines is not null && IsSame(area, next.Visible.Area))
            return next.Outlines;
        return IsSame(area, Visible.Area) ? Outlines : null;
    }

    private static bool IsSame(double a, double b) => Math.Abs(a - b) <= 0.002 * Math.Max(a, b);
}

internal sealed record PathItem(
    int Sequence,
    IReadOnlyList<OutlinePath> Outlines,
    bool EvenOdd,
    FillPaint? Fill,
    StrokePaint? Stroke,
    ClipArea? Clip) : PageItem(Sequence);

/// <summary>
/// A picture placed on the page. The unit square of the picture (origin top left, y down) maps to the page by
/// <paramref name="Origin"/>, <paramref name="XAxis"/> and <paramref name="YAxis"/>. <paramref name="Jpeg"/> and
/// <paramref name="MaskJpeg"/> hold the original files when the picture or its mask is a JPEG.
/// </summary>
internal sealed record PictureItem(
    int Sequence,
    IPdfImage Image,
    byte[]? Jpeg,
    byte[]? MaskJpeg,
    PointD Origin,
    PointD XAxis,
    PointD YAxis,
    InkColor StencilColor,
    ClipArea? Clip) : PageItem(Sequence);
