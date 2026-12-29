using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;

/// <summary>
/// Cuts a photo or icon out of the page with soft, see-through edges, and takes the colour behind it out of them.
/// </summary>
internal static class PictureCutter
{
    /// <summary>Returns the picture and its place on the page in pixels.</summary>
    public static (EncodedPicture Picture, PixelRect Place) Cut(ColorImage page, PageLayers layers, PictureRegion region)
    {
        double scale = layers.Scale;
        int margin = (int)Math.Round(2 / scale) + 2;
        PixelRect place = new PixelRect(
            (int)(region.Bounds.X0 / scale), (int)(region.Bounds.Y0 / scale),
            (int)(region.Bounds.X1 / scale) + 1, (int)(region.Bounds.Y1 / scale) + 1).Grow(margin).ClampTo(page.Width, page.Height);

        Mask silhouette = Mask.From(place.Width, place.Height, i =>
        {
            int x = (int)((place.X0 + i % place.Width + 0.5) * scale) - region.Bounds.X0;
            int y = (int)((place.Y0 + i / place.Width + 0.5) * scale) - region.Bounds.Y0;
            return x >= 0 && y >= 0 && x < region.Silhouette.Width && y < region.Silhouette.Height && region.Silhouette[x, y];
        });
        PixelColor Behind(int x, int y) => layers.Rendering[
            Math.Min((int)((place.X0 + x + 0.5) * scale), layers.Rendering.Width - 1),
            Math.Min((int)((place.Y0 + y + 0.5) * scale), layers.Rendering.Height - 1)];

        float[] opacity = FindOpacity(page, place, silhouette, 2 * margin + 1, Behind);
        if (region.Area is not null)
            LimitToArea(opacity, region.Area, place, scale);
        return (PictureEncoder.EncodeRgba(place.Width, place.Height, Mix(page, place, opacity, Behind)), place);
    }

    /// <summary>
    /// The inside is opaque. In a band along the edge the opacity follows how much the pixel differs from what lies
    /// behind.
    /// </summary>
    private static float[] FindOpacity(ColorImage page, PixelRect place, Mask silhouette, int band, Func<int, int, PixelColor> behind)
    {
        Mask outer = silhouette.Dilate(band), core = silhouette.Erode(band);
        var difference = new float[place.Width * place.Height];
        for (int i = 0; i < difference.Length; i++)
        {
            int x = i % place.Width, y = i / place.Width;
            difference[i] = page[place.X0 + x, place.Y0 + y].LargestGap(behind(x, y));
        }
        bool isThin = core.IsEmpty;
        Mask strongest = isThin ? outer : core;
        IEnumerable<float> differences = Enumerable.Range(0, difference.Length)
            .Where(i => strongest.Bits[i] != 0).Select(i => difference[i]);
        float full = Math.Max(isThin ? differences.DefaultIfEmpty(1).Max() : Statistics.Percentile(differences, 90), 30);
        var opacity = new float[difference.Length];
        for (int i = 0; i < opacity.Length; i++)
        {
            if (core.Bits[i] != 0)
                opacity[i] = 1;
            else if (outer.Bits[i] != 0)
                opacity[i] = Math.Clamp((difference[i] - 8) / (full - 8), 0, 1);
        }
        return opacity;
    }

    /// <summary>A pattern ends where its colour area ends, a little inside the soft edge.</summary>
    private static void LimitToArea(float[] opacity, ColorArea area, PixelRect place, double scale)
    {
        PointD[][] rings = area.Rings
            .Select(ring => Array.ConvertAll(ring, point => new PointD(point.X / scale - place.X0, point.Y / scale - place.Y0)))
            .ToArray();
        float[] coverage = PolygonFill.Coverage(rings, place.Width, place.Height);
        Mask inside = Mask.From(place.Width, place.Height, i => coverage[i] > 0.99f)
            .Erode(Math.Max(3, (int)Math.Round(1.5 / scale) | 1));
        for (int i = 0; i < opacity.Length; i++)
            opacity[i] = inside.Bits[i] != 0 ? opacity[i] : 0;
    }

    private static byte[] Mix(ColorImage page, PixelRect place, float[] opacity, Func<int, int, PixelColor> behind)
    {
        var rgba = new byte[opacity.Length * 4];
        for (int i = 0; i < opacity.Length; i++)
        {
            int x = i % place.Width, y = i / place.Width;
            PixelColor color = page[place.X0 + x, place.Y0 + y];
            float a = opacity[i];
            if (a is > 0.05f and < 1)
                color = Unmix(color, behind(x, y), a);
            rgba[i * 4] = ToByte(color.R);
            rgba[i * 4 + 1] = ToByte(color.G);
            rgba[i * 4 + 2] = ToByte(color.B);
            rgba[i * 4 + 3] = ToByte(a * 255);
        }
        return rgba;
    }

    /// <summary>The colour that gives <paramref name="mixed"/> when it covers <paramref name="behind"/> with this opacity.</summary>
    public static PixelColor Unmix(PixelColor mixed, PixelColor behind, float opacity) => new(
        behind.R + (mixed.R - behind.R) / opacity,
        behind.G + (mixed.G - behind.G) / opacity,
        behind.B + (mixed.B - behind.B) / opacity);

    public static byte ToByte(float value) => (byte)Math.Clamp(MathF.Round(value), 0, 255);
}
