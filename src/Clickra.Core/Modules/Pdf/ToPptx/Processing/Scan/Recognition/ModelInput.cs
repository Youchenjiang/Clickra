using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;

/// <summary>Pictures in the number format the models expect: one plane per colour, blue first, from -1 to 1.</summary>
internal static class ModelInput
{
    /// <summary>Puts the picture at the left of a plane of the given width; the rest stays 0.</summary>
    public static float[] FromImage(ColorImage image, int width)
    {
        var values = new float[3 * width * image.Height];
        Fill(values, image, width);
        return values;
    }

    public static void Fill(Span<float> values, ColorImage image, int width)
    {
        int plane = width * image.Height;
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < Math.Min(width, image.Width); x++)
            {
                int from = (y * image.Width + x) * 3, to = y * width + x;
                for (int channel = 0; channel < 3; channel++)
                    values[(2 - channel) * plane + to] = image.Data[from + channel] / 127.5f - 1;
            }
        }
    }
}
