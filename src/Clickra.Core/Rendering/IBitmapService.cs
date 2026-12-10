using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Clickra.Core.Rendering;

/// <summary>Target raster image formats supported by Clickra's bitmap service.</summary>
public enum ClickraImageFormat
{
    Png,
    Jpeg,
    Webp,
    Gif,
    Bmp,
    Tiff,
    Heic,
}

/// <summary>Pixel dimensions and DPI metadata of a raster image.</summary>
public readonly record struct BitmapMetadata(int Width, int Height, double HorizontalDpi, double VerticalDpi);

/// <summary>Platform-neutral decoded raster bitmap handle.</summary>
public interface IBitmapImage : IDisposable
{
    int Width { get; }
    int Height { get; }
    double HorizontalDpi { get; }
    double VerticalDpi { get; }
}

/// <summary>
/// Minimal bitmap abstraction covering the raster operations used by
/// compress-pdf, md2word, img2pdf, img-merge, img-stitch, img-compress, and img-to-*.
/// </summary>
public interface IBitmapService
{
    BitmapMetadata GetMetadata(string filePath);
    bool IsMultiFrameImage(string filePath, string extension);
    bool IsHeicDecoderAvailable();
    bool IsHeicEncoderAvailable();
    bool IsWebpEncoderAvailable();
    IBitmapImage LoadFromFile(string filePath);
    IBitmapImage LoadFromBytes(byte[] encodedBytes);
    IBitmapImage LoadFromRawPixels(int width, int height, int channels, byte[] pixels);
    int CountDistinctColors(IBitmapImage image, int maxToCount = 257);
    byte[] EncodeRawPixels(IBitmapImage image, int channels);
    byte[] EncodeJpeg(IBitmapImage image, int channels, int quality);
    IBitmapImage ResizeHighQuality(IBitmapImage source, int width, int height, bool preserveDpi = true);
    IBitmapImage? TryCreateIndexedPngBitmap(IBitmapImage source, CancellationToken cancellationToken);
    IBitmapImage StitchVertical(IReadOnlyList<IBitmapImage> images);
    void SplitRgbaAndEncodeJpeg(
        IBitmapImage source,
        int jpegQuality,
        bool extractAlpha,
        out byte[] jpegBytes,
        out byte[]? alphaBytes);
    void SaveToFile(IBitmapImage image, string outputPath, ClickraImageFormat format, int quality = 90, string language = "");
    void SaveToStream(IBitmapImage image, Stream output, ClickraImageFormat format, int quality = 90, string language = "");
}
