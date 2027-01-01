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

    public bool IsHeicDecoderAvailable()
    {
#if !WINDOWS
        return MacImageIoInterop.IsSupported && MacImageIoInterop.CanDecodeHeic();
#else
        return false;
#endif
    }

    public bool IsHeicEncoderAvailable()
    {
#if !WINDOWS
        return MacImageIoInterop.IsSupported && MacImageIoInterop.CanEncodeHeic();
#else
        return false;
#endif
    }
    public bool IsWebpEncoderAvailable() => true;

    public bool CanSave(ClickraImageFormat format) => format switch
    {
        ClickraImageFormat.Png or ClickraImageFormat.Jpeg or ClickraImageFormat.Webp or ClickraImageFormat.Gif => true,
        ClickraImageFormat.Heic => IsHeicEncoderAvailable(),
        _ => false,
    };

    public IBitmapImage LoadFromFile(string filePath)
    {
        if (!System.IO.File.Exists(filePath))
            throw new FileNotFoundException("Image file not found.", filePath);

        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext is ".heic" or ".heif" or ".hif")
        {
#if !WINDOWS
            if (MacImageIoInterop.IsSupported && MacImageIoInterop.CanDecodeHeic())
                return LoadViaMacImageIo(filePath);
#endif
            throw new NotSupportedException("HEIC/HEIF is not supported on this platform.");
        }
#if !WINDOWS
        if (ext is ".tif" or ".tiff" && MacImageIoInterop.IsSupported)
            return LoadViaMacImageIo(filePath);
#endif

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
        var sampling = width < src.Width || height < src.Height
            ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
            : new SKSamplingOptions(SKCubicResampler.Mitchell);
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
            return new SkiaBitmapImage(stitched, images[0].HorizontalDpi, images[0].VerticalDpi);
        }
        catch
        {
            stitched.Dispose();
            throw;
        }
    }

    public IBitmapImage Turn(IBitmapImage source, ImageTurn turn) => Rebuild(
        source,
        turn.SwapsSides() ? source.Height : source.Width,
        turn.SwapsSides() ? source.Width : source.Height,
        (from, to) => PixelMover.Turn(from, to, turn),
        swapDpi: turn.SwapsSides());

    public IBitmapImage Crop(IBitmapImage source, PixelArea area) => Rebuild(
        source,
        area.Width,
        area.Height,
        (from, to) => PixelMover.Crop(from, to, area),
        swapDpi: false);

    private delegate void PixelCopy(PixelMover.Plane from, PixelMover.Plane to);

    private static SkiaBitmapImage Rebuild(IBitmapImage source, int width, int height, PixelCopy copy, bool swapDpi)
    {
        SKBitmap src = Unwrap(source, out double hDpi, out double vDpi);
        SKBitmap bgra = EnsureBgraUnpremul(src, out bool ownsBgra);
        var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        try
        {
            copy(AsPlane(bgra), AsPlane(target));
            return swapDpi ? new SkiaBitmapImage(target, vDpi, hDpi) : new SkiaBitmapImage(target, hDpi, vDpi);
        }
        catch
        {
            target.Dispose();
            throw;
        }
        finally
        {
            if (ownsBgra)
                bgra.Dispose();
        }
    }

    private static PixelMover.Plane AsPlane(SKBitmap bitmap) => new(
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bitmap.GetPixelSpan()),
        bitmap.Width,
        bitmap.Height,
        bitmap.RowBytes / sizeof(uint));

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

        SKBitmap bgra = EnsureBgraUnpremul(src, out bool ownsBgra);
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
#if !WINDOWS
        if (format == ClickraImageFormat.Heic)
        {
            SKBitmap bmp = Unwrap(image, out _, out _);
            SKBitmap bgra = EnsureBgraUnpremul(bmp, out bool ownsBgra);
            try
            {
                MacImageIoInterop.EncodeBgra32ToHeicFile(outputPath, bgra.GetPixelSpan(), bgra.Width, bgra.Height, bgra.RowBytes, quality);
            }
            finally
            {
                if (ownsBgra)
                    bgra.Dispose();
            }
            return;
        }
#endif
        using var fs = System.IO.File.Create(outputPath);
        SaveToStream(image, fs, format, quality, language);
    }

#if !WINDOWS
    private static SkiaBitmapImage LoadViaMacImageIo(string filePath)
    {
        byte[] bgra = MacImageIoInterop.DecodeFileToBgra32(filePath, out int width, out int height);
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        var bitmap = new SKBitmap(info);
        bgra.AsSpan().CopyTo(bitmap.GetPixelSpan());
        return new SkiaBitmapImage(bitmap);
    }
#endif

    public void SaveToStream(IBitmapImage image, Stream output, ClickraImageFormat format, int quality = 90, string language = "")
    {
        SKBitmap bmp = Unwrap(image, out double hDpi, out double vDpi);
        if (format == ClickraImageFormat.Gif)
        {
            SKBitmap bgra = EnsureBgraUnpremul(bmp, out bool ownsBgra);
            try
            {
                ManagedGifEncoder.EncodeBgra32(output, bgra.GetPixelSpan(), bgra.Width, bgra.Height, bgra.RowBytes);
            }
            finally
            {
                if (ownsBgra)
                    bgra.Dispose();
            }
            return;
        }
#if !WINDOWS
        if (format == ClickraImageFormat.Heic)
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"clickra-heic-{Guid.NewGuid():N}.heic");
            try
            {
                SaveToFile(image, tempFile, ClickraImageFormat.Heic, quality, language);
                using var tempStream = File.OpenRead(tempFile);
                tempStream.CopyTo(output);
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { /* best-effort cleanup */ }
            }
            return;
        }
#endif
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

        byte[] encoded = data.ToArray();
        if (hDpi > 0 && vDpi > 0)
        {
            encoded = ImageDpiMetadataHelper.ApplyDpiMetadata(encoded, format, hDpi, vDpi);
        }

        output.Write(encoded, 0, encoded.Length);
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

        Action<SKCanvas>? transform = origin switch
        {
            SKEncodedOrigin.TopRight => c => c.Scale(-1, 1, targetW / 2f, 0),
            SKEncodedOrigin.BottomRight => c => c.RotateDegrees(180, targetW / 2f, targetH / 2f),
            SKEncodedOrigin.BottomLeft => c => c.Scale(1, -1, 0, targetH / 2f),
            SKEncodedOrigin.LeftTop => c => { c.Translate(targetW, 0); c.RotateDegrees(90); c.Scale(1, -1); },
            SKEncodedOrigin.RightTop => c => { c.Translate(targetW, 0); c.RotateDegrees(90); },
            SKEncodedOrigin.RightBottom => c => { c.Translate(targetW, 0); c.RotateDegrees(90); c.Scale(-1, 1); },
            SKEncodedOrigin.LeftBottom => c => { c.Translate(0, targetH); c.RotateDegrees(270); },
            _ => null,
        };
        if (transform is null)
            return bitmap;

        var rotated = new SKBitmap(new SKImageInfo(targetW, targetH, bitmap.ColorType, bitmap.AlphaType));
        using var canvas = new SKCanvas(rotated);
        transform(canvas);
        canvas.DrawBitmap(bitmap, 0, 0);
        return rotated;
    }

    public IBitmapImage LoadFromRawPixels(int width, int height, int channels, byte[] pixels)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Dimensions must be positive.");
        if (channels is not (1 or 3 or 4))
            throw new ArgumentOutOfRangeException(nameof(channels), "Supported channel counts are 1, 3, and 4.");
        int expected = checked(width * height * channels);
        if (pixels == null || pixels.Length < expected)
            throw new ArgumentException($"Expected at least {expected} pixel bytes.", nameof(pixels));

        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        IntPtr dstPtr = bitmap.GetPixels();
        int rowBytes = width * 4;
        byte[] row = new byte[rowBytes];
        for (int y = 0; y < height; y++)
        {
            BitmapPixelHelper.PackRowToBgra32(pixels, y * width * channels, width, channels, row);
            System.Runtime.InteropServices.Marshal.Copy(row, 0, IntPtr.Add(dstPtr, y * bitmap.RowBytes), rowBytes);
        }
        return new SkiaBitmapImage(bitmap);
    }

    public BitmapColorProfile AnalyzeColorProfile(IBitmapImage image, int maxDistinctToCount = 257)
    {
        if (maxDistinctToCount <= 0) return new BitmapColorProfile(0, 0.0);
        SKBitmap src = Unwrap(image, out _, out _);
        SKBitmap bgra = EnsureBgraUnpremul(src, out bool ownsBgra);
        try
        {
            var counts = new Dictionary<int, int>(Math.Min(maxDistinctToCount, 512));
            IntPtr ptr = bgra.GetPixels();
            int rowBytes = bgra.Width * 4;
            byte[] row = new byte[rowBytes];
            for (int y = 0; y < bgra.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(ptr, y * bgra.RowBytes), row, 0, rowBytes);
                BitmapColorAnalyzer.AccumulateBgraRow(row, bgra.Width, counts);
            }
            return BitmapColorAnalyzer.BuildProfile(counts, (long)bgra.Width * bgra.Height, maxDistinctToCount);
        }
        finally
        {
            if (ownsBgra) bgra.Dispose();
        }
    }

    public int CountDistinctColors(IBitmapImage image, int maxToCount = 257)
    {
        if (maxToCount <= 0) return 0;
        SKBitmap src = Unwrap(image, out _, out _);
        SKBitmap bgra = EnsureBgraUnpremul(src, out bool ownsBgra);
        try
        {
            var seen = new HashSet<int>(Math.Min(maxToCount, 512));
            IntPtr ptr = bgra.GetPixels();
            int rowBytes = bgra.Width * 4;
            byte[] row = new byte[rowBytes];
            for (int y = 0; y < bgra.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(ptr, y * bgra.RowBytes), row, 0, rowBytes);
                for (int x = 0; x < bgra.Width; x++)
                {
                    int off = x * 4;
                    int rgb = (row[off + 2] << 16) | (row[off + 1] << 8) | row[off];
                    if (seen.Add(rgb) && seen.Count >= maxToCount)
                        return seen.Count;
                }
            }
            return seen.Count;
        }
        finally
        {
            if (ownsBgra) bgra.Dispose();
        }
    }

    public byte[] EncodeRawPixels(IBitmapImage image, int channels)
    {
        if (channels is not (1 or 3))
            throw new ArgumentOutOfRangeException(nameof(channels), "Supported output channel counts are 1 and 3.");
        SKBitmap src = Unwrap(image, out _, out _);
        SKBitmap bgra = EnsureBgraUnpremul(src, out bool ownsBgra);
        try
        {
            byte[] output = new byte[checked(bgra.Width * bgra.Height * channels)];
            IntPtr ptr = bgra.GetPixels();
            int rowBytes = bgra.Width * 4;
            byte[] row = new byte[rowBytes];
            for (int y = 0; y < bgra.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(ptr, y * bgra.RowBytes), row, 0, rowBytes);
                int dstRow = y * bgra.Width * channels;
                BitmapPixelHelper.UnpackBgra32Row(row, output, dstRow, bgra.Width, channels);
            }
            return output;
        }
        finally
        {
            if (ownsBgra) bgra.Dispose();
        }
    }

    public byte[] EncodeJpeg(IBitmapImage image, int channels, int quality)
    {
        if (channels is not (1 or 3))
            throw new ArgumentOutOfRangeException(nameof(channels), "Supported JPEG channel counts are 1 and 3.");
        int q = Math.Clamp(quality, 1, 100);
        if (channels == 3)
        {
            using var ms = new MemoryStream();
            SaveToStream(image, ms, ClickraImageFormat.Jpeg, q);
            return ms.ToArray();
        }

        byte[] gray = EncodeRawPixels(image, 1);
        using var grayBmp = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Gray8, SKAlphaType.Opaque));
        IntPtr dstPtr = grayBmp.GetPixels();
        for (int y = 0; y < image.Height; y++)
            System.Runtime.InteropServices.Marshal.Copy(gray, y * image.Width, IntPtr.Add(dstPtr, y * grayBmp.RowBytes), image.Width);
        using SKData encoded = grayBmp.Encode(SKEncodedImageFormat.Jpeg, q)
            ?? throw new InvalidOperationException("Failed to encode grayscale JPEG.");
        return encoded.ToArray();
    }
}
#endif
