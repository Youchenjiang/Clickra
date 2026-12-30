using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.TrueType;
using UglyToad.PdfPig.Fonts.TrueType.Parser;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>Draws text with an installed font, to compare it with the text in a picture.</summary>
internal sealed class GlyphPainter
{
    private const int PixelsPerEm = 96;
    private const int LinesPerCurve = 6;

    private readonly TrueTypeFont _font;
    private readonly double _scale;

    private GlyphPainter(TrueTypeFont font)
    {
        _font = font;
        _scale = (double)PixelsPerEm / font.GetUnitsPerEm();
    }

    /// <summary>Returns null when the font file cannot be used.</summary>
    public static GlyphPainter? Open(InstalledFont font)
    {
        try
        {
            var data = new TrueTypeDataBytes(System.IO.File.ReadAllBytes(font.Path));
            data.Seek(font.Offset);
            return new GlyphPainter(TrueTypeFontParser.Parse(data));
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException)) // skipcq: CS-R1008
        {
            // Fonts come in many variants; one that cannot be read is simply not offered.
            return null;
        }
    }

    /// <summary>The width of the ink of the text as a share of the font size; null when a character is missing.</summary>
    public double? MeasureWidth(string text) => Outline(text) is { } rings
        ? RectD.Around(rings.SelectMany(ring => ring)).Width / PixelsPerEm
        : null;

    /// <summary>The ink of the text, cut to its bounds; null when the font lacks a character.</summary>
    public Mask? Paint(string text)
    {
        if (Outline(text) is not { } rings)
            return null;
        RectD bounds = RectD.Around(rings.SelectMany(ring => ring));
        PointD[][] moved = rings.Select(ring => ring.Select(point => point - new PointD(bounds.X0, bounds.Y0)).ToArray()).ToArray();
        // Overlapping strokes of one glyph must not cancel each other out, so each glyph part is filled by winding.
        Mask mask = FillByWinding(moved, (int)Math.Ceiling(bounds.Width) + 1, (int)Math.Ceiling(bounds.Height) + 1);
        PixelRect ink = mask.Bounds();
        return ink.IsEmpty ? null : mask.Crop(ink);
    }

    private List<PointD[]>? Outline(string text)
    {
        var rings = new List<PointD[]>();
        double at = 0;
        foreach (int code in text.EnumerateRunes().Select(rune => rune.Value))
        {
            if (!_font.TryGetPath(code, out IReadOnlyList<PdfSubpath> path) || !_font.TryGetAdvanceWidth(code, out double advance))
                return null;
            rings.AddRange(path.Select(subpath => Flatten(subpath, at)).Where(ring => ring.Length >= 3));
            at += advance * _scale;
        }
        return rings.Count == 0 ? null : rings;
    }

    private static Mask FillByWinding(PointD[][] rings, int width, int height)
    {
        var winding = new int[width * height];
        foreach (PointD[] ring in rings)
        {
            int sign = Math.Sign(PolygonRegion.SignedArea(ring));
            Mask part = PolygonFill.Fill([ring], width, height);
            for (int i = 0; i < winding.Length; i++)
                winding[i] += part.Bits[i] * sign;
        }
        return Mask.From(width, height, i => winding[i] != 0);
    }

    private PointD[] Flatten(PdfSubpath subpath, double left)
    {
        PointD Map(double x, double y) => new(left + x * _scale, -y * _scale);
        var points = new List<PointD>();
        foreach (PdfSubpath.IPathCommand command in subpath.Commands)
        {
            switch (command)
            {
                case PdfSubpath.Move move:
                    points.Add(Map(move.Location.X, move.Location.Y));
                    break;
                case PdfSubpath.Line line:
                    points.Add(Map(line.To.X, line.To.Y));
                    break;
                case PdfSubpath.BezierCurve curve:
                    points.AddRange(curve.ToLines(LinesPerCurve).Select(line => Map(line.To.X, line.To.Y)));
                    break;
                default:
                    // Closing the outline adds no point.
                    break;
            }
        }
        return [.. points];
    }
}
