using System;
using System.Collections.Generic;
using System.IO;

namespace Clickra.Core.Rendering;

/// <summary>
/// Pure managed GIF89a encoder with exact palettes for low-color images (lossless)
/// and Median-Cut adaptive palettes (15-bit RGB histogram) for continuous-tone images.
/// </summary>
internal static class ManagedGifEncoder
{
    private const int MaxPaletteSize = 256;
    private const int MinCodeSize = 8;
    private const int ClearCode = 1 << MinCodeSize;
    private const int EndOfInfoCode = ClearCode + 1;
    private const int MaxCode = 4095;
    private const byte AlphaThreshold = 128;

    /// <summary>
    /// Encodes a BGRA32 pixel buffer as a single-frame GIF89a stream.
    /// Pixels with alpha below 128 are encoded as transparent.
    /// </summary>
    public static void EncodeBgra32(Stream output, ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (width is <= 0 or > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (height is <= 0 or > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(height));
        if (stride < width * 4)
            throw new ArgumentOutOfRangeException(nameof(stride));
        if (bgra.Length < stride * height)
            throw new ArgumentException("Pixel buffer is smaller than stride * height.", nameof(bgra));

        byte[] indices = new byte[width * height];
        PaletteResult palResult = BuildPaletteAndIndices(bgra, width, height, stride, indices);
        uint[] palette = palResult.Palette;
        bool hasTransparency = palResult.HasTransparency;
        int transparentIndex = palResult.TransparentIndex;
        int gctSizeBits = palResult.GctSizeBits;
        int gctEntries = 1 << (gctSizeBits + 1);

        // GIF89a Header
        output.Write("GIF89a"u8);

        // Logical Screen Descriptor
        WriteUInt16LE(output, (ushort)width);
        WriteUInt16LE(output, (ushort)height);
        output.WriteByte((byte)(0xF0 | gctSizeBits)); // GCT flag=1, color res=7 (8-bit), sort=0, size
        output.WriteByte(hasTransparency ? (byte)transparentIndex : (byte)0);
        output.WriteByte(0); // Pixel aspect ratio

        // Global Color Table
        byte[] gct = new byte[gctEntries * 3];
        int copyCount = Math.Min(palette.Length, gctEntries);
        for (int i = 0; i < copyCount; i++)
        {
            uint rgb = palette[i];
            int off = i * 3;
            gct[off] = (byte)((rgb >> 16) & 0xFF);
            gct[off + 1] = (byte)((rgb >> 8) & 0xFF);
            gct[off + 2] = (byte)(rgb & 0xFF);
        }
        output.Write(gct, 0, gct.Length);

        // Optional Graphic Control Extension for transparency
        if (hasTransparency)
        {
            output.Write([0x21, 0xF9, 0x04, 0x09, 0x00, 0x00, (byte)transparentIndex, 0x00]);
        }

        // Image Descriptor
        output.WriteByte(0x2C);
        WriteUInt16LE(output, 0);
        WriteUInt16LE(output, 0);
        WriteUInt16LE(output, (ushort)width);
        WriteUInt16LE(output, (ushort)height);
        output.WriteByte(0); // No local color table

        // LZW Image Data (use minCodeSize = max(2, gctSizeBits + 1))
        int minCodeSize = Math.Max(2, gctSizeBits + 1);
        output.WriteByte((byte)minCodeSize);
        WriteLzwSubBlocks(output, indices, minCodeSize);
        output.WriteByte(0); // Block terminator

        // GIF Trailer
        output.WriteByte(0x3B);
    }

    private readonly record struct PaletteResult(uint[] Palette, bool HasTransparency, int TransparentIndex, int GctSizeBits);

    private static PaletteResult BuildPaletteAndIndices(
        ReadOnlySpan<byte> bgra,
        int width,
        int height,
        int stride,
        byte[] indices)
    {
        bool hasTransparency = TryCollectExactColors(bgra, width, height, stride, out Dictionary<uint, byte> exactMap, out bool exceededExact);
        int maxOpaque = hasTransparency ? MaxPaletteSize - 1 : MaxPaletteSize;

        if (!exceededExact && exactMap.Count <= maxOpaque)
        {
            uint[] exactPalette = new uint[exactMap.Count + (hasTransparency ? 1 : 0)];
            foreach (var kv in exactMap)
            {
                exactPalette[kv.Value] = kv.Key;
            }
            int exactTransparentIndex = hasTransparency ? exactMap.Count : 0;
            int exactGctBits = ComputeGctSizeBits(exactPalette.Length);
            MapExactPixels(bgra, width, height, stride, exactMap, (byte)exactTransparentIndex, indices);
            return new PaletteResult(exactPalette, hasTransparency, exactTransparentIndex, exactGctBits);
        }

        // Adaptive Median-Cut palette using a 15-bit (32x32x32) histogram.
        uint[] adaptive = BuildMedianCutPalette(bgra, width, height, stride, maxOpaque);
        int transparentIndex = hasTransparency ? adaptive.Length : 0;
        int totalEntries = adaptive.Length + (hasTransparency ? 1 : 0);
        uint[] fullPalette = new uint[totalEntries];
        Array.Copy(adaptive, fullPalette, adaptive.Length);
        int gctSizeBits = ComputeGctSizeBits(totalEntries);
        MapNearestPixels(bgra, width, height, stride, adaptive, (byte)transparentIndex, indices);
        return new PaletteResult(fullPalette, hasTransparency, transparentIndex, gctSizeBits);
    }

    private static bool TryCollectExactColors(
        ReadOnlySpan<byte> bgra, int width, int height, int stride,
        out Dictionary<uint, byte> exactMap, out bool exceededExact)
    {
        bool hasTransparency = false;
        exactMap = new Dictionary<uint, byte>(256);
        exceededExact = false;

        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            for (int x = 0; x < width; x++)
            {
                int off = rowStart + x * 4;
                if (bgra[off + 3] < AlphaThreshold)
                {
                    hasTransparency = true;
                    continue;
                }
                if (exceededExact)
                    continue;
                uint rgb = ((uint)bgra[off + 2] << 16) | ((uint)bgra[off + 1] << 8) | bgra[off];
                RegisterExactColor(exactMap, rgb, hasTransparency, ref exceededExact);
            }
        }
        return hasTransparency;
    }

    private static void RegisterExactColor(Dictionary<uint, byte> exactMap, uint rgb, bool hasTransparency, ref bool exceededExact)
    {
        if (exactMap.ContainsKey(rgb))
            return;
        int limit = hasTransparency ? MaxPaletteSize - 1 : MaxPaletteSize;
        if (exactMap.Count >= limit)
            exceededExact = true;
        else
            exactMap[rgb] = (byte)exactMap.Count;
    }

    private static void MapExactPixels(
        ReadOnlySpan<byte> bgra, int width, int height, int stride,
        Dictionary<uint, byte> exactMap, byte transparentIndex, byte[] indices)
    {
        int outIdx = 0;
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            for (int x = 0; x < width; x++)
            {
                int off = rowStart + x * 4;
                if (bgra[off + 3] < AlphaThreshold)
                {
                    indices[outIdx++] = transparentIndex;
                }
                else
                {
                    uint rgb = ((uint)bgra[off + 2] << 16) | ((uint)bgra[off + 1] << 8) | bgra[off];
                    indices[outIdx++] = exactMap[rgb];
                }
            }
        }
    }

    private static void MapNearestPixels(
        ReadOnlySpan<byte> bgra, int width, int height, int stride,
        uint[] palette, byte transparentIndex, byte[] indices)
    {
        byte[] cache = new byte[32768];
        bool[] cached = new bool[32768];
        int outIdx = 0;
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            for (int x = 0; x < width; x++)
            {
                int off = rowStart + x * 4;
                if (bgra[off + 3] < AlphaThreshold)
                {
                    indices[outIdx++] = transparentIndex;
                    continue;
                }
                int r = bgra[off + 2];
                int g = bgra[off + 1];
                int b = bgra[off];
                int key = ((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3);
                if (!cached[key])
                {
                    cache[key] = FindNearestColor(palette, r, g, b);
                    cached[key] = true;
                }
                indices[outIdx++] = cache[key];
            }
        }
    }

    private static byte FindNearestColor(uint[] palette, int r, int g, int b)
    {
        int bestIdx = 0;
        int bestDist = int.MaxValue;
        for (int i = 0; i < palette.Length; i++)
        {
            uint rgb = palette[i];
            int dr = r - (int)((rgb >> 16) & 0xFF);
            int dg = g - (int)((rgb >> 8) & 0xFF);
            int db = b - (int)(rgb & 0xFF);
            int dist = dr * dr + dg * dg + db * db;
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx = i;
                if (dist == 0)
                    break;
            }
        }
        return (byte)bestIdx;
    }

    private static uint[] BuildMedianCutPalette(
        ReadOnlySpan<byte> bgra, int width, int height, int stride, int targetCount)
    {
        List<(int Key, int Count)> items = BuildHistogramItems(bgra, width, height, stride);
        if (items.Count == 0)
            return [0];

        var boxes = new List<ColorBox> { new(items) };
        SplitBoxesToTarget(boxes, targetCount);

        uint[] palette = new uint[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
        {
            palette[i] = boxes[i].AverageRgb();
        }
        return palette;
    }

    private static List<(int Key, int Count)> BuildHistogramItems(ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        int[] hist = new int[32768];
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            for (int x = 0; x < width; x++)
            {
                int off = rowStart + x * 4;
                if (bgra[off + 3] < AlphaThreshold)
                    continue;
                int key = ((bgra[off + 2] >> 3) << 10) | ((bgra[off + 1] >> 3) << 5) | (bgra[off] >> 3);
                hist[key]++;
            }
        }

        var items = new List<(int Key, int Count)>();
        for (int i = 0; i < hist.Length; i++)
        {
            if (hist[i] > 0)
                items.Add((i, hist[i]));
        }
        return items;
    }

    private static void SplitBoxesToTarget(List<ColorBox> boxes, int targetCount)
    {
        while (boxes.Count < targetCount)
        {
            int bestIdx = FindLargestRangeBoxIndex(boxes);
            if (bestIdx < 0)
                break;

            ColorBox toSplit = boxes[bestIdx];
            boxes.RemoveAt(bestIdx);
            (ColorBox a, ColorBox b) = toSplit.Split();
            boxes.Add(a);
            boxes.Add(b);
        }
    }

    private static int FindLargestRangeBoxIndex(List<ColorBox> boxes)
    {
        int bestIdx = -1;
        int bestRange = 0;
        for (int i = 0; i < boxes.Count; i++)
        {
            if (boxes[i].Items.Count > 1 && boxes[i].MaxRange > bestRange)
            {
                bestRange = boxes[i].MaxRange;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private sealed class ColorBox
    {
        public List<(int Key, int Count)> Items { get; }
        public int MaxRange { get; }
        private readonly int _longestAxis;

        public ColorBox(List<(int Key, int Count)> items)
        {
            Items = items;
            int minR = 31, maxR = 0, minG = 31, maxG = 0, minB = 31, maxB = 0;
            foreach (var (key, _) in items)
            {
                int r = (key >> 10) & 31;
                int g = (key >> 5) & 31;
                int b = key & 31;
                if (r < minR) minR = r;
                if (r > maxR) maxR = r;
                if (g < minG) minG = g;
                if (g > maxG) maxG = g;
                if (b < minB) minB = b;
                if (b > maxB) maxB = b;
            }
            int rangeR = maxR - minR;
            int rangeG = maxG - minG;
            int rangeB = maxB - minB;
            if (rangeR >= rangeG && rangeR >= rangeB)
            {
                MaxRange = rangeR;
                _longestAxis = 0;
            }
            else if (rangeG >= rangeB)
            {
                MaxRange = rangeG;
                _longestAxis = 1;
            }
            else
            {
                MaxRange = rangeB;
                _longestAxis = 2;
            }
        }

        public (ColorBox, ColorBox) Split()
        {
            int axis = _longestAxis;
            Items.Sort((a, b) => GetChannel(a.Key, axis).CompareTo(GetChannel(b.Key, axis)));
            int total = 0;
            foreach (var (_, c) in Items) total += c;
            int half = total / 2;
            int acc = 0;
            int splitIdx = 1;
            for (int i = 0; i < Items.Count - 1; i++)
            {
                acc += Items[i].Count;
                if (acc >= half)
                {
                    splitIdx = i + 1;
                    break;
                }
            }
            var left = Items.GetRange(0, splitIdx);
            var right = Items.GetRange(splitIdx, Items.Count - splitIdx);
            return (new ColorBox(left), new ColorBox(right));
        }

        public uint AverageRgb()
        {
            long sumR = 0, sumG = 0, sumB = 0, total = 0;
            foreach (var (key, count) in Items)
            {
                int r = ((key >> 10) & 31) * 255 / 31;
                int g = ((key >> 5) & 31) * 255 / 31;
                int b = (key & 31) * 255 / 31;
                sumR += (long)r * count;
                sumG += (long)g * count;
                sumB += (long)b * count;
                total += count;
            }
            if (total == 0) return 0;
            return ((uint)(sumR / total) << 16) | ((uint)(sumG / total) << 8) | (uint)(sumB / total);
        }

        private static int GetChannel(int key, int axis) => axis switch
        {
            0 => (key >> 10) & 31,
            1 => (key >> 5) & 31,
            _ => key & 31,
        };
    }

    private static int ComputeGctSizeBits(int colorCount)
    {
        int size = 2;
        int bits = 0;
        while (size < colorCount && bits < 7)
        {
            size <<= 1;
            bits++;
        }
        return bits;
    }

    private static void WriteUInt16LE(Stream output, ushort value)
    {
        output.WriteByte((byte)(value & 0xFF));
        output.WriteByte((byte)((value >> 8) & 0xFF));
    }

    private static void WriteLzwSubBlocks(Stream output, byte[] indices, int minCodeSize)
    {
        int clearCode = 1 << minCodeSize;
        int endOfInfoCode = clearCode + 1;
        var writer = new LzwBitWriter(output);
        var dict = new Dictionary<int, int>(4096);
        int codeSize = minCodeSize + 1;
        int nextCode = endOfInfoCode + 1;

        writer.WriteBits(clearCode, codeSize);
        int prefix = indices[0];

        for (int i = 1; i < indices.Length; i++)
        {
            int k = indices[i];
            int key = (prefix << 8) | k;
            if (dict.TryGetValue(key, out int existing))
            {
                prefix = existing;
            }
            else
            {
                writer.WriteBits(prefix, codeSize);
                if (nextCode <= MaxCode)
                {
                    dict[key] = nextCode++;
                    if (nextCode > (1 << codeSize) && codeSize < 12)
                        codeSize++;
                }
                else
                {
                    writer.WriteBits(clearCode, codeSize);
                    dict.Clear();
                    codeSize = minCodeSize + 1;
                    nextCode = endOfInfoCode + 1;
                }
                prefix = k;
            }
        }

        writer.WriteBits(prefix, codeSize);
        writer.WriteBits(endOfInfoCode, codeSize);
        writer.Flush();
    }

    private sealed class LzwBitWriter(Stream output)
    {
        private readonly byte[] _block = new byte[255];
        private int _blockLen;
        private int _bitBuffer;
        private int _bitCount;

        public void WriteBits(int code, int bitLength)
        {
            _bitBuffer |= code << _bitCount;
            _bitCount += bitLength;
            while (_bitCount >= 8)
            {
                EmitByte((byte)(_bitBuffer & 0xFF));
                _bitBuffer >>= 8;
                _bitCount -= 8;
            }
        }

        public void Flush()
        {
            if (_bitCount > 0)
            {
                EmitByte((byte)(_bitBuffer & 0xFF));
                _bitBuffer = 0;
                _bitCount = 0;
            }
            if (_blockLen > 0)
            {
                output.WriteByte((byte)_blockLen);
                output.Write(_block, 0, _blockLen);
                _blockLen = 0;
            }
        }

        private void EmitByte(byte b)
        {
            _block[_blockLen++] = b;
            if (_blockLen == _block.Length)
            {
                output.WriteByte((byte)_blockLen);
                output.Write(_block, 0, _blockLen);
                _blockLen = 0;
            }
        }
    }
}
