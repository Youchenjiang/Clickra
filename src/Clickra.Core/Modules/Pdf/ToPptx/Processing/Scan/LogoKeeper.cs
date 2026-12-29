using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;

/// <summary>Lettering that stays a picture because no font looks like it.</summary>
internal sealed record KeptLogo(string Text, EncodedPicture Picture, PixelRect Place);

internal static class LogoKeeper
{
    /// <summary>Cuts out the strokes of the words with a clear background.</summary>
    public static KeptLogo? Keep(IReadOnlyList<ScannedToken> words, ScannedLine line, ColorImage image)
    {
        ScannedToken first = words[0], last = words[^1];
        double size = words.Max(word => word.Size);
        // The recognized box is often a little short on the right when nothing follows.
        bool endsLine = ReferenceEquals(last, line.Tokens[^1]);
        PixelRect area = new PixelRect(
            (int)(first.X0 - 0.3 * size), (int)(first.Baseline - 1.2 * size),
            (int)(last.X1 + (endsLine ? 1 : 0.5) * size), (int)(first.Baseline + 0.35 * size)).ClampTo(image.Width, image.Height);
        if (area.IsEmpty)
            return null;

        Components components = Components.Find(image.FurtherThan(line.Background, line.Threshold, area));
        double right = endsLine ? area.Width : last.X1 + 0.1 * size - area.X0, left = first.X0 - area.X0;
        double top = first.Baseline - 0.6 * size - area.Y0, bottom = first.Baseline - 0.15 * size - area.Y0;
        HashSet<int> strokes = components.Items
            .Where(item => item.Bounds.X1 <= right && item.Bounds.X1 >= left &&
                           ((item.Bounds.Y0 <= bottom && item.Bounds.Y1 >= top) ||
                            (item.Bounds.Y0 > 0 && item.Bounds.Y1 < area.Height)))
            .Select(item => item.Label)
            .ToHashSet();
        Mask kept = components.Select(strokes).Dilate(5);
        PixelRect bounds = kept.Bounds();
        if (bounds.IsEmpty)
            return null;
        var place = new PixelRect(area.X0 + bounds.X0, area.Y0 + bounds.Y0, area.X0 + bounds.X1, area.Y0 + bounds.Y1);
        return new KeptLogo(string.Concat(words.Select(word => word.Text)), Paint(image, place, kept.Crop(bounds), line.Background), place);
    }

    /// <summary>
    /// Every pixel is compared with the strongest ink next to it: strokes are opaque, only their edges see-through.
    /// </summary>
    private static EncodedPicture Paint(ColorImage image, PixelRect place, Mask kept, PixelColor background)
    {
        var distance = new float[place.Width * place.Height];
        for (int i = 0; i < distance.Length; i++)
            distance[i] = image[place.X0 + i % place.Width, place.Y0 + i / place.Width].DistanceTo(background);
        var rgba = new byte[distance.Length * 4];
        for (int i = 0; i < distance.Length; i++)
        {
            if (kept.Bits[i] == 0)
                continue;
            int x = i % place.Width, y = i / place.Width;
            float opacity = Math.Clamp(1.1f * distance[i] / Math.Max(HighestAround(distance, place.Width, place.Height, x, y), 1), 0, 1);
            PixelColor color = image[place.X0 + x, place.Y0 + y];
            if (opacity is > 0.001f and < 1)
                color = PictureCutter.Unmix(color, background, opacity);
            rgba[i * 4] = PictureCutter.ToByte(color.R);
            rgba[i * 4 + 1] = PictureCutter.ToByte(color.G);
            rgba[i * 4 + 2] = PictureCutter.ToByte(color.B);
            rgba[i * 4 + 3] = PictureCutter.ToByte(opacity * 255);
        }
        return PictureEncoder.EncodeRgba(place.Width, place.Height, rgba);
    }

    private static float HighestAround(float[] values, int width, int height, int x, int y)
    {
        float highest = 0;
        for (int ny = Math.Max(y - 3, 0); ny <= Math.Min(y + 3, height - 1); ny++)
        {
            for (int nx = Math.Max(x - 3, 0); nx <= Math.Min(x + 3, width - 1); nx++)
                highest = Math.Max(highest, values[ny * width + nx]);
        }
        return highest;
    }
}
