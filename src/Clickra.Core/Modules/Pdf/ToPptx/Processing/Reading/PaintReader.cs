using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;
using UglyToad.PdfPig.Graphics.Colors;
using UglyToad.PdfPig.Graphics.Core;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>Turns PDF colours, gradients and line styles into the ones PowerPoint knows.</summary>
internal sealed class PaintReader(
    TransformationMatrix pageMatrix, Func<PdfPoint, PointD> toPage)
{
    private const int GradientSamples = 16;
    private const double HairlineWidth = 0.25;

    private static readonly InkColor PatternColor = new(0xBF, 0xBF, 0xBF);

    public InkColor ReadColor(IColor? color, double alpha)
    {
        if (color is null)
            return new InkColor(0, 0, 0, alpha);
        if (color is not PatternColor pattern)
            return FromRgb(color.ToRGBValues(), alpha);
        FillPaint? fill = pattern is ShadingPatternColor shading
            ? ReadShading(shading.Shading, shading.Matrix.Multiply(pageMatrix), alpha)
            : null;
        return fill?.Color ?? Flatten(alpha);
    }

    public FillPaint? ReadFill(IColor? color, double alpha)
    {
        if (alpha <= 0.001)
            return null;
        if (color is ShadingPatternColor shading)
            return ReadShading(shading.Shading, shading.Matrix.Multiply(pageMatrix), alpha);
        return new FillPaint(ReadColor(color, alpha));
    }

    public StrokePaint? ReadStroke(CurrentGraphicsState state, double groupAlpha)
    {
        InkColor color = ReadColor(state.CurrentStrokingColor, state.AlphaConstantStroking * groupAlpha);
        if (color.IsInvisible)
            return null;
        TransformationMatrix matrix = state.CurrentTransformationMatrix;
        double scale = Math.Sqrt(Math.Abs(matrix.A * matrix.D - matrix.B * matrix.C));
        double[] dashes = state.LineDashPattern.Array is { Count: > 0 } array && array.Any(length => length > 0)
            ? array.Select(length => length * scale).ToArray()
            : [];
        if (dashes.Length % 2 != 0)
            dashes = [.. dashes, .. dashes];
        return new StrokePaint(
            color, Math.Max(state.LineWidth * scale, HairlineWidth), dashes, state.CapStyle == LineCapStyle.Round);
    }

    /// <summary>
    /// Linear and radial gradients become PowerPoint gradients; the other kinds become one flat colour.
    /// </summary>
    public FillPaint? ReadShading(Shading shading, TransformationMatrix matrix, double alpha)
    {
        try
        {
            return shading switch
            {
                AxialShading axial => ReadAxial(axial, matrix, alpha),
                RadialShading radial => ReadRadial(radial, matrix, alpha),
                _ => new FillPaint(Flatten(alpha)),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException) // skipcq: CS-R1008
        {
            // Colour functions of damaged files can fail in many ways; a flat colour keeps the shape.
            return new FillPaint(Flatten(alpha));
        }
    }

    private FillPaint ReadAxial(AxialShading shading, TransformationMatrix matrix, double alpha)
    {
        double[] at = shading.Coords;
        PointD from = toPage(matrix.Transform(new PdfPoint(at[0], at[1])));
        PointD to = toPage(matrix.Transform(new PdfPoint(at[2], at[3])));
        return FromStops(from, to, false, Sample(shading, shading.Domain, alpha));
    }

    private FillPaint ReadRadial(RadialShading shading, TransformationMatrix matrix, double alpha)
    {
        double[] at = shading.Coords;
        IReadOnlyList<GradientStop> stops = Sample(shading, shading.Domain, alpha);
        bool growsOutwards = at[5] >= at[2];
        double x = growsOutwards ? at[3] : at[0], y = growsOutwards ? at[4] : at[1];
        PointD centre = toPage(matrix.Transform(new PdfPoint(x, y)));
        PointD edge = toPage(matrix.Transform(new PdfPoint(x + Math.Max(at[2], at[5]), y)));
        if (!growsOutwards)
            stops = stops.Reverse().Select(stop => stop with { Offset = 1 - stop.Offset }).ToArray();
        return FromStops(centre, edge, true, stops);
    }

    private static FillPaint FromStops(PointD from, PointD to, bool radial, IReadOnlyList<GradientStop> stops)
    {
        InkColor middle = stops[stops.Count / 2].Color;
        bool isFlat = from.DistanceTo(to) < 1e-3 || stops.All(stop => stop.Color == stops[0].Color);
        return isFlat ? new FillPaint(middle) : new FillPaint(middle, new GradientPaint(from, to, radial, stops));
    }

    private static GradientStop[] Sample(Shading shading, double[] domain, double alpha)
    {
        double low = domain.Length > 1 ? domain[0] : 0, high = domain.Length > 1 ? domain[1] : 1;
        var stops = new GradientStop[GradientSamples + 1];
        for (int i = 0; i <= GradientSamples; i++)
        {
            double offset = (double)i / GradientSamples;
            double[] components = shading.Eval(low + (high - low) * offset);
            stops[i] = new GradientStop(offset, FromRgb(shading.ColorSpace.GetColor(components).ToRGBValues(), alpha));
        }
        return stops;
    }

    private static InkColor Flatten(double alpha) => PatternColor with { Alpha = alpha };

    private static InkColor FromRgb((double R, double G, double B) rgb, double alpha) =>
        new(ToByte(rgb.R), ToByte(rgb.G), ToByte(rgb.B), Math.Clamp(alpha, 0, 1));

    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
