using System.Buffers.Binary;

namespace Clickra.Core.Rendering;

/// <summary>Counts the pages of a TIFF file without decoding them.</summary>
internal static class TiffPages
{
    private const int EntrySize = 12;

    /// <summary>The number of pages, not counting the small previews a file may hold; 0 when it is not a TIFF.</summary>
    public static int Count(ReadOnlySpan<byte> file)
    {
        bool littleEndian = file.StartsWith("II"u8);
        if (file.Length < 8 || !(littleEndian || file.StartsWith("MM"u8)))
            return 0;

        int pages = 0;
        var visited = new HashSet<uint>();
        uint offset = Read32(file[4..], littleEndian);
        while (offset != 0 && offset + 2L <= file.Length && visited.Add(offset))
        {
            ReadOnlySpan<byte> directory = file[(int)offset..];
            int size = Read16(directory, littleEndian) * EntrySize;
            if (2 + size + sizeof(uint) > directory.Length)
                break;
            if (!IsPreview(directory.Slice(2, size), littleEndian))
                pages++;
            offset = Read32(directory[(2 + size)..], littleEndian);
        }
        return pages;
    }

    private static bool IsPreview(ReadOnlySpan<byte> entries, bool littleEndian)
    {
        const ushort kind = 0x00FE;
        const uint reducedPicture = 1;
        for (; entries.Length >= EntrySize; entries = entries[EntrySize..])
        {
            if (Read16(entries, littleEndian) == kind)
                return (Read32(entries[8..], littleEndian) & reducedPicture) != 0;
        }
        return false;
    }

    private static ushort Read16(ReadOnlySpan<byte> at, bool littleEndian) => littleEndian
        ? BinaryPrimitives.ReadUInt16LittleEndian(at)
        : BinaryPrimitives.ReadUInt16BigEndian(at);

    private static uint Read32(ReadOnlySpan<byte> at, bool littleEndian) => littleEndian
        ? BinaryPrimitives.ReadUInt32LittleEndian(at)
        : BinaryPrimitives.ReadUInt32BigEndian(at);
}
