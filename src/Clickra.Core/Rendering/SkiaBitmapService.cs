#if !WINDOWS || SKIA_BITMAP_TEST
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SkiaSharp;

namespace Clickra.Core.Rendering;

/// <summary>Decoded bitmap wrapper backed by <see cref="SKBitmap"/> on non-Windows platforms.</summary>
internal sealed class SkiaBitmapImage : IBitmapImage
{
    public SkiaBitmapImage(SKBitmap bitmap, double horizontalDpi = 96.0, double verticalDpi = 96.0)
    {
        Bitmap = bitmap ?? throw new ArgumentNullException(nameof(bitmap));
        HorizontalDpi = horizontalDpi > 0 ? horizontalDpi : 96.0;
        VerticalDpi = verticalDpi > 0 ? verticalDpi : 96.0;
    }

    public SKBitmap Bitmap { get; }
    public int Width => Bitmap.Width;
    public int Height => Bitmap.Height;
    public double HorizontalDpi { get; }
    public double VerticalDpi { get; }

    public void Dispose() => Bitmap.Dispose();
}

/// <summary>Cross-platform bitmap implementation backed by SkiaSharp for macOS and Linux.</summary>
internal sealed class SkiaBitmapService : IBitmapService
{
    public static SkiaBitmapService Instance { get; } = new();

    private SkiaBitmapService()
    {
    }

    public BitmapMetadata GetMetadata(string filePath)
    {
        if (!System.IO.File.Exists(filePath))
            throw new FileNotFoundException("Image file not found.", filePath);

        using var codec = SKCodec.Create(filePath)
            ?? throw new InvalidDataException($"Unable to decode image metadata: {filePath}");
        SKImageInfo info = codec.Info;
        bool rotated = codec.EncodedOrigin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;
        int width = rotated ? info.Height : info.Width;
        int height = rotated ? info.Width : info.Height;
        return new BitmapMetadata(width, height, 96.0, 96.0);
    }

    public bool IsMultiFrameImage(string filePath, string extension)
    {
        if (extension is not (".gif" or ".tif" or ".tiff"))
            return false;

        using var codec = SKCodec.Create(filePath);
        return codec is not null && codec.FrameCount > 1;
    }

    public bool IsHeicDecoderAvailable() => false;
    public bool IsHeicEncoderAvailable() => false;
    public bool IsWebpEncoderAvailable() => true;

    public IBitmapImage LoadFromFile(string filePath)
    {
        if (!System.IO.File.Exists(filePath))
            throw new FileNotFoundException("Image file not found.", filePath);

        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is ".heic" or ".heif" or ".hif")
            throw new NotSupportedException("HEIC/HEIF is not supported on non-Windows platforms.");

        using var codec = SKCodec.Create(filePath)
            ?? throw new InvalidDataException($"Unable to decode image file: {filePath}");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var decoded = SKBitmap.Decode(codec, info)
            ?? throw new InvalidDataException($"Unable to decode bitmap pixels: {filePath}");

        SKBitmap oriented = ApplyOrientation(decoded, codec.EncodedOrigin);
        if (!ReferenceEquals(oriented, decoded))
            decoded.Dispose();

        return new SkiaBitmapImage(oriented);
    }

    public IBitmapImage LoadFromBytes(byte[] encodedBytes)
    {
        ArgumentNullException.ThrowIfNull(encodedBytes);
        using var data = SKData.CreateCopy(encodedBytes);
        using var codec = SKCodec.Create(data)
            ?? throw new InvalidDataException("Unable to decode image bytes.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var decoded = SKBitmap.Decode(codec, info)
            ?? throw new InvalidDataException("Unable to decode bitmap pixels from bytes.");
        return new SkiaBitmapImage(decoded);
    }

    public IBitmapImage ResizeHighQuality(IBitmapImage source, int width, int height, bool preserveDpi = true)
    {
        SKBitmap src = Unwrap(source, out double hDpi, out double vDpi);
        var targetInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, src.AlphaType);
        var sampling = new SKSamplingOptions(SKCubicResampler.CatmullRom);
        SKBitmap resized = src.Resize(targetInfo, sampling)
            ?? throw new InvalidOperationException("Failed to resize bitmap with SkiaSharp.");

        return preserveDpi
            ? new SkiaBitmapImage(resized, hDpi, vDpi)
            : new SkiaBitmapImage(resized);
    }

    public IBitmapImage? TryCreateIndexedPngBitmap(IBitmapImage source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return null;
    }

    public IBitmapImage StitchVertical(IReadOnlyList<IBitmapImage> images)
    {
        if (images.Count == 0)
            throw new ArgumentException("At least one image is required.", nameof(images));

        int totalWidth = images.Max(img => img.Width);
        int totalHeight = images.Sum(img => img.Height);

        var stitched = new SKBitmap(new SKImageInfo(totalWidth, totalHeight, SKColorType.Bgra8888, SKAlphaType.Premul));
        try
        {
            using var canvas = new SKCanvas(stitched);
            canvas.Clear(SKColors.White);
            int currentY = 0;
            foreach (IBitmapImage item in images)
            {
                SKBitmap bmp = Unwrap(item, out _, out _);
                int x = (totalWidth - bmp.Width) / 2;
                canvas.DrawBitmap(bmp, x, currentY);
                currentY += bmp.Height;
            }
            return new SkiaBitmapImage(stitched);
        }
        catch
        {
            stitched.Dispose();
            throw;
        }
    }

    public void SplitRgbaAndEncodeJpeg(
        IBitmapImage source,
        int jpegQuality,
        bool extractAlpha,
        out byte[] jpegBytes,
        out byte[]? alphaBytes)
    {
        SKBitmap src = Unwrap(source, out _, out _);
        if (!extractAlpha)
        {
            alphaBytes = null;
            using var image = SKImage.FromBitmap(src);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, jpegQuality);
            jpegBytes = data.ToArray();
            return;
        }

        int w = src.Width;
        int h = src.Height;
        alphaBytes = new byte[w * h];

        using var bgra = EnsureBgraUnpremul(src, out bool ownsBgra);
        try
        {
            ReadOnlySpan<byte> srcBytes = bgra.GetPixelSpan();
            using var opaqueBmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
            Span<byte> dstBytes = opaqueBmp.GetPixelSpan();

            int pixelCount = w * h;
            for (int i = 0; i < pixelCount; i++)
            {
                int offset = i * 4;
                dstBytes[offset] = srcBytes[offset];
                dstBytes[offset + 1] = srcBytes[offset + 1];
                dstBytes[offset + 2] = srcBytes[offset + 2];
                dstBytes[offset + 3] = 255;
                alphaBytes[i] = srcBytes[offset + 3];
            }

            using var image = SKImage.FromBitmap(opaqueBmp);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, jpegQuality);
            jpegBytes = data.ToArray();
        }
        finally
        {
            if (ownsBgra)
                bgra.Dispose();
        }
    }

    public void SaveToFile(IBitmapImage image, string outputPath, ClickraImageFormat format, int quality = 90, string language = "")
    {
        using var fs = System.IO.File.Create(outputPath);
        SaveToStream(image, fs, format, quality, language);
    }

    public void SaveToStream(IBitmapImage image, Stream output, ClickraImageFormat format, int quality = 90, string language = "")
    {
        SKBitmap bmp = Unwrap(image, out _, out _);
        SKEncodedImageFormat skFormat = format switch
        {
            ClickraImageFormat.Png => SKEncodedImageFormat.Png,
            ClickraImageFormat.Jpeg => SKEncodedImageFormat.Jpeg,
            ClickraImageFormat.Webp => SKEncodedImageFormat.Webp,
            _ => throw new NotSupportedException($"Target image format '{format}' is not supported by SkiaSharp.")
        };

        int effectiveQuality = quality > 0 ? quality : 90;
        using var skImage = SKImage.FromBitmap(bmp);
        using var data = skImage.Encode(skFormat, effectiveQuality);
        if (data is null)
            throw new NotSupportedException($"SkiaSharp cannot encode image as {format}.");
        data.SaveTo(output);
    }

    private static SKBitmap Unwrap(IBitmapImage image, out double horizontalDpi, out double verticalDpi)
    {
        if (image is SkiaBitmapImage skia)
        {
            horizontalDpi = skia.HorizontalDpi;
            verticalDpi = skia.VerticalDpi;
            return skia.Bitmap;
        }
        throw new ArgumentException($"Expected {nameof(SkiaBitmapImage)}, got {image?.GetType().Name ?? "null"}.", nameof(image));
    }

    private static SKBitmap EnsureBgraUnpremul(SKBitmap src, out bool ownsCopy)
    {
        if (src.ColorType == SKColorType.Bgra8888 && src.AlphaType == SKAlphaType.Unpremul)
        {
            ownsCopy = false;
            return src;
        }

        var copy = new SKBitmap(new SKImageInfo(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        if (!src.CopyTo(copy, SKColorType.Bgra8888))
        {
            copy.Dispose();
            throw new InvalidOperationException("Failed to convert bitmap to BGRA8888.");
        }
        ownsCopy = true;
        return copy;
    }

    private static SKBitmap ApplyOrientation(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
            return bitmap;

        bool swapAxes = origin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;
        int targetW = swapAxes ? bitmap.Height : bitmap.Width;
        int targetH = swapAxes ? bitmap.Width : bitmap.Height;

        var rotated = new SKBitmap(new SKImageInfo(targetW, targetH, bitmap.ColorType, bitmap.AlphaType));
        using var canvas = new SKCanvas(rotated);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, targetW / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, targetW / 2f, targetH / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, 0, targetH / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Translate(targetW, 0);
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(targetW, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(targetW, 0);
                canvas.RotateDegrees(90);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, targetH);
                canvas.RotateDegrees(270);
                break;
            default:
                rotated.Dispose();
                return bitmap;
        }
        canvas.DrawBitmap(bitmap, 0, 0);
        return rotated;
    }
}
#endif
