using System;
using System.Buffers;
using System.Threading;
using System.Threading.Tasks;

namespace Clickra.Core.Rendering;

/// <summary>
/// Deterministic pure-managed area-averaging downsampler operating on packed
/// 8-bit grayscale (1-channel) or RGB (3-channel) pixel buffers using fixed-point
/// integer arithmetic and strip-based parallel passes for low memory and high speed.
/// </summary>
internal static class ManagedPixelResizer
{
    private const int WeightScale = 1024; // Q10 overlap weights
    private const int HorizFracBits = 8;  // Q8 intermediate horizontal precision
    private const int StripRows = 32;

    private readonly record struct AxisSpan(int Start, int End, int InvScaleQ20);

    public static byte[] ResizeArea(
        byte[] src,
        int srcW,
        int srcH,
        int dstW,
        int dstH,
        int channels,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (srcW <= 0 || srcH <= 0 || dstW <= 0 || dstH <= 0)
            throw new ArgumentOutOfRangeException(nameof(dstW), "Image dimensions must be positive.");
        if (channels is not (1 or 3))
            throw new ArgumentOutOfRangeException(nameof(channels), "Supported channel counts are 1 and 3.");
        if (srcW == dstW && srcH == dstH)
        {
            var copy = new byte[src.Length];
            Array.Copy(src, copy, src.Length);
            return copy;
        }

        var dst = new byte[checked(dstW * dstH * channels)];
        AxisSpan[] xSpans = BuildSpans(srcW, dstW, out int[] xWeights, out int maxXSpan);
        AxisSpan[] ySpans = BuildSpans(srcH, dstH, out int[] yWeights, out int maxYSpan);

        int stripCount = (dstH + StripRows - 1) / StripRows;
        if (stripCount > 1 && dstW * dstH >= 65_536)
        {
            var options = new ParallelOptions { CancellationToken = cancellationToken };
            Parallel.For(0, stripCount, options, s =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ProcessStrip(src, dst, srcW, dstW, dstH, channels, xSpans, xWeights, maxXSpan, ySpans, yWeights, maxYSpan, s * StripRows);
            });
        }
        else
        {
            for (int s = 0; s < stripCount; s++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ProcessStrip(src, dst, srcW, dstW, dstH, channels, xSpans, xWeights, maxXSpan, ySpans, yWeights, maxYSpan, s * StripRows);
            }
        }

        return dst;
    }

    private static AxisSpan[] BuildSpans(int srcLen, int dstLen, out int[] weights, out int maxSpan)
    {
        double scale = (double)srcLen / dstLen;
        maxSpan = Math.Max(1, (int)Math.Ceiling(scale) + 2);
        var spans = new AxisSpan[dstLen];
        weights = new int[dstLen * maxSpan];

        for (int d = 0; d < dstLen; d++)
        {
            double s0 = d * scale;
            double s1 = (d + 1) * scale;
            int i0 = (int)Math.Floor(s0);
            int i1 = Math.Max(i0, Math.Min(srcLen - 1, (int)Math.Floor(s1 - 1e-9)));
            int wBase = d * maxSpan;
            int wSum = 0;
            int count = i1 - i0 + 1;
            if (count > maxSpan)
            {
                i1 = i0 + maxSpan - 1;
                count = maxSpan;
            }

            for (int k = 0; k < count; k++)
            {
                int si = i0 + k;
                double overlap = Math.Min(si + 1.0, s1) - Math.Max(si, s0);
                int w = Math.Max(1, (int)Math.Round((overlap > 0 ? overlap : 1.0) * WeightScale));
                weights[wBase + k] = w;
                wSum += w;
            }

            int invQ20 = wSum > 0 ? (1 << 20) / wSum : (1 << 20);
            spans[d] = new AxisSpan(i0, i1, invQ20);
        }

        return spans;
    }

    private static void ProcessStrip(
        byte[] src,
        byte[] dst,
        int srcW,
        int dstW,
        int dstH,
        int channels,
        AxisSpan[] xSpans,
        int[] xWeights,
        int maxXSpan,
        AxisSpan[] ySpans,
        int[] yWeights,
        int maxYSpan,
        int dyStart)
    {
        int dyEnd = Math.Min(dstH, dyStart + StripRows);
        int syStart = ySpans[dyStart].Start;
        int syEnd = ySpans[dyEnd - 1].End;
        int stripSrcRows = syEnd - syStart + 1;
        int horizRowLen = dstW * channels;
        int horizNeeded = stripSrcRows * horizRowLen;

        int[] horiz = ArrayPool<int>.Shared.Rent(horizNeeded);
        try
        {
            for (int sy = syStart; sy <= syEnd; sy++)
            {
                int hRowOffset = (sy - syStart) * horizRowLen;
                int sRowOffset = sy * srcW * channels;
                ResampleHorizontalRow(src, sRowOffset, horiz, hRowOffset, dstW, channels, xSpans, xWeights, maxXSpan);
            }

            for (int dy = dyStart; dy < dyEnd; dy++)
            {
                ResampleVerticalRow(horiz, syStart, horizRowLen, dst, dy * horizRowLen, dstW, channels, ySpans[dy], yWeights, dy * maxYSpan);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(horiz);
        }
    }

    private static void ResampleHorizontalRow(
        byte[] src,
        int sRowOffset,
        int[] horiz,
        int hRowOffset,
        int dstW,
        int channels,
        AxisSpan[] xSpans,
        int[] xWeights,
        int maxXSpan)
    {
        if (channels == 1)
        {
            for (int dx = 0; dx < dstW; dx++)
            {
                AxisSpan span = xSpans[dx];
                int wBase = dx * maxXSpan;
                long acc = 0;
                int wSum = 0;
                for (int sx = span.Start, k = 0; sx <= span.End; sx++, k++)
                {
                    int w = xWeights[wBase + k];
                    acc += (long)src[sRowOffset + sx] * w;
                    wSum += w;
                }
                horiz[hRowOffset + dx] = wSum > 0 ? (int)((acc << HorizFracBits) / wSum) : 0;
            }
            return;
        }

        for (int dx = 0; dx < dstW; dx++)
        {
            AxisSpan span = xSpans[dx];
            int wBase = dx * maxXSpan;
            long c0 = 0, c1 = 0, c2 = 0;
            int wSum = 0;
            for (int sx = span.Start, k = 0; sx <= span.End; sx++, k++)
            {
                int w = xWeights[wBase + k];
                int sIdx = sRowOffset + sx * 3;
                c0 += (long)src[sIdx] * w;
                c1 += (long)src[sIdx + 1] * w;
                c2 += (long)src[sIdx + 2] * w;
                wSum += w;
            }

            int dIdx = hRowOffset + dx * 3;
            if (wSum > 0)
            {
                horiz[dIdx] = (int)((c0 << HorizFracBits) / wSum);
                horiz[dIdx + 1] = (int)((c1 << HorizFracBits) / wSum);
                horiz[dIdx + 2] = (int)((c2 << HorizFracBits) / wSum);
            }
        }
    }

    private static void ResampleVerticalRow(
        int[] horiz,
        int syStart,
        int horizRowLen,
        byte[] dst,
        int dRowOffset,
        int dstW,
        int channels,
        AxisSpan ySpan,
        int[] yWeights,
        int yWBase)
    {
        int wSum = 0;
        int count = ySpan.End - ySpan.Start + 1;
        for (int k = 0; k < count; k++)
            wSum += yWeights[yWBase + k];
        long denom = (long)wSum << HorizFracBits;
        long half = denom >> 1;

        if (channels == 1)
        {
            for (int dx = 0; dx < dstW; dx++)
            {
                long acc = 0;
                for (int k = 0; k < count; k++)
                {
                    int hIdx = (ySpan.Start + k - syStart) * horizRowLen + dx;
                    acc += (long)horiz[hIdx] * yWeights[yWBase + k];
                }
                int val = denom > 0 ? (int)((acc + half) / denom) : 0;
                dst[dRowOffset + dx] = (byte)Math.Clamp(val, 0, 255);
            }
            return;
        }

        for (int dx = 0; dx < dstW; dx++)
        {
            long c0 = 0, c1 = 0, c2 = 0;
            int xOff = dx * 3;
            for (int k = 0; k < count; k++)
            {
                int w = yWeights[yWBase + k];
                int hIdx = (ySpan.Start + k - syStart) * horizRowLen + xOff;
                c0 += (long)horiz[hIdx] * w;
                c1 += (long)horiz[hIdx + 1] * w;
                c2 += (long)horiz[hIdx + 2] * w;
            }
            int dIdx = dRowOffset + xOff;
            if (denom > 0)
            {
                dst[dIdx] = (byte)Math.Clamp((int)((c0 + half) / denom), 0, 255);
                dst[dIdx + 1] = (byte)Math.Clamp((int)((c1 + half) / denom), 0, 255);
                dst[dIdx + 2] = (byte)Math.Clamp((int)((c2 + half) / denom), 0, 255);
            }
        }
    }
}
