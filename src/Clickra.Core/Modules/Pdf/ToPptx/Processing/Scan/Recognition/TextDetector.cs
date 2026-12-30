using Clickra.Core.Modules.Pdf.ToPptx.Infrastructure;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;

/// <summary>Finds where text stands in a picture, with the detection model of PP-OCR.</summary>
internal sealed class TextDetector(OnnxModel model)
{
    private const int LongestSide = 2400;
    private const int SideStep = 32;
    private const float InkThreshold = 0.3f;
    private const float RegionThreshold = 0.5f;
    private const double Widening = 1.5;
    private const double SmallestSide = 3;

    /// <summary>Returns the regions from top to bottom.</summary>
    public IReadOnlyList<TextRegion> Find(ColorImage image)
    {
        double scale = Math.Min(1, (double)LongestSide / Math.Max(image.Width, image.Height));
        ColorImage input = Resampler.Resize(image, RoundSide(image.Width * scale), RoundSide(image.Height * scale));
        float[] map = model.Run(
            ModelInput.FromImage(input, input.Width), [1, 3, input.Height, input.Width], (values, _) => values.ToArray());

        Mask ink = Mask.From(input.Width, input.Height, i => map[i] > InkThreshold);
        Components components = Components.Find(ink);
        return components.Items
            .Select(component => FindRegion(components, component, map))
            .OfType<TextRegion>()
            .Select(region => region.Scale((double)image.Width / input.Width, (double)image.Height / input.Height))
            .Where(region => region is { Width: > 3, Height: > 3 })
            .OrderBy(region => region.Bounds.Y0)
            .ThenBy(region => region.Bounds.X0)
            .ToArray();
    }

    private static int RoundSide(double length) => Math.Max((int)Math.Round((int)length / (double)SideStep) * SideStep, SideStep);

    private static TextRegion? FindRegion(Components components, Component component, float[] map)
    {
        PointD[] edge = EdgePixels(components, component);
        PointD[] tight = SmallestRectangle.Around(edge, (_, _) => 0);
        if (tight.Length == 0 || ShorterSide(tight) < SmallestSide || AverageInside(tight, map, components.Width, components.Height) < RegionThreshold)
            return null;

        // The model marks only the core of the letters, so the rectangle grows by a share of its size.
        PointD[] wide = SmallestRectangle.Around(edge, (width, height) => width * height * Widening / (2 * (width + height)));
        return ShorterSide(wide) < SmallestSide + 2 ? null : TextRegion.FromCorners(wide);
    }

    private static double ShorterSide(PointD[] corners) =>
        Math.Min(corners[0].DistanceTo(corners[1]), corners[1].DistanceTo(corners[2]));

    /// <summary>The first and last pixel of every row, which is all a surrounding rectangle depends on.</summary>
    private static PointD[] EdgePixels(Components components, Component component)
    {
        var pixels = new List<PointD>();
        for (int y = component.Bounds.Y0; y < component.Bounds.Y1; y++)
        {
            int row = y * components.Width, first = component.Bounds.X0, last = component.Bounds.X1 - 1;
            while (first <= last && components.Labels[row + first] != component.Label)
                first++;
            while (last >= first && components.Labels[row + last] != component.Label)
                last--;
            if (first > last)
                continue;
            pixels.Add(new PointD(first, y));
            pixels.Add(new PointD(last, y));
        }
        return [.. pixels];
    }

    private static float AverageInside(PointD[] corners, float[] map, int width, int height)
    {
        RectD bounds = RectD.Around(corners);
        var area = new PixelRect((int)bounds.X0, (int)bounds.Y0, (int)bounds.X1 + 2, (int)bounds.Y1 + 2).ClampTo(width, height);
        PointD[] local = Array.ConvertAll(corners, corner => new PointD(corner.X - area.X0 + 0.5, corner.Y - area.Y0 + 0.5));
        Mask inside = PolygonFill.Fill([local], area.Width, area.Height);
        double sum = 0;
        int count = 0;
        for (int y = 0; y < area.Height; y++)
        {
            for (int x = 0; x < area.Width; x++)
            {
                if (!inside[x, y])
                    continue;
                sum += map[(area.Y0 + y) * width + area.X0 + x];
                count++;
            }
        }
        return count == 0 ? 0 : (float)(sum / count);
    }
}
