namespace Clickra.Core.Rendering;

/// <summary>
/// Shared pixel row conversion helpers between Skia and Windows bitmap services.
/// </summary>
internal static class BitmapPixelHelper
{
    public static void PackRowToBgra32(byte[] pixels, int srcRow, int width, int channels, byte[] row)
    {
        for (int x = 0; x < width; x++)
        {
            int dst = x * 4;
            int src = srcRow + x * channels;
            if (channels == 1)
            {
                byte g = pixels[src];
                row[dst] = g;
                row[dst + 1] = g;
                row[dst + 2] = g;
                row[dst + 3] = 255;
            }
            else if (channels == 3)
            {
                row[dst] = pixels[src + 2];
                row[dst + 1] = pixels[src + 1];
                row[dst + 2] = pixels[src];
                row[dst + 3] = 255;
            }
            else
            {
                row[dst] = pixels[src + 2];
                row[dst + 1] = pixels[src + 1];
                row[dst + 2] = pixels[src];
                row[dst + 3] = pixels[src + 3];
            }
        }
    }

    public static void UnpackBgra32Row(byte[] row, byte[] output, int dstRow, int width, int channels)
    {
        for (int x = 0; x < width; x++)
        {
            int off = x * 4;
            if (channels == 1)
            {
                output[dstRow + x] = (byte)((row[off + 2] * 299 + row[off + 1] * 587 + row[off] * 114 + 500) / 1000);
            }
            else
            {
                int dst = dstRow + x * 3;
                output[dst] = row[off + 2];
                output[dst + 1] = row[off + 1];
                output[dst + 2] = row[off];
            }
        }
    }
}
