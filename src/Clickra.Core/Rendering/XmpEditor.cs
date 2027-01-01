namespace Clickra.Core.Rendering;

/// <summary>Keeps titles, ratings and keywords stored as XMP, unless they describe a part that is gone.</summary>
internal static class XmpEditor
{
    /// <summary>Previews of the old picture, and parts of the file (depth, brightness map, video) that are not carried over.</summary>
    private static readonly byte[][] Outdated =
    [
        "xmpGImg:"u8.ToArray(), "xmp:Thumbnails"u8.ToArray(), "Container:Directory"u8.ToArray(), "MicroVideo"u8.ToArray(),
        "MotionPhoto"u8.ToArray(), "GImage:"u8.ToArray(), "GDepth:"u8.ToArray(), "hdrgm:"u8.ToArray(), "HasExtendedXMP"u8.ToArray(),
    ];

    public static byte[]? Update(ReadOnlySpan<byte> packet)
    {
        foreach (byte[] name in Outdated)
        {
            if (packet.IndexOf(name) >= 0)
                return null;
        }

        byte[] updated = packet.ToArray();
        Span<byte> rest = updated;
        ReadOnlySpan<byte> orientation = "tiff:Orientation"u8;
        for (int at = rest.IndexOf(orientation); at >= 0; at = rest.IndexOf(orientation))
        {
            rest = rest[(at + orientation.Length)..];
            int value = rest.IndexOfAnyExcept("=\"'> \r\n\t"u8);
            if (value >= 0 && rest[value] is >= (byte)'1' and <= (byte)'8')
                rest[value] = (byte)'1';
        }
        return updated;
    }
}
