using System.Buffers.Binary;

namespace Clickra.Core.Rendering;

/// <summary>Reads and replaces the chunks of a PNG file that describe its pixels.</summary>
internal static class PngMetadata
{
    private const int FrameSize = 12;
    private const byte ColorFlag = 2;
    private const byte PaletteFlag = 1;

    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Chunks an encoder may add on its own; the source decides about all of these.</summary>
    private static readonly string[] Described =
        ["gAMA", "cHRM", "sRGB", "iCCP", "cICP", "pHYs", "tEXt", "zTXt", "iTXt", "tIME", "eXIf"];

    private readonly record struct Chunk(string Type, int Start, int End)
    {
        public ReadOnlySpan<byte> Data(byte[] file) => file.AsSpan(Start + 8, End - Start - FrameSize);
    }

    public static byte[] Carry(byte[] source, byte[] edited, MetadataChange change)
    {
        List<Chunk> ours = ReadChunks(edited);
        List<Chunk> theirs = ReadChunks(source);
        if (ours.Count == 0 || theirs.Count == 0)
            return edited;

        bool hasColor = (ColorType(source, theirs) & ColorFlag) != 0;
        using var output = new MemoryStream(edited.Length);
        output.Write(Signature);
        Copy(output, edited, ours[0]);
        foreach (Chunk chunk in theirs)
        {
            if (Update(chunk.Type, chunk.Data(source), change, hasColor) is { } data)
                WriteChunk(output, chunk.Type, data);
        }
        foreach (Chunk chunk in ours.Skip(1).Where(chunk => !Described.Contains(chunk.Type)))
            Copy(output, edited, chunk);
        return output.ToArray();
    }

    /// <summary>Whether the colors are listed once in a palette, which keeps screenshots and icons small.</summary>
    public static bool UsesPalette(byte[] file) => (ColorType(file, ReadChunks(file)) & PaletteFlag) != 0;

    public static bool IsAnimated(byte[] file) => ReadChunks(file).Exists(chunk => chunk.Type == "acTL");

    private static byte ColorType(byte[] file, List<Chunk> chunks) =>
        chunks.Count > 0 && chunks[0].Data(file) is { Length: > 9 } header ? header[9] : (byte)0;

    private static byte[]? Update(string type, ReadOnlySpan<byte> data, MetadataChange change, bool hasColor)
    {
        switch (type)
        {
            case "iCCP" or "sRGB" or "cICP" when hasColor:
            case "tEXt" or "zTXt" when !IsRawProfile(data):
                return data.ToArray();
            case "iTXt":
                return data.StartsWith("XML:com.adobe.xmp\0"u8) ? XmpEditor.Update(data) : data.ToArray();
            case "eXIf":
                return ExifEditor.Update(data, change);
            case "pHYs" when data.Length == 9:
                byte[] resolution = data.ToArray();
                if (change.SwapsSides)
                {
                    data[..4].CopyTo(resolution.AsSpan(4));
                    data[4..8].CopyTo(resolution);
                }
                return resolution;
            default:
                return null;
        }
    }

    /// <summary>An older way to store EXIF or XMP as text; it may still name the old direction.</summary>
    private static bool IsRawProfile(ReadOnlySpan<byte> data) => data.StartsWith("Raw profile type"u8);

    private static void Copy(MemoryStream output, byte[] file, Chunk chunk) =>
        output.Write(file, chunk.Start, chunk.End - chunk.Start);

    private static void WriteChunk(MemoryStream output, string type, byte[] data) =>
        output.Write(ImageDpiMetadataHelper.BuildPngChunk(System.Text.Encoding.ASCII.GetBytes(type), data));

    /// <summary>Every chunk, or nothing when the file is not a PNG.</summary>
    private static List<Chunk> ReadChunks(byte[] file)
    {
        var chunks = new List<Chunk>();
        if (!file.AsSpan().StartsWith(Signature))
            return chunks;

        int at = Signature.Length;
        while (at + FrameSize <= file.Length)
        {
            long end = at + FrameSize + (long)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at));
            if (end > file.Length)
                break;
            chunks.Add(new Chunk(System.Text.Encoding.ASCII.GetString(file, at + 4, 4), at, (int)end));
            at = (int)end;
        }
        return chunks;
    }
}
