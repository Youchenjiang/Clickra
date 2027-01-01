using System.Buffers.Binary;

namespace Clickra.Core.Rendering;

/// <summary>Reads and replaces the parts of a JPEG file that come before its pixels.</summary>
internal static class JpegMetadata
{
    private const byte StartOfImage = 0xD8;
    private const byte StartOfScan = 0xDA;
    private const byte QuantizationTable = 0xDB;
    private const byte App0 = 0xE0;
    private const byte App1 = 0xE1;
    private const byte App2 = 0xE2;
    private const byte App13 = 0xED;
    private const byte Comment = 0xFE;
    private const int HeaderSize = 4;

    private const int LowestQuality = 85;
    private const int HighestQuality = 97;

    /// <summary>Sum of the brightness table in the JPEG standard, which stands for quality 50.</summary>
    private const int StandardTableSum = 3688;

    private static ReadOnlySpan<byte> Jfif => "JFIF\0"u8;
    private static ReadOnlySpan<byte> Exif => "Exif\0\0"u8;
    private static ReadOnlySpan<byte> Xmp => "http://ns.adobe.com/xap/1.0/\0"u8;
    private static ReadOnlySpan<byte> ColorProfile => "ICC_PROFILE\0"u8;
    private static ReadOnlySpan<byte> Photoshop => "Photoshop 3.0\0"u8;

    private readonly record struct Segment(byte Marker, int Start, int End)
    {
        public ReadOnlySpan<byte> Data(byte[] file) => file.AsSpan(Start + HeaderSize, End - Start - HeaderSize);
    }

    public static byte[] Carry(byte[] source, byte[] edited, MetadataChange change)
    {
        List<Segment> ours = ReadSegments(edited);
        List<Segment> theirs = ReadSegments(source);
        if (ours.Count == 0 || theirs.Count == 0)
            return edited;

        bool keepsColors = HasSameColorModel(source, theirs);
        using var output = new MemoryStream(edited.Length + ours[^1].End);
        output.Write([0xFF, StartOfImage]);
        Segment resolution = theirs.Find(segment => IsJfif(source, segment));
        if (resolution.End > 0)
            WriteSegment(output, App0, UpdateResolution(resolution.Data(source), change));
        else if (ours.Find(segment => IsJfif(edited, segment)) is { End: > 0 } own)
            WriteSegment(output, App0, own.Data(edited));

        foreach (Segment segment in theirs)
        {
            if (Update(segment.Marker, segment.Data(source), change, keepsColors) is { } data)
                WriteSegment(output, segment.Marker, data);
        }
        foreach (Segment segment in ours.Where(segment => segment.Marker != App0))
            output.Write(edited, segment.Start, segment.End - segment.Start);
        output.Write(edited, ours[^1].End, edited.Length - ours[^1].End);
        return output.ToArray();
    }

    /// <summary>How the camera stored the picture turned, from 1 (not at all) to 8.</summary>
    public static int ReadOrientation(byte[] source)
    {
        Segment exif = ReadSegments(source).Find(segment => segment.Marker == App1 && segment.Data(source).StartsWith(Exif));
        return exif.End > 0 ? ExifEditor.ReadOrientation(exif.Data(source)[Exif.Length..]) : 1;
    }

    /// <summary>A quality close to the one the picture was saved with, so turning it neither blurs nor bloats it.</summary>
    public static int EstimateQuality(byte[] source)
    {
        foreach (Segment segment in ReadSegments(source).Where(segment => segment.Marker == QuantizationTable))
        {
            if (SumBrightnessTable(segment.Data(source)) is { } sum)
            {
                double scale = sum * 100.0 / StandardTableSum;
                double quality = scale <= 100 ? 100 - scale / 2 : 5000 / scale;
                return Math.Clamp((int)Math.Round(quality), LowestQuality, HighestQuality);
            }
        }
        return HighestQuality;
    }

    private static int? SumBrightnessTable(ReadOnlySpan<byte> tables)
    {
        const int entries = 64;
        while (tables.Length > entries)
        {
            bool wide = tables[0] >> 4 != 0;
            int size = entries * (wide ? 2 : 1);
            if (tables.Length <= size)
                return null;
            if ((tables[0] & 0x0F) == 0)
            {
                int sum = 0;
                for (int i = 0; i < entries; i++)
                    sum += wide ? BinaryPrimitives.ReadUInt16BigEndian(tables[(1 + i * 2)..]) : tables[1 + i];
                return sum;
            }
            tables = tables[(1 + size)..];
        }
        return null;
    }

    private static byte[]? Update(byte marker, ReadOnlySpan<byte> data, MetadataChange change, bool keepsColors)
    {
        switch (marker)
        {
            case App1 when data.StartsWith(Exif):
                return Prefix(Exif, ExifEditor.Update(data[Exif.Length..], change));
            case App1 when data.StartsWith(Xmp):
                return Prefix(Xmp, XmpEditor.Update(data[Xmp.Length..]));
            case App2 when data.StartsWith(ColorProfile) && keepsColors:
                return data.ToArray();
            case App13 when data.StartsWith(Photoshop):
                return Prefix(Photoshop, KeepCaption(data[Photoshop.Length..]));
            case Comment:
                return data.ToArray();
            default:
                return null;
        }
    }

    private static byte[]? Prefix(ReadOnlySpan<byte> name, byte[]? data) => data is null ? null : [.. name, .. data];

    /// <summary>Of everything Photoshop stores, only the caption and keywords; the rest holds a preview or old sizes.</summary>
    private static byte[]? KeepCaption(ReadOnlySpan<byte> resources)
    {
        const ushort caption = 0x0404;
        while (resources.Length >= 12 && resources.StartsWith("8BIM"u8))
        {
            int name = RoundUp(1 + resources[6]);
            int header = 6 + name + sizeof(uint);
            if (header > resources.Length)
                return null;
            long end = header + (long)BinaryPrimitives.ReadUInt32BigEndian(resources[(header - sizeof(uint))..]);
            if (end > resources.Length)
                return null;
            int next = Math.Min(RoundUp((int)end), resources.Length);
            if (BinaryPrimitives.ReadUInt16BigEndian(resources[4..]) == caption)
                return resources[..next].ToArray();
            resources = resources[next..];
        }
        return null;
    }

    private static int RoundUp(int length) => length + (length & 1);

    /// <summary>Density without the optional preview that may follow it.</summary>
    private static byte[] UpdateResolution(ReadOnlySpan<byte> jfif, MetadataChange change)
    {
        byte[] data = jfif[..14].ToArray();
        if (change.SwapsSides)
            (data[8], data[9], data[10], data[11]) = (data[10], data[11], data[8], data[9]);
        data[12] = data[13] = 0;
        return data;
    }

    private static bool IsJfif(byte[] file, Segment segment) =>
        segment.Marker == App0 && segment.Data(file) is { Length: >= 14 } data && data.StartsWith(Jfif);

    /// <summary>The edited picture is always red, green and blue, so a gray or print (CMYK) profile no longer fits it.</summary>
    private static bool HasSameColorModel(byte[] file, List<Segment> segments)
    {
        const int colorModel = 2 + 16; // part number and count, then the place in the profile
        foreach (Segment segment in segments)
        {
            ReadOnlySpan<byte> data = segment.Data(file);
            if (segment.Marker == App2 && data.StartsWith(ColorProfile) && data[ColorProfile.Length] == 1)
                return data.Length > ColorProfile.Length + colorModel + 4 && data[(ColorProfile.Length + colorModel)..].StartsWith("RGB "u8);
        }
        return false;
    }

    private static void WriteSegment(MemoryStream output, byte marker, ReadOnlySpan<byte> data)
    {
        Span<byte> header = [0xFF, marker, 0, 0];
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)(data.Length + 2));
        output.Write(header);
        output.Write(data);
    }

    /// <summary>The parts before the pixels, or nothing when the file is not a JPEG that can be read.</summary>
    private static List<Segment> ReadSegments(byte[] file)
    {
        var segments = new List<Segment>();
        if (file.Length < HeaderSize || file[0] != 0xFF || file[1] != StartOfImage)
            return segments;

        int at = 2;
        while (at + HeaderSize <= file.Length && file[at] == 0xFF)
        {
            byte marker = file[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }
            int end = at + 2 + BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(at + 2));
            if (marker == StartOfScan || end < at + HeaderSize || end > file.Length)
                break;
            segments.Add(new Segment(marker, at, end));
            at = end;
        }
        return segments;
    }
}
