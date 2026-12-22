using System;
using System.Collections.Generic;
using System.IO;

namespace Clickra.Core.Rendering;

/// <summary>
/// Pure managed GIF89a encoder using a 6x6x6 RGB color cube (216 opaque entries)
/// plus a dedicated transparent palette slot (index 255) and standard LZW compression.
/// </summary>
internal static class ManagedGifEncoder
{
    private const int ColorTableEntries = 256;
    private const int TransparentIndex = 255;
    private const int MinCodeSize = 8;
    private const int ClearCode = 1 << MinCodeSize;
    private const int EndOfInfoCode = ClearCode + 1;
    private const int MaxCode = 4095;
    private const byte AlphaThreshold = 128;

    /// <summary>
    /// Encodes a BGRA32 pixel buffer as a single-frame GIF89a stream.
    /// Pixels with alpha below 128 are encoded as transparent (index 255).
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
        bool hasTransparency = QuantizeBgra32ToCube(bgra, width, height, stride, indices);

        // GIF89a Header
        output.Write("GIF89a"u8);

        // Logical Screen Descriptor
        WriteUInt16LE(output, (ushort)width);
        WriteUInt16LE(output, (ushort)height);
        output.WriteByte(0xF7); // GCT flag=1, color res=7 (8-bit), sort=0, size=7 (256 entries)
        output.WriteByte(hasTransparency ? (byte)TransparentIndex : (byte)0);
        output.WriteByte(0); // Pixel aspect ratio

        // Global Color Table (256 * 3 bytes)
        WriteGlobalColorTable(output);

        // Optional Graphic Control Extension for transparency
        if (hasTransparency)
        {
            output.Write([0x21, 0xF9, 0x04, 0x09, 0x00, 0x00, TransparentIndex, 0x00]);
        }

        // Image Descriptor
        output.WriteByte(0x2C);
        WriteUInt16LE(output, 0);
        WriteUInt16LE(output, 0);
        WriteUInt16LE(output, (ushort)width);
        WriteUInt16LE(output, (ushort)height);
        output.WriteByte(0); // No local color table

        // LZW Image Data
        output.WriteByte(MinCodeSize);
        WriteLzwSubBlocks(output, indices);
        output.WriteByte(0); // Block terminator

        // GIF Trailer
        output.WriteByte(0x3B);
    }

    private static bool QuantizeBgra32ToCube(
        ReadOnlySpan<byte> bgra, int width, int height, int stride, byte[] indices)
    {
        bool hasTransparency = false;
        int outIdx = 0;
        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            for (int x = 0; x < width; x++)
            {
                int off = rowStart + x * 4;
                byte a = bgra[off + 3];
                if (a < AlphaThreshold)
                {
                    indices[outIdx++] = TransparentIndex;
                    hasTransparency = true;
                }
                else
                {
                    int r = (bgra[off + 2] * 5 + 127) / 255;
                    int g = (bgra[off + 1] * 5 + 127) / 255;
                    int b = (bgra[off] * 5 + 127) / 255;
                    indices[outIdx++] = (byte)(r * 36 + g * 6 + b);
                }
            }
        }
        return hasTransparency;
    }

    private static void WriteGlobalColorTable(Stream output)
    {
        byte[] gct = new byte[ColorTableEntries * 3];
        int i = 0;
        for (int r = 0; r < 6; r++)
        {
            for (int g = 0; g < 6; g++)
            {
                for (int b = 0; b < 6; b++)
                {
                    gct[i++] = (byte)(r * 51);
                    gct[i++] = (byte)(g * 51);
                    gct[i++] = (byte)(b * 51);
                }
            }
        }
        output.Write(gct, 0, gct.Length);
    }

    private static void WriteUInt16LE(Stream output, ushort value)
    {
        output.WriteByte((byte)(value & 0xFF));
        output.WriteByte((byte)((value >> 8) & 0xFF));
    }

    private static void WriteLzwSubBlocks(Stream output, byte[] indices)
    {
        var writer = new LzwBitWriter(output);
        var dict = new Dictionary<int, int>(4096);
        int codeSize = MinCodeSize + 1;
        int nextCode = EndOfInfoCode + 1;

        writer.WriteBits(ClearCode, codeSize);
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
                    writer.WriteBits(ClearCode, codeSize);
                    dict.Clear();
                    codeSize = MinCodeSize + 1;
                    nextCode = EndOfInfoCode + 1;
                }
                prefix = k;
            }
        }

        writer.WriteBits(prefix, codeSize);
        writer.WriteBits(EndOfInfoCode, codeSize);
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
