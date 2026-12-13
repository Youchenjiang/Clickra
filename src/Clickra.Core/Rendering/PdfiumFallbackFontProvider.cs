using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace Clickra.Core.Rendering;

/// <summary>
/// Provides the last-resort bundled fallback font (<c>NotoSansTC-Regular.ttf</c>) to PDFium
/// on macOS and Linux when system font mapping fails. Desktop and CLI each register their own
/// asset/resource loader so the font bytes are not duplicated on disk or in Windows builds.
/// </summary>
public static class PdfiumFallbackFontProvider
{
    private static readonly object Gate = new();
    private static Func<byte[]?>? _loader;
    private static ParsedFontData? _cached;

    private sealed class ParsedFontData
    {
        private readonly byte[] _bytes;
        public Dictionary<uint, (int Offset, int Length)> Tables { get; }
        public HashSet<int> CodePoints { get; }

        public ParsedFontData(byte[] bytes, Dictionary<uint, (int Offset, int Length)> tables, HashSet<int> codePoints)
        {
            _bytes = bytes;
            Tables = tables;
            CodePoints = codePoints;
        }

        public byte[] GetBytes() => _bytes;
    }

    /// <summary>
    /// Registers a lazy loader returning the raw TTF bytes of the bundled fallback font.
    /// </summary>
    public static void Register(Func<byte[]?>? fontLoader)
    {
        lock (Gate)
        {
            _loader = fontLoader;
            _cached = null;
        }
    }

    internal static bool HasFont
    {
        get
        {
            lock (Gate)
            {
                return GetOrLoadLocked() is not null;
            }
        }
    }

    internal static byte[]? GetFontBytes()
    {
        lock (Gate)
        {
            return GetOrLoadLocked()?.GetBytes();
        }
    }

    internal static bool TryGetTableSlice(uint tableTag, out byte[]? fullBytes, out int offset, out int length)
    {
        lock (Gate)
        {
            ParsedFontData? data = GetOrLoadLocked();
            if (data is null)
            {
                fullBytes = null;
                offset = 0;
                length = 0;
                return false;
            }

            fullBytes = data.GetBytes();
            if (tableTag == 0)
            {
                offset = 0;
                length = data.GetBytes().Length;
                return true;
            }

            if (data.Tables.TryGetValue(tableTag, out var span))
            {
                offset = span.Offset;
                length = span.Length;
                return true;
            }

            offset = 0;
            length = 0;
            return false;
        }
    }

    internal static bool ContainsCodePoint(int codePoint)
    {
        lock (Gate)
        {
            ParsedFontData? data = GetOrLoadLocked();
            return data is not null && data.CodePoints.Contains(codePoint);
        }
    }

    private static ParsedFontData? GetOrLoadLocked()
    {
        if (_cached is not null)
            return _cached;

        byte[]? bytes = _loader?.Invoke();
        if (bytes is null || bytes.Length < 12)
            return null;

        Dictionary<uint, (int Offset, int Length)> tables = ParseSfntTables(bytes);
        HashSet<int> codePoints = ParseCmapCodePoints(bytes, tables);
        _cached = new ParsedFontData(bytes, tables, codePoints);
        return _cached;
    }

    private static Dictionary<uint, (int Offset, int Length)> ParseSfntTables(byte[] data)
    {
        var tables = new Dictionary<uint, (int Offset, int Length)>();
        if (data.Length < 12)
            return tables;

        ushort numTables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(4, 2));
        for (int i = 0; i < numTables; i++)
        {
            int entryOffset = 12 + (i * 16);
            if (entryOffset + 16 > data.Length)
                break;

            uint tag = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(entryOffset, 4));
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(entryOffset + 8, 4));
            uint length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(entryOffset + 12, 4));

            if (offset <= (uint)data.Length && length <= (uint)(data.Length - offset))
            {
                tables[tag] = ((int)offset, (int)length);
            }
        }

        return tables;
    }

    private static HashSet<int> ParseCmapCodePoints(byte[] data, Dictionary<uint, (int Offset, int Length)> tables)
    {
        var cps = new HashSet<int>();
        const uint cmapTag = 0x636D6170; // 'cmap'
        if (!tables.TryGetValue(cmapTag, out var cmapSpan) || cmapSpan.Length < 4)
            return cps;

        int cmapOff = cmapSpan.Offset;
        ushort numSubtables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(cmapOff + 2, 2));
        for (int i = 0; i < numSubtables; i++)
        {
            int recOff = cmapOff + 4 + (i * 8);
            if (recOff + 8 > data.Length)
                break;

            ushort platformId = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(recOff, 2));
            ushort encodingId = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(recOff + 2, 2));
            uint subOff = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(recOff + 4, 4));
            int sub = cmapOff + (int)subOff;
            if (!IsUnicodeCmapSubtable(platformId, encodingId) || sub + 2 > data.Length)
                continue;

            ushort format = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(sub, 2));
            if (format == 4 && sub + 14 <= data.Length)
            {
                ParseCmapFormat4(data, sub, cps);
            }
            else if (format == 12 && sub + 16 <= data.Length)
            {
                ParseCmapFormat12(data, sub, cps);
            }
        }

        return cps;
    }

    private static void ParseCmapFormat4(byte[] data, int sub, HashSet<int> cps)
    {
        int segCount = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(sub + 6, 2)) / 2;
        int endCodesOff = sub + 14;
        int startCodesOff = endCodesOff + (2 * segCount) + 2;
        if (startCodesOff + (2 * segCount) > data.Length)
            return;

        for (int s = 0; s < segCount; s++)
        {
            ushort endCode = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(endCodesOff + (s * 2), 2));
            ushort startCode = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(startCodesOff + (s * 2), 2));
            if (startCode == 0xFFFF)
                break;

            for (int c = startCode; c <= endCode; c++)
            {
                cps.Add(c);
            }
        }
    }

    private static void ParseCmapFormat12(byte[] data, int sub, HashSet<int> cps)
    {
        uint numGroups = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(sub + 12, 4));
        int groupsOff = sub + 16;
        for (uint g = 0; g < numGroups; g++)
        {
            int gOff = groupsOff + (int)(g * 12);
            if (gOff + 12 > data.Length)
                break;

            uint startChar = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(gOff, 4));
            uint endChar = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(gOff + 4, 4));
            if (endChar - startChar > 0x10FFFF)
                continue;

            for (uint c = startChar; c <= endChar; c++)
            {
                cps.Add((int)c);
            }
        }
    }

    internal static bool CmapContainsCodePoint(ReadOnlySpan<byte> cmapData, int targetCodePoint)
    {
        if (cmapData.Length < 4 || targetCodePoint < 0)
            return false;

        ushort numSubtables = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(2, 2));
        for (int i = 0; i < numSubtables; i++)
        {
            int recOff = 4 + (i * 8);
            if (recOff + 8 > cmapData.Length)
                break;

            if (TryMatchCmapSubtable(cmapData, recOff, targetCodePoint))
                return true;
        }

        return false;
    }

    private static bool TryMatchCmapSubtable(ReadOnlySpan<byte> cmapData, int recOff, int targetCodePoint)
    {
        ushort platformId = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(recOff, 2));
        ushort encodingId = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(recOff + 2, 2));
        uint subOff = BinaryPrimitives.ReadUInt32BigEndian(cmapData.Slice(recOff + 4, 4));
        if (!IsUnicodeCmapSubtable(platformId, encodingId) || subOff > (uint)cmapData.Length)
            return false;

        int sub = (int)subOff;
        if (sub + 2 > cmapData.Length)
            return false;

        ushort format = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(sub, 2));
        if (format == 4 && targetCodePoint <= 0xFFFF)
            return CheckCmapFormat4(cmapData, sub, targetCodePoint);
        return format == 12 && CheckCmapFormat12(cmapData, sub, targetCodePoint);
    }

    private static bool IsUnicodeCmapSubtable(ushort platformId, ushort encodingId) =>
        (platformId == 3 && (encodingId == 1 || encodingId == 10)) ||
        (platformId == 0 && (encodingId == 3 || encodingId == 4));

    private static bool CheckCmapFormat4(ReadOnlySpan<byte> cmapData, int sub, int targetCodePoint)
    {
        if (sub + 14 > cmapData.Length)
            return false;

        int segCount = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(sub + 6, 2)) / 2;
        int endCodesOff = sub + 14;
        int startCodesOff = endCodesOff + (2 * segCount) + 2;
        int idDeltaOff = startCodesOff + (2 * segCount);
        int idRangeOff = idDeltaOff + (2 * segCount);
        if (idRangeOff + (2 * segCount) > cmapData.Length)
            return false;

        for (int s = 0; s < segCount; s++)
        {
            ushort endCode = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(endCodesOff + (s * 2), 2));
            ushort startCode = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(startCodesOff + (s * 2), 2));
            if (startCode == 0xFFFF)
                break;
            if (targetCodePoint >= startCode && targetCodePoint <= endCode &&
                CheckFormat4Segment(cmapData, s, targetCodePoint, startCode, idDeltaOff, idRangeOff))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CheckFormat4Segment(
        ReadOnlySpan<byte> cmapData,
        int segmentIndex,
        int targetCodePoint,
        ushort startCode,
        int idDeltaOff,
        int idRangeOff)
    {
        ushort rangeOff = BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(idRangeOff + (segmentIndex * 2), 2));
        if (rangeOff == 0)
        {
            short delta = BinaryPrimitives.ReadInt16BigEndian(cmapData.Slice(idDeltaOff + (segmentIndex * 2), 2));
            return ((targetCodePoint + delta) & 0xFFFF) != 0;
        }

        int glyphIndexOff = idRangeOff + (segmentIndex * 2) + rangeOff + ((targetCodePoint - startCode) * 2);
        return glyphIndexOff + 2 <= cmapData.Length &&
               BinaryPrimitives.ReadUInt16BigEndian(cmapData.Slice(glyphIndexOff, 2)) != 0;
    }

    private static bool CheckCmapFormat12(ReadOnlySpan<byte> cmapData, int sub, int targetCodePoint)
    {
        if (sub + 16 > cmapData.Length)
            return false;

        uint numGroups = BinaryPrimitives.ReadUInt32BigEndian(cmapData.Slice(sub + 12, 4));
        int groupsOff = sub + 16;
        for (uint g = 0; g < numGroups; g++)
        {
            int gOff = groupsOff + (int)(g * 12);
            if (gOff + 12 > cmapData.Length)
                break;

            uint startChar = BinaryPrimitives.ReadUInt32BigEndian(cmapData.Slice(gOff, 4));
            uint endChar = BinaryPrimitives.ReadUInt32BigEndian(cmapData.Slice(gOff + 4, 4));
            if ((uint)targetCodePoint >= startChar && (uint)targetCodePoint <= endChar)
                return true;
        }

        return false;
    }
}
