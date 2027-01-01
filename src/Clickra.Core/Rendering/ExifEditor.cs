using System.Buffers.Binary;

namespace Clickra.Core.Rendering;

/// <summary>
/// Keeps a picture's EXIF data true after the picture was turned or cut: camera, date and place stay, while the
/// direction, the size and the small preview of the old picture do not. Everything is changed in place, so the
/// offsets inside the block stay valid.
/// </summary>
internal static class ExifEditor
{
    private const int EntrySize = 12;
    private const ushort Width = 0x0100;
    private const ushort Height = 0x0101;
    private const ushort Orientation = 0x0112;
    private const ushort PreviewOffset = 0x0201;
    private const ushort PreviewLength = 0x0202;
    private const ushort DetailsPointer = 0x8769;
    private const ushort MakerNote = 0x927C;
    private const ushort DetailsWidth = 0xA002;
    private const ushort DetailsHeight = 0xA003;

    /// <summary>The updated block, or null when it cannot be read.</summary>
    public static byte[]? Update(ReadOnlySpan<byte> tiff, MetadataChange change)
    {
        var block = new Block(tiff.ToArray());
        if (!block.IsTiff)
            return null;

        uint main = block.Read32(4);
        if (block.ReadEntries(main) is not { } entries)
            return null;
        foreach (int entry in entries)
        {
            switch (block.Read16(entry))
            {
                case Orientation: block.WriteNumber(entry, 1); break;
                case Width: block.WriteNumber(entry, change.Width); break;
                case Height: block.WriteNumber(entry, change.Height); break;
                case DetailsPointer: UpdateDetails(block, block.Read32(entry + 8), change); break;
                default: break; // camera, date and place stay as they are
            }
        }
        RemovePreview(block, (int)main + 2 + entries.Length * EntrySize);
        return block.GetBytes();
    }

    /// <summary>How the picture is stored turned, from 1 (not at all) to 8; 1 as well when the block does not say.</summary>
    public static int ReadOrientation(ReadOnlySpan<byte> tiff)
    {
        var block = new Block(tiff.ToArray());
        int[] entries = (block.IsTiff ? block.ReadEntries(block.Read32(4)) : null) ?? [];
        int entry = Array.Find(entries, entry => block.Read16(entry) == Orientation);
        return entry == 0 ? 1 : block.Read16(entry + 8);
    }

    private static void UpdateDetails(Block block, uint offset, MetadataChange change)
    {
        foreach (int entry in block.ReadEntries(offset) ?? [])
        {
            switch (block.Read16(entry))
            {
                case DetailsWidth: block.WriteNumber(entry, change.Width); break;
                case DetailsHeight: block.WriteNumber(entry, change.Height); break;
                // Some cameras hide another preview of the whole picture in their own notes.
                case MakerNote when change.RemovesPixels: block.Erase(block.Read32(entry + 8), block.Read32(entry + 4)); break;
                default: break; // the date, the lens and the exposure stay as they are
            }
        }
    }

    private static void RemovePreview(Block block, int pointer)
    {
        uint offset = block.Read32(pointer);
        block.Erase((uint)pointer, sizeof(uint));
        if (offset == 0 || block.ReadEntries(offset) is not { } entries)
            return;

        uint start = 0, length = 0;
        foreach (int entry in entries)
        {
            switch (block.Read16(entry))
            {
                case PreviewOffset: start = block.Read32(entry + 8); break;
                case PreviewLength: length = block.Read32(entry + 8); break;
                default: break; // only the place of the preview matters here
            }
        }
        block.Erase(start, length);
        block.Erase(offset, (uint)(2 + entries.Length * EntrySize));
    }

    private sealed class Block(byte[] bytes)
    {
        private readonly byte[] _bytes = bytes;
        private readonly bool _littleEndian = bytes.AsSpan().StartsWith("II"u8);

        public bool IsTiff => _bytes.Length >= 8 && (_littleEndian || _bytes.AsSpan().StartsWith("MM"u8)) && Read16(2) == 42;

        public byte[] GetBytes() => _bytes;

        public ushort Read16(int at) => _littleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(_bytes.AsSpan(at))
            : BinaryPrimitives.ReadUInt16BigEndian(_bytes.AsSpan(at));

        public uint Read32(int at) => _littleEndian
            ? BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(at))
            : BinaryPrimitives.ReadUInt32BigEndian(_bytes.AsSpan(at));

        /// <summary>Where each entry of a directory starts, or null when the directory does not fit in the block.</summary>
        public int[]? ReadEntries(uint offset)
        {
            if (offset < 8 || offset + 2L > _bytes.Length)
                return null;
            int count = Read16((int)offset);
            return offset + 2L + count * EntrySize + sizeof(uint) > _bytes.Length
                ? null
                : Enumerable.Range(0, count).Select(index => (int)offset + 2 + index * EntrySize).ToArray();
        }

        /// <summary>Writes a single number in the size its entry declares.</summary>
        public void WriteNumber(int entry, int value)
        {
            const ushort shortNumber = 3;
            const ushort longNumber = 4;
            Span<byte> target = _bytes.AsSpan(entry + 8, sizeof(uint));
            switch (Read16(entry + 2))
            {
                case shortNumber:
                    target.Clear();
                    if (_littleEndian) BinaryPrimitives.WriteUInt16LittleEndian(target, (ushort)value);
                    else BinaryPrimitives.WriteUInt16BigEndian(target, (ushort)value);
                    break;
                case longNumber:
                    if (_littleEndian) BinaryPrimitives.WriteUInt32LittleEndian(target, (uint)value);
                    else BinaryPrimitives.WriteUInt32BigEndian(target, (uint)value);
                    break;
                default:
                    break; // a size is never stored in any other way
            }
        }

        public void Erase(uint start, uint length)
        {
            if (start < _bytes.Length)
                _bytes.AsSpan((int)start, (int)Math.Min(length, _bytes.Length - start)).Clear();
        }
    }
}
