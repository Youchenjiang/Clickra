using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Clickra.Core.Rendering;

/// <summary>
/// Embeds physical DPI metadata into encoded PNG (<c>pHYs</c>), JPEG (<c>JFIF APP0</c>),
/// and WebP (<c>VP8X + EXIF</c>) byte streams so all platforms emit consistent resolution tags.
/// </summary>
internal static class ImageDpiMetadataHelper
{
    private const double InchesPerMeter = 1.0 / 0.0254; // 39.37007874015748

    public static byte[] ApplyDpiMetadata(byte[] encodedBytes, ClickraImageFormat format, double horizontalDpi, double verticalDpi)
    {
        if (encodedBytes is null || encodedBytes.Length == 0 || horizontalDpi <= 0 || verticalDpi <= 0)
        {
            return encodedBytes ?? Array.Empty<byte>();
        }

        return format switch
        {
            ClickraImageFormat.Png => WritePngPhysChunk(encodedBytes, horizontalDpi, verticalDpi),
            ClickraImageFormat.Jpeg => WriteJpegJfifDensity(encodedBytes, horizontalDpi, verticalDpi),
            ClickraImageFormat.Webp => WriteWebpExifDpi(encodedBytes, horizontalDpi, verticalDpi),
            _ => encodedBytes,
        };
    }

    public static byte[] WritePngPhysChunk(byte[] pngBytes, double horizontalDpi, double verticalDpi)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (pngBytes.Length < 33 || !pngBytes.AsSpan(0, 8).SequenceEqual(signature))
        {
            return pngBytes;
        }

        uint pxPerMeterX = (uint)Math.Max(1, Math.Round(horizontalDpi * InchesPerMeter));
        uint pxPerMeterY = (uint)Math.Max(1, Math.Round(verticalDpi * InchesPerMeter));

        byte[] payload = new byte[9];
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(0, 4), pxPerMeterX);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(4, 4), pxPerMeterY);
        payload[8] = 1; // unit: meter

        byte[] chunk = BuildPngChunk("pHYs"u8, payload);

        int pos = 8;
        int insertPos = -1;
        while (pos + 12 <= pngBytes.Length)
        {
            uint len = BinaryPrimitives.ReadUInt32BigEndian(pngBytes.AsSpan(pos, 4));
            if (pos + 12 + len > pngBytes.Length)
            {
                break;
            }

            ReadOnlySpan<byte> type = pngBytes.AsSpan(pos + 4, 4);
            if (type.SequenceEqual("pHYs"u8) && len == 9)
            {
                byte[] updated = (byte[])pngBytes.Clone();
                chunk.CopyTo(updated, pos);
                return updated;
            }

            if (insertPos < 0 && type.SequenceEqual("IHDR"u8))
            {
                insertPos = pos + 12 + (int)len;
            }

            pos += 12 + (int)len;
            if (type.SequenceEqual("IEND"u8))
            {
                break;
            }
        }

        if (insertPos < 0)
        {
            return pngBytes;
        }

        byte[] result = new byte[pngBytes.Length + chunk.Length];
        Buffer.BlockCopy(pngBytes, 0, result, 0, insertPos);
        Buffer.BlockCopy(chunk, 0, result, insertPos, chunk.Length);
        Buffer.BlockCopy(pngBytes, insertPos, result, insertPos + chunk.Length, pngBytes.Length - insertPos);
        return result;
    }

    public static byte[] WriteJpegJfifDensity(byte[] jpegBytes, double horizontalDpi, double verticalDpi)
    {
        if (jpegBytes.Length < 4 || jpegBytes[0] != 0xFF || jpegBytes[1] != 0xD8)
        {
            return jpegBytes;
        }

        ushort xDensity = (ushort)Math.Clamp(Math.Round(horizontalDpi), 1, 65535);
        ushort yDensity = (ushort)Math.Clamp(Math.Round(verticalDpi), 1, 65535);

        byte[]? updated = TryUpdateExistingJfif(jpegBytes, xDensity, yDensity);
        if (updated is not null)
        {
            return updated;
        }

        // Insert APP0 JFIF segment immediately after SOI (0xFF 0xD8).
        byte[] app0 = new byte[18];
        app0[0] = 0xFF;
        app0[1] = 0xE0;
        BinaryPrimitives.WriteUInt16BigEndian(app0.AsSpan(2, 2), 16);
        "JFIF\0"u8.CopyTo(app0.AsSpan(4, 5));
        app0[9] = 1;  // major version
        app0[10] = 1; // minor version
        app0[11] = 1; // dots per inch
        BinaryPrimitives.WriteUInt16BigEndian(app0.AsSpan(12, 2), xDensity);
        BinaryPrimitives.WriteUInt16BigEndian(app0.AsSpan(14, 2), yDensity);
        app0[16] = 0; // Xthumbnail
        app0[17] = 0; // Ythumbnail

        byte[] result = new byte[jpegBytes.Length + app0.Length];
        result[0] = jpegBytes[0];
        result[1] = jpegBytes[1];
        Buffer.BlockCopy(app0, 0, result, 2, app0.Length);
        Buffer.BlockCopy(jpegBytes, 2, result, 2 + app0.Length, jpegBytes.Length - 2);
        return result;
    }

    public static byte[] WriteWebpExifDpi(byte[] webpBytes, double horizontalDpi, double verticalDpi)
    {
        if (webpBytes.Length < 20 ||
            !webpBytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !webpBytes.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            return webpBytes;
        }

        byte[] exifPayload = BuildTiffExifDpiPayload(horizontalDpi, verticalDpi);
        int paddedExifLen = exifPayload.Length + (exifPayload.Length & 1);

        bool hasVp8X = webpBytes.AsSpan(12, 4).SequenceEqual("VP8X"u8) && webpBytes.Length >= 30;
        ScanWebpChunks(webpBytes, out bool hasExif, out int width, out int height, out bool hasAlpha);

        if (hasExif)
        {
            return webpBytes;
        }

        using var ms = new MemoryStream(webpBytes.Length + 18 + 8 + paddedExifLen);
        ms.Write("RIFF"u8);
        ms.Write(new byte[4]); // placeholder for RIFF size
        ms.Write("WEBP"u8);

        if (hasVp8X)
        {
            ms.Write(webpBytes, 12, webpBytes.Length - 12);
        }
        else
        {
            if (width <= 0 || height <= 0)
            {
                return webpBytes;
            }

            byte[] vp8x = new byte[18];
            "VP8X"u8.CopyTo(vp8x.AsSpan(0, 4));
            BinaryPrimitives.WriteUInt32LittleEndian(vp8x.AsSpan(4, 4), 10);
            vp8x[8] = (byte)(0x08 | (hasAlpha ? 0x10 : 0x00)); // EXIF (+ Alpha if present)
            WriteUInt24LittleEndian(vp8x.AsSpan(12, 3), (uint)(width - 1));
            WriteUInt24LittleEndian(vp8x.AsSpan(15, 3), (uint)(height - 1));
            ms.Write(vp8x, 0, vp8x.Length);
            ms.Write(webpBytes, 12, webpBytes.Length - 12);
        }

        ms.Write("EXIF"u8);
        byte[] lenBuf = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(lenBuf, (uint)exifPayload.Length);
        ms.Write(lenBuf, 0, 4);
        ms.Write(exifPayload, 0, exifPayload.Length);
        if ((exifPayload.Length & 1) != 0)
        {
            ms.WriteByte(0);
        }

        byte[] output = ms.ToArray();
        if (hasVp8X)
        {
            output[20] |= 0x08; // Set EXIF bit in existing VP8X flags
        }

        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(4, 4), (uint)(output.Length - 8));
        return output;
    }

    private static void ReadSpanVp8Dimensions(ReadOnlySpan<byte> payload, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (payload.Length >= 10 && payload[3] == 0x9D && payload[4] == 0x01 && payload[5] == 0x2A)
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(6, 2)) & 0x3FFF;
            height = BinaryPrimitives.ReadUInt16LittleEndian(payload.Slice(8, 2)) & 0x3FFF;
        }
    }

    private static void ReadSpanVp8LDimensions(ReadOnlySpan<byte> payload, out int width, out int height, out bool hasAlpha)
    {
        width = 0;
        height = 0;
        hasAlpha = false;
        if (payload.Length >= 5 && payload[0] == 0x2F)
        {
            uint bits = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(1, 4));
            width = (int)(bits & 0x3FFF) + 1;
            height = (int)((bits >> 14) & 0x3FFF) + 1;
            hasAlpha = (bits & (1u << 28)) != 0;
        }
    }

    private static void WriteUInt24LittleEndian(Span<byte> dst, uint value)
    {
        dst[0] = (byte)(value & 0xFF);
        dst[1] = (byte)((value >> 8) & 0xFF);
        dst[2] = (byte)((value >> 16) & 0xFF);
    }

    private static byte[] BuildTiffExifDpiPayload(double horizontalDpi, double verticalDpi)
    {
        uint xNum = (uint)Math.Max(1, Math.Round(horizontalDpi));
        uint yNum = (uint)Math.Max(1, Math.Round(verticalDpi));

        // Little-endian TIFF header (8) + IFD0 count (2) + 3 entries (36) + next IFD (4) + 2 rationals (16) = 66 bytes.
        byte[] tiff = new byte[66];
        "II"u8.CopyTo(tiff.AsSpan(0, 2));
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2, 2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4, 4), 8); // IFD0 offset

        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(8, 2), 3); // 3 entries

        // Entry 0: XResolution (0x011A), RATIONAL (5), count 1, offset 50
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(10, 2), 0x011A);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(12, 2), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(14, 4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(18, 4), 50);

        // Entry 1: YResolution (0x011B), RATIONAL (5), count 1, offset 58
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(22, 2), 0x011B);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(24, 2), 5);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(26, 4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(30, 4), 58);

        // Entry 2: ResolutionUnit (0x0128), SHORT (3), count 1, value 2 (inches)
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(34, 2), 0x0128);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(36, 2), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(38, 4), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(42, 2), 2);

        // Next IFD offset = 0 (bytes 46..49)
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(50, 4), xNum);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(54, 4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(58, 4), yNum);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(62, 4), 1);
        return tiff;
    }

    private static byte[] BuildPngChunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        byte[] chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(0, 4), (uint)data.Length);
        type.CopyTo(chunk.AsSpan(4, 4));
        data.CopyTo(chunk.AsSpan(8, data.Length));
        uint crc = ComputeCrc32(chunk.AsSpan(4, 4 + data.Length));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length, 4), crc);
        return chunk;
    }

    private static uint ComputeCrc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }
        return crc ^ 0xFFFFFFFFu;
    }

    private static byte[]? TryUpdateExistingJfif(byte[] jpegBytes, ushort xDensity, ushort yDensity)
    {
        int i = 2;
        while (i + 4 <= jpegBytes.Length)
        {
            if (jpegBytes[i] != 0xFF)
            {
                break;
            }

            byte marker = jpegBytes[i + 1];
            if (marker is 0xD8 or 0xD9 or 0xDA)
            {
                break;
            }

            if (marker == 0x00 || marker == 0xFF)
            {
                i++;
                continue;
            }

            int segLen = BinaryPrimitives.ReadUInt16BigEndian(jpegBytes.AsSpan(i + 2, 2));
            if (segLen < 2 || i + 2 + segLen > jpegBytes.Length)
            {
                break;
            }

            if (marker == 0xE0 && segLen >= 16 && jpegBytes.AsSpan(i + 4, 5).SequenceEqual("JFIF\0"u8))
            {
                byte[] updated = (byte[])jpegBytes.Clone();
                updated[i + 11] = 1; // dots per inch
                BinaryPrimitives.WriteUInt16BigEndian(updated.AsSpan(i + 12, 2), xDensity);
                BinaryPrimitives.WriteUInt16BigEndian(updated.AsSpan(i + 14, 2), yDensity);
                return updated;
            }

            i += 2 + segLen;
        }

        return null;
    }

    private static void ScanWebpChunks(byte[] webpBytes, out bool hasExif, out int width, out int height, out bool hasAlpha)
    {
        hasExif = false;
        width = 0;
        height = 0;
        hasAlpha = false;

        int pos = 12;
        while (pos + 8 <= webpBytes.Length)
        {
            ReadOnlySpan<byte> fourCc = webpBytes.AsSpan(pos, 4);
            uint chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(webpBytes.AsSpan(pos + 4, 4));
            int paddedSize = (int)chunkSize + ((int)chunkSize & 1);
            if (pos + 8 + (long)chunkSize > webpBytes.Length)
            {
                break;
            }

            if (fourCc.SequenceEqual("EXIF"u8))
            {
                hasExif = true;
            }
            else if (fourCc.SequenceEqual("ALPH"u8))
            {
                hasAlpha = true;
            }
            else if (fourCc.SequenceEqual("VP8 "u8) && chunkSize >= 10 && width == 0)
            {
                ReadSpanVp8Dimensions(webpBytes.AsSpan(pos + 8, 10), out width, out height);
            }
            else if (fourCc.SequenceEqual("VP8L"u8) && chunkSize >= 5 && width == 0)
            {
                ReadSpanVp8LDimensions(webpBytes.AsSpan(pos + 8, 5), out width, out height, out bool vp8lAlpha);
                hasAlpha |= vp8lAlpha;
            }

            pos += 8 + paddedSize;
        }
    }
}
