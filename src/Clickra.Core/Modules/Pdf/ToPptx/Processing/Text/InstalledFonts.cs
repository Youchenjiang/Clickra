using System.Buffers.Binary;
using System.Text;
using Clickra.Core.Fonts;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

/// <summary>A font on this computer. Collections (.ttc) hold several, each at its own offset.</summary>
internal sealed record InstalledFont(string Path, uint Offset, IReadOnlyList<string> Families, int Weight, bool Italic)
{
    /// <summary>The name PowerPoint lists the font under.</summary>
    public string Family => Families[0];
}

/// <summary>Reads the names of the fonts on this computer straight from the font files.</summary>
internal sealed class InstalledFonts
{
    private const uint CollectionTag = 0x74746366; // 'ttcf'
    private const uint NameTag = 0x6E616D65; // 'name'
    private const uint StyleTag = 0x4F532F32; // 'OS/2'
    private const int FamilyNameId = 1;
    private const int TypographicFamilyNameId = 16;
    private const int MaxNameTableLength = 1 << 20;

    private static readonly string[] Extensions = [".ttf", ".otf", ".ttc", ".otc"];
    private static readonly Lazy<InstalledFonts> Shared = new(() => new InstalledFonts(PlatformFontResolver.GetFontDirectories()));

    private readonly Dictionary<string, string> _byName = new(StringComparer.Ordinal);

    public InstalledFonts(IEnumerable<string> directories)
    {
        Fonts = directories.Where(Directory.Exists).SelectMany(FontFiles).Distinct().SelectMany(ReadFile).ToArray();
        foreach (InstalledFont font in Fonts)
        {
            foreach (string family in font.Families)
                _byName.TryAdd(FontNameParser.StripStyle(FontNameParser.Normalize(family)), family);
        }
    }

    public static InstalledFonts Current => Shared.Value;

    public IReadOnlyList<InstalledFont> Fonts { get; }

    /// <summary>The installed name of a family, even when the PDF spells it differently; null when it is missing.</summary>
    public string? Find(string family) =>
        _byName.GetValueOrDefault(FontNameParser.StripStyle(FontNameParser.Normalize(family)));

    private static IEnumerable<string> FontFiles(string directory)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true };
        return Directory.EnumerateFiles(directory, "*", options)
            .Where(file => Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            .Select(Path.GetFullPath);
    }

    private static List<InstalledFont> ReadFile(string path)
    {
        var fonts = new List<InstalledFont>();
        try
        {
            using FileStream stream = System.IO.File.OpenRead(path);
            foreach (uint offset in ReadOffsets(stream))
            {
                if (ReadFont(stream, path, offset) is { } font)
                    fonts.Add(font);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) // skipcq: CS-R1008
        {
            // An unreadable font file is the same as a font that is not installed.
        }
        return fonts;
    }

    private static uint[] ReadOffsets(FileStream stream)
    {
        byte[] header = ReadAt(stream, 0, 12);
        if (BinaryPrimitives.ReadUInt32BigEndian(header) != CollectionTag)
            return [0];
        int count = Math.Min((int)BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8)), 64);
        byte[] table = ReadAt(stream, 12, count * 4);
        return Enumerable.Range(0, count).Select(i => BinaryPrimitives.ReadUInt32BigEndian(table.AsSpan(i * 4))).ToArray();
    }

    private static InstalledFont? ReadFont(FileStream stream, string path, uint offset)
    {
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(ReadAt(stream, offset + 4, 2));
        byte[] directory = ReadAt(stream, offset + 12, tableCount * 16);
        string[] families = [];
        int weight = 400;
        bool italic = false;
        for (int i = 0; i < tableCount; i++)
        {
            ReadOnlySpan<byte> entry = directory.AsSpan(i * 16, 16);
            uint start = BinaryPrimitives.ReadUInt32BigEndian(entry[8..]), length = BinaryPrimitives.ReadUInt32BigEndian(entry[12..]);
            switch (BinaryPrimitives.ReadUInt32BigEndian(entry))
            {
                case NameTag:
                    families = ReadFamilies(ReadAt(stream, start, (int)Math.Min(length, MaxNameTableLength)));
                    break;
                case StyleTag when length >= 64:
                    byte[] style = ReadAt(stream, start, 64);
                    weight = BinaryPrimitives.ReadUInt16BigEndian(style.AsSpan(4));
                    italic = (BinaryPrimitives.ReadUInt16BigEndian(style.AsSpan(62)) & 1) != 0;
                    break;
                default:
                    // The other tables say nothing about the name or the style.
                    break;
            }
        }
        return families.Length == 0 ? null : new InstalledFont(path, offset, families, weight, italic);
    }

    /// <summary>The family names in every language, English and the whole-family name first.</summary>
    private static string[] ReadFamilies(byte[] table)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(2));
        int texts = BinaryPrimitives.ReadUInt16BigEndian(table.AsSpan(4));
        var names = new List<(int Rank, string Name)>();
        for (int i = 0; i < count && 6 + (i + 1) * 12 <= table.Length; i++)
        {
            ReadOnlySpan<byte> record = table.AsSpan(6 + i * 12, 12);
            int platform = BinaryPrimitives.ReadUInt16BigEndian(record), language = BinaryPrimitives.ReadUInt16BigEndian(record[4..]);
            int id = BinaryPrimitives.ReadUInt16BigEndian(record[6..]), length = BinaryPrimitives.ReadUInt16BigEndian(record[8..]);
            int start = texts + BinaryPrimitives.ReadUInt16BigEndian(record[10..]);
            if (platform != 3 || id is not (FamilyNameId or TypographicFamilyNameId) || start + length > table.Length)
                continue;
            int rank = (language == 0x409 ? 0 : 2) + (id == TypographicFamilyNameId ? 0 : 1);
            names.Add((rank, Encoding.BigEndianUnicode.GetString(table, start, length)));
        }
        return names.OrderBy(entry => entry.Rank).Select(entry => entry.Name).Where(name => name.Length > 0).Distinct().ToArray();
    }

    private static byte[] ReadAt(FileStream stream, long offset, int length)
    {
        var bytes = new byte[length];
        stream.Position = offset;
        stream.ReadExactly(bytes);
        return bytes;
    }
}
