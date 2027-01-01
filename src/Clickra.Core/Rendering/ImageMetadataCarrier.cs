namespace Clickra.Core.Rendering;

/// <summary>What happened to a picture, as far as its metadata is concerned.</summary>
internal readonly record struct MetadataChange(int Width, int Height, bool SwapsSides, bool RemovesPixels);

/// <summary>
/// Copies what a picture says about itself (date, camera, place, colors, resolution, title) into an edited version
/// of the same format, because the encoders write pixels only.
/// </summary>
internal static class ImageMetadataCarrier
{
    public static byte[] Carry(byte[] source, byte[] edited, ClickraImageFormat format, MetadataChange change) => format switch
    {
        ClickraImageFormat.Jpeg => JpegMetadata.Carry(source, edited, change),
        ClickraImageFormat.Png => PngMetadata.Carry(source, edited, change),
        _ => edited,
    };

    public static bool Supports(ClickraImageFormat format) => format is ClickraImageFormat.Jpeg or ClickraImageFormat.Png;
}
