using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
public readonly record struct BitmapColorProfile(int DistinctColors, double Top16Coverage);

internal static class BitmapColorAnalyzer
{
    public static void AccumulateBgraRow(byte[] row, int width, Dictionary<int, int> counts, int dictCap = 16384)
    {
        for (int x = 0; x < width; x++)
        {
            int off = x * 4;
            int rgb = (row[off + 2] << 16) | (row[off + 1] << 8) | row[off];
            if (counts.TryGetValue(rgb, out int existing))
            {
                counts[rgb] = existing + 1;
            }
            else if (counts.Count < dictCap)
            {
                counts[rgb] = 1;
            }
        }
    }

    public static BitmapColorProfile BuildProfile(Dictionary<int, int> counts, long totalPixels, int maxDistinctToCount)
    {
        if (totalPixels <= 0 || counts.Count == 0)
            return new BitmapColorProfile(0, 0.0);

        long top16 = 0;
        foreach (int c in counts.Values.OrderByDescending(static v => v).Take(16))
            top16 += c;
        int distinct = Math.Min(counts.Count, maxDistinctToCount);
        return new BitmapColorProfile(distinct, (double)top16 / totalPixels);
    }
}

public interface IBitmapService
{
    BitmapMetadata GetMetadata(string filePath);
    bool IsMultiFrameImage(string filePath, string extension);
    bool IsHeicDecoderAvailable();
    bool IsHeicEncoderAvailable();
    bool IsWebpEncoderAvailable();

    /// <summary>Whether this computer can save pictures in <paramref name="format"/>.</summary>
    bool CanSave(ClickraImageFormat format);

    IBitmapImage LoadFromFile(string filePath);
    IBitmapImage LoadFromBytes(byte[] encodedBytes);
    IBitmapImage LoadFromRawPixels(int width, int height, int channels, byte[] pixels);
    int CountDistinctColors(IBitmapImage image, int maxToCount = 257);
    BitmapColorProfile AnalyzeColorProfile(IBitmapImage image, int maxDistinctToCount = 257);
    byte[] EncodeRawPixels(IBitmapImage image, int channels);
    byte[] EncodeJpeg(IBitmapImage image, int channels, int quality);
    IBitmapImage ResizeHighQuality(IBitmapImage source, int width, int height, bool preserveDpi = true);
    IBitmapImage? TryCreateIndexedPngBitmap(IBitmapImage source, CancellationToken cancellationToken);
    IBitmapImage StitchVertical(IReadOnlyList<IBitmapImage> images);

    /// <summary>A turned copy with the same pixels and resolution.</summary>
    IBitmapImage Turn(IBitmapImage source, ImageTurn turn);

    /// <summary>A copy of the pixels inside <paramref name="area"/>, which has to lie within the picture.</summary>
    IBitmapImage Crop(IBitmapImage source, PixelArea area);

    void SplitRgbaAndEncodeJpeg(
        IBitmapImage source,
        int jpegQuality,
        bool extractAlpha,
        out byte[] jpegBytes,
        out byte[]? alphaBytes);
    void SaveToFile(IBitmapImage image, string outputPath, ClickraImageFormat format, int quality = 90, string language = "");
    void SaveToStream(IBitmapImage image, Stream output, ClickraImageFormat format, int quality = 90, string language = "");
}
