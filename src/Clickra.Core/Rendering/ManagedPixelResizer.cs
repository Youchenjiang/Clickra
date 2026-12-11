using System;

namespace Clickra.Core.Rendering;

/// <summary>
/// Deterministic pure-managed area-averaging downsampler operating on packed
/// 8-bit grayscale (1-channel) or RGB (3-channel) pixel buffers so all platforms
/// produce identical downsampled pixels for PDF image compression.
/// </summary>
internal static class ManagedPixelResizer
{
    public static byte[] ResizeArea(byte[] src, int srcW, int srcH, int dstW, int dstH, int channels)
    {
        if (srcW <= 0 || srcH <= 0 || dstW <= 0 || dstH <= 0)
            throw new ArgumentOutOfRangeException(nameof(dstW), "Image dimensions must be positive.");
        if (channels is not (1 or 3))
            throw new ArgumentOutOfRangeException(nameof(channels), "Supported channel counts are 1 and 3.");
        if (srcW == dstW && srcH == dstH)
        {
            var copy = new byte[src.Length];
            Buffer.BlockCopy(src, 0, copy, 0, src.Length);
            return copy;
        }

        // Separable 2-pass area filter: horizontal pass into float buffer, then vertical pass into byte[].
        var horiz = new double[checked(dstW * srcH * channels)];
        double scaleX = (double)srcW / dstW;
        double scaleY = (double)srcH / dstH;

        for (int dx = 0; dx < dstW; dx++)
        {
            double sx0 = dx * scaleX;
            double sx1 = (dx + 1) * scaleX;
            int ix0 = (int)Math.Floor(sx0);
            int ix1 = Math.Min(srcW - 1, (int)Math.Floor(sx1 - 1e-9));
            if (ix1 < ix0) ix1 = ix0;

            for (int y = 0; y < srcH; y++)
            {
                int srcRow = y * srcW * channels;
                int dstIdx = (y * dstW + dx) * channels;
                double wSum = 0;
                double c0 = 0, c1 = 0, c2 = 0;

                for (int sx = ix0; sx <= ix1; sx++)
                {
                    double overlap = Math.Min(sx + 1.0, sx1) - Math.Max(sx, sx0);
                    if (overlap <= 0) overlap = 1.0;
                    int sIdx = srcRow + sx * channels;
                    wSum += overlap;
                    c0 += src[sIdx] * overlap;
                    if (channels == 3)
                    {
                        c1 += src[sIdx + 1] * overlap;
                        c2 += src[sIdx + 2] * overlap;
                    }
                }

                double inv = wSum > 0 ? 1.0 / wSum : 1.0;
                horiz[dstIdx] = c0 * inv;
                if (channels == 3)
                {
                    horiz[dstIdx + 1] = c1 * inv;
                    horiz[dstIdx + 2] = c2 * inv;
                }
            }
        }

        var dst = new byte[checked(dstW * dstH * channels)];
        for (int dy = 0; dy < dstH; dy++)
        {
            double sy0 = dy * scaleY;
            double sy1 = (dy + 1) * scaleY;
            int iy0 = (int)Math.Floor(sy0);
            int iy1 = Math.Min(srcH - 1, (int)Math.Floor(sy1 - 1e-9));
            if (iy1 < iy0) iy1 = iy0;

            for (int dx = 0; dx < dstW; dx++)
            {
                int dstIdx = (dy * dstW + dx) * channels;
                double wSum = 0;
                double c0 = 0, c1 = 0, c2 = 0;

                for (int sy = iy0; sy <= iy1; sy++)
                {
                    double overlap = Math.Min(sy + 1.0, sy1) - Math.Max(sy, sy0);
                    if (overlap <= 0) overlap = 1.0;
                    int hIdx = (sy * dstW + dx) * channels;
                    wSum += overlap;
                    c0 += horiz[hIdx] * overlap;
                    if (channels == 3)
                    {
                        c1 += horiz[hIdx + 1] * overlap;
                        c2 += horiz[hIdx + 2] * overlap;
                    }
                }

                double inv = wSum > 0 ? 1.0 / wSum : 1.0;
                dst[dstIdx] = (byte)Math.Clamp((int)Math.Round(c0 * inv), 0, 255);
                if (channels == 3)
                {
                    dst[dstIdx + 1] = (byte)Math.Clamp((int)Math.Round(c1 * inv), 0, 255);
                    dst[dstIdx + 2] = (byte)Math.Clamp((int)Math.Round(c2 * inv), 0, 255);
                }
            }
        }

        return dst;
    }
}
