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

    /// <summary>Source spans and overlap weights for every destination position along one axis.</summary>
    private readonly record struct AxisPlan(AxisSpan[] Spans, int[] Weights, int MaxSpan);

    /// <summary>Everything a strip needs that stays the same for the whole resize.</summary>
    private readonly record struct ResamplePlan(
        byte[] Src,
        byte[] Dst,
        int SrcW,
        int DstW,
        int DstH,
        int Channels,
        AxisPlan X,
        AxisPlan Y);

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
        var plan = new ResamplePlan(
            src, dst, srcW, dstW, dstH, channels, BuildAxisPlan(srcW, dstW), BuildAxisPlan(srcH, dstH));

        int stripCount = (dstH + StripRows - 1) / StripRows;
        if (stripCount > 1 && dstW * dstH >= 65_536)
        {
            var options = new ParallelOptions { CancellationToken = cancellationToken };
            Parallel.For(0, stripCount, options, s =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                ProcessStrip(s * StripRows, plan);
            });
        }
        else
        {
            for (int s = 0; s < stripCount; s++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ProcessStrip(s * StripRows, plan);
            }
        }

        return dst;
    }

    private static AxisPlan BuildAxisPlan(int srcLen, int dstLen)
    {
        double scale = (double)srcLen / dstLen;
        int maxSpan = Math.Max(1, (int)Math.Ceiling(scale) + 2);
        var spans = new AxisSpan[dstLen];
        var weights = new int[dstLen * maxSpan];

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

        return new AxisPlan(spans, weights, maxSpan);
    }

    private static void ProcessStrip(int dyStart, in ResamplePlan plan)
    {
        int dyEnd = Math.Min(plan.DstH, dyStart + StripRows);
        int syStart = plan.Y.Spans[dyStart].Start;
        int syEnd = plan.Y.Spans[dyEnd - 1].End;
        int stripSrcRows = syEnd - syStart + 1;
        int horizRowLen = plan.DstW * plan.Channels;
        int horizNeeded = stripSrcRows * horizRowLen;

        int[] horiz = ArrayPool<int>.Shared.Rent(horizNeeded);
        try
        {
            for (int sy = syStart; sy <= syEnd; sy++)
            {
                int hRowOffset = (sy - syStart) * horizRowLen;
                if (plan.Channels == 1)
                    ResampleHorizontalGray(sy, horiz, hRowOffset, plan);
                else
                    ResampleHorizontalRgb(sy, horiz, hRowOffset, plan);
            }

            for (int dy = dyStart; dy < dyEnd; dy++)
            {
                if (plan.Channels == 1)
                    ResampleVerticalGray(dy, horiz, syStart, plan);
                else
                    ResampleVerticalRgb(dy, horiz, syStart, plan);
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(horiz);
        }
    }

    private static void ResampleHorizontalGray(int sy, int[] horiz, int hRowOffset, in ResamplePlan plan)
    {
        byte[] src = plan.Src;
        int[] xWeights = plan.X.Weights;
        int sRowOffset = sy * plan.SrcW;
        for (int dx = 0; dx < plan.DstW; dx++)
        {
            AxisSpan span = plan.X.Spans[dx];
            int wBase = dx * plan.X.MaxSpan;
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
    }

    private static void ResampleHorizontalRgb(int sy, int[] horiz, int hRowOffset, in ResamplePlan plan)
    {
        byte[] src = plan.Src;
        int[] xWeights = plan.X.Weights;
        int sRowOffset = sy * plan.SrcW * 3;
        for (int dx = 0; dx < plan.DstW; dx++)
        {
            AxisSpan span = plan.X.Spans[dx];
            int wBase = dx * plan.X.MaxSpan;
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

    /// <summary>Weights of one destination row, with the divisor and rounding half that turn a sum back into a byte.</summary>
    private readonly record struct RowBlend(int WeightBase, int Count, int FirstHorizRow, long Denominator)
    {
        public long Half => Denominator >> 1;

        public byte ToByte(long sum) => (byte)Math.Clamp((int)((sum + Half) / Denominator), 0, 255);
    }

    private static RowBlend BuildRowBlend(int dy, int syStart, in AxisPlan y)
    {
        AxisSpan span = y.Spans[dy];
        int weightBase = dy * y.MaxSpan;
        int count = span.End - span.Start + 1;
        int wSum = 0;
        for (int k = 0; k < count; k++)
            wSum += y.Weights[weightBase + k];
        return new RowBlend(weightBase, count, span.Start - syStart, (long)wSum << HorizFracBits);
    }

    private static void ResampleVerticalGray(int dy, int[] horiz, int syStart, in ResamplePlan plan)
    {
        RowBlend blend = BuildRowBlend(dy, syStart, plan.Y);
        int[] yWeights = plan.Y.Weights;
        int rowLen = plan.DstW;
        int dRowOffset = dy * rowLen;
        for (int dx = 0; dx < rowLen; dx++)
        {
            long acc = 0;
            for (int k = 0; k < blend.Count; k++)
                acc += (long)horiz[(blend.FirstHorizRow + k) * rowLen + dx] * yWeights[blend.WeightBase + k];
            plan.Dst[dRowOffset + dx] = blend.ToByte(acc);
        }
    }

    private static void ResampleVerticalRgb(int dy, int[] horiz, int syStart, in ResamplePlan plan)
    {
        RowBlend blend = BuildRowBlend(dy, syStart, plan.Y);
        byte[] dst = plan.Dst;
        int[] yWeights = plan.Y.Weights;
        int rowLen = plan.DstW * 3;
        int dRowOffset = dy * rowLen;
        for (int xOff = 0; xOff < rowLen; xOff += 3)
        {
            long c0 = 0, c1 = 0, c2 = 0;
            for (int k = 0; k < blend.Count; k++)
            {
                int w = yWeights[blend.WeightBase + k];
                int hIdx = (blend.FirstHorizRow + k) * rowLen + xOff;
                c0 += (long)horiz[hIdx] * w;
                c1 += (long)horiz[hIdx + 1] * w;
                c2 += (long)horiz[hIdx + 2] * w;
            }
            int dIdx = dRowOffset + xOff;
            dst[dIdx] = blend.ToByte(c0);
            dst[dIdx + 1] = blend.ToByte(c1);
            dst[dIdx + 2] = blend.ToByte(c2);
        }
    }
}
