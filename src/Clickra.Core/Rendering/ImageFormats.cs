namespace Clickra.Core.Rendering;

/// <summary>Which format a picture file has, and whether it holds more than one picture.</summary>
internal static class ImageFormats
{
    public static ClickraImageFormat FromExtension(string extension) => extension.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => ClickraImageFormat.Jpeg,
        ".webp" => ClickraImageFormat.Webp,
        ".heic" or ".heif" or ".hif" => ClickraImageFormat.Heic,
        ".bmp" => ClickraImageFormat.Bmp,
        ".gif" => ClickraImageFormat.Gif,
        ".tif" or ".tiff" => ClickraImageFormat.Tiff,
        ".png" => ClickraImageFormat.Png,
        _ => throw new NotSupportedException($"Unsupported image format: {extension}"),
    };

    /// <summary>The same extension, or that of the closest format this computer can save.</summary>
    public static string GetSavableExtension(string extension)
    {
        ClickraImageFormat format = FromExtension(extension);
        if (BitmapServiceProvider.Current.CanSave(format))
            return extension;
        return format == ClickraImageFormat.Heic ? ".jpg" : ".png";
    }

    /// <summary>
    /// Whether the file is an animation or has several pages. Only the first one would survive an edit, so callers
    /// have to refuse such files.
    /// </summary>
    public static bool HasSeveralPictures(string path, ClickraImageFormat format) => format switch
    {
        ClickraImageFormat.Gif => BitmapServiceProvider.Current.IsMultiFrameImage(path, ".gif"),
        ClickraImageFormat.Png => PngMetadata.IsAnimated(System.IO.File.ReadAllBytes(path)),
        ClickraImageFormat.Webp => IsAnimatedWebp(path),
        ClickraImageFormat.Tiff => TiffPages.Count(System.IO.File.ReadAllBytes(path)) > 1,
        _ => false,
    };

    private static bool IsAnimatedWebp(string path)
    {
        const int flags = 20;
        const byte animation = 0x02;
        Span<byte> header = stackalloc byte[flags + 1];
        using FileStream file = System.IO.File.OpenRead(path);
        return file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length
            && header[12..16].SequenceEqual("VP8X"u8)
            && (header[flags] & animation) != 0;
    }
}
