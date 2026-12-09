using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Clickra.Core.Modules.Img.Shared.Infrastructure;
#pragma warning disable CA1416 // Validate platform compatibility

namespace Clickra.Core.Rendering;

/// <summary>Decoded bitmap wrapper backed by <see cref="System.Drawing.Bitmap"/> on Windows.</summary>
internal sealed class WindowsBitmapImage : IBitmapImage
{
    public WindowsBitmapImage(Bitmap bitmap)
    {
        Bitmap = bitmap ?? throw new ArgumentNullException(nameof(bitmap));
    }

    public Bitmap Bitmap { get; }
    public int Width => Bitmap.Width;
    public int Height => Bitmap.Height;
    public double HorizontalDpi => Bitmap.HorizontalResolution;
    public double VerticalDpi => Bitmap.VerticalResolution;

    public void Dispose() => Bitmap.Dispose();
}

/// <summary>Windows bitmap implementation wrapping GDI+, WIC/WinRT, and Imazen.WebP.</summary>
internal sealed class WindowsBitmapService : IBitmapService
{
    public static WindowsBitmapService Instance { get; } = new();

    private WindowsBitmapService()
    {
    }

    public BitmapMetadata GetMetadata(string filePath)
    {
        using Image image = Image.FromFile(filePath);
        return new BitmapMetadata(image.Width, image.Height, image.HorizontalResolution, image.VerticalResolution);
    }

    public bool IsMultiFrameImage(string filePath, string extension)
    {
        if (extension is not (".gif" or ".tif" or ".tiff")) return false;

        using var image = Image.FromFile(filePath);
        Guid dimension = extension == ".gif" ? FrameDimension.Time.Guid : FrameDimension.Page.Guid;
        return image.GetFrameCount(new FrameDimension(dimension)) > 1;
    }

    public bool IsHeicDecoderAvailable() => WicImageHelper.IsHeicDecoderAvailable();
    public bool IsHeicEncoderAvailable() => WicImageHelper.IsHeicEncoderAvailable();
    public bool IsWebpEncoderAvailable() => WicImageHelper.IsWebpEncoderAvailable();

    public IBitmapImage LoadFromFile(string filePath) =>
        new WindowsBitmapImage(WicImageHelper.LoadImageSafely(filePath));

    public IBitmapImage LoadFromBytes(byte[] encodedBytes)
    {
        var ms = new MemoryStream(encodedBytes);
        try
        {
            return new WindowsBitmapImage(new Bitmap(ms));
        }
        catch
        {
            ms.Dispose();
            throw;
        }
    }

    public IBitmapImage ResizeHighQuality(IBitmapImage source, int width, int height, bool preserveDpi = true)
    {
        Bitmap src = Unwrap(source);
        PixelFormat pixelFormat = preserveDpi ? PixelFormat.Format32bppPArgb : PixelFormat.Format32bppArgb;
        var target = new Bitmap(width, height, pixelFormat);
        try
        {
            if (preserveDpi && src.HorizontalResolution > 0 && src.VerticalResolution > 0)
                target.SetResolution(src.HorizontalResolution, src.VerticalResolution);

            using var g = Graphics.FromImage(target);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            if (!preserveDpi)
                g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (preserveDpi)
                g.DrawImage(src, new Rectangle(0, 0, width, height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel);
            else
                g.DrawImage(src, 0, 0, width, height);
            return new WindowsBitmapImage(target);
        }
        catch
        {
            target.Dispose();
            throw;
        }
    }

    public IBitmapImage? TryCreateIndexedPngBitmap(IBitmapImage source, CancellationToken cancellationToken)
    {
        Bitmap src = Unwrap(source);
        int width = src.Width;
        int height = src.Height;
        var rectangle = new Rectangle(0, 0, width, height);
        BitmapData sourceData = src.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            if (!TryCollectPalette(sourceData, width, height, cancellationToken, out var paletteMap, out var paletteColors))
                return null;

            var indexed = new Bitmap(width, height, PixelFormat.Format8bppIndexed);
            try
            {
                if (src.HorizontalResolution > 0 && src.VerticalResolution > 0)
                    indexed.SetResolution(src.HorizontalResolution, src.VerticalResolution);

                ColorPalette palette = indexed.Palette;
                for (int i = 0; i < paletteColors.Count; i++)
                    palette.Entries[i] = paletteColors[i];
                indexed.Palette = palette;

                BitmapData indexedData = indexed.LockBits(rectangle, ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
                try
                {
                    WriteIndexedPixels(sourceData, indexedData, width, height, paletteMap, cancellationToken);
                }
                finally
                {
                    indexed.UnlockBits(indexedData);
                }

                return new WindowsBitmapImage(indexed);
            }
            catch
            {
                indexed.Dispose();
                throw;
            }
        }
        finally
        {
            src.UnlockBits(sourceData);
        }
    }

    public IBitmapImage StitchVertical(IReadOnlyList<IBitmapImage> images)
    {
        if (images.Count == 0)
            throw new ArgumentException("At least one image is required.", nameof(images));

        int totalWidth = images.Max(img => img.Width);
        int totalHeight = images.Sum(img => img.Height);

        var stitched = new Bitmap(totalWidth, totalHeight);
        try
        {
            using var gfx = Graphics.FromImage(stitched);
            gfx.Clear(Color.White);
            int currentY = 0;
            foreach (IBitmapImage item in images)
            {
                Bitmap bmp = Unwrap(item);
                int x = (totalWidth - bmp.Width) / 2;
                gfx.DrawImage(bmp, x, currentY, bmp.Width, bmp.Height);
                currentY += bmp.Height;
            }
            return new WindowsBitmapImage(stitched);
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
        out byte[] jpegBytes,
        out byte[]? alphaBytes,
        bool extractAlpha)
    {
        Bitmap bmp = Unwrap(source);
        if (!extractAlpha)
        {
            alphaBytes = null;
            using var msJpg = new MemoryStream();
            SaveJpegWithQuality(bmp, msJpg, jpegQuality);
            jpegBytes = msJpg.ToArray();
            return;
        }

        int w = bmp.Width;
        int h = bmp.Height;
        SplitArgbChannels(bmp, w, h, out byte[] rgbBytes, out alphaBytes);
        using var rgbBmp = BuildRgbBitmap(rgbBytes, w, h);
        using var msRgbJpg = new MemoryStream();
        SaveJpegWithQuality(rgbBmp, msRgbJpg, jpegQuality);
        jpegBytes = msRgbJpg.ToArray();
    }

    public void SaveToFile(IBitmapImage image, string outputPath, ClickraImageFormat format, int quality = 90, string language = "")
    {
        Bitmap bmp = Unwrap(image);
        switch (format)
        {
            case ClickraImageFormat.Webp:
                WicImageHelper.SaveAsWebp(bmp, outputPath, quality);
                break;
            case ClickraImageFormat.Heic:
                WicImageHelper.SaveAsHeic(bmp, outputPath, quality, language);
                break;
            case ClickraImageFormat.Jpeg:
                if (quality <= 0)
                    bmp.Save(outputPath, ImageFormat.Jpeg);
                else
                    using (var fs = System.IO.File.Create(outputPath))
                        SaveJpegWithQuality(bmp, fs, quality);
                break;
            case ClickraImageFormat.Png:
                bmp.Save(outputPath, ImageFormat.Png);
                break;
            case ClickraImageFormat.Bmp:
                bmp.Save(outputPath, ImageFormat.Bmp);
                break;
            case ClickraImageFormat.Gif:
                bmp.Save(outputPath, ImageFormat.Gif);
                break;
            case ClickraImageFormat.Tiff:
                bmp.Save(outputPath, ImageFormat.Tiff);
                break;
            default:
                throw new NotSupportedException($"Unsupported target image format: {format}");
        }
    }

    public void SaveToStream(IBitmapImage image, Stream output, ClickraImageFormat format, int quality = 90, string language = "")
    {
        Bitmap bmp = Unwrap(image);
        switch (format)
        {
            case ClickraImageFormat.Png:
                bmp.Save(output, ImageFormat.Png);
                break;
            case ClickraImageFormat.Jpeg:
                SaveJpegWithQuality(bmp, output, quality);
                break;
            case ClickraImageFormat.Bmp:
                bmp.Save(output, ImageFormat.Bmp);
                break;
            case ClickraImageFormat.Gif:
                bmp.Save(output, ImageFormat.Gif);
                break;
            case ClickraImageFormat.Tiff:
                bmp.Save(output, ImageFormat.Tiff);
                break;
            default:
                throw new NotSupportedException($"Unsupported stream image format: {format}");
        }
    }

    private static Bitmap Unwrap(IBitmapImage image)
    {
        if (image is WindowsBitmapImage win)
            return win.Bitmap;
        throw new ArgumentException($"Expected {nameof(WindowsBitmapImage)}, got {image?.GetType().Name ?? "null"}.", nameof(image));
    }

    private static void SplitArgbChannels(Bitmap bmp, int targetW, int targetH,
        out byte[] rgbBytes, out byte[] alphaBytes)
    {
        rgbBytes = new byte[targetW * targetH * 3];
        alphaBytes = new byte[targetW * targetH];

        var rect = new Rectangle(0, 0, targetW, targetH);
        BitmapData bmpData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int bytesCount = bmpData.Stride * targetH;
        byte[] argbValues = new byte[bytesCount];
        Marshal.Copy(bmpData.Scan0, argbValues, 0, bytesCount);
        bmp.UnlockBits(bmpData);

        int rgbIndex = 0;
        int alphaIndex = 0;
        for (int y = 0; y < targetH; y++)
        {
            int rowOffset = y * bmpData.Stride;
            for (int x = 0; x < targetW; x++)
            {
                int pixelOffset = rowOffset + (x * 4);
                rgbBytes[rgbIndex++] = argbValues[pixelOffset + 2];
                rgbBytes[rgbIndex++] = argbValues[pixelOffset + 1];
                rgbBytes[rgbIndex++] = argbValues[pixelOffset];
                alphaBytes[alphaIndex++] = argbValues[pixelOffset + 3];
            }
        }
    }

    private static Bitmap BuildRgbBitmap(byte[] rgbBytes, int targetW, int targetH)
    {
        var rgbBmp = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
        var rgbRect = new Rectangle(0, 0, targetW, targetH);
        BitmapData rgbBmpData = rgbBmp.LockBits(rgbRect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
        int rgbStride = rgbBmpData.Stride;
        byte[] rgbValues = new byte[rgbStride * targetH];

        int srcIndex = 0;
        for (int y = 0; y < targetH; y++)
        {
            int rowOffset = y * rgbStride;
            for (int x = 0; x < targetW; x++)
            {
                int pixelOffset = rowOffset + (x * 3);
                rgbValues[pixelOffset] = rgbBytes[srcIndex + 2];
                rgbValues[pixelOffset + 1] = rgbBytes[srcIndex + 1];
                rgbValues[pixelOffset + 2] = rgbBytes[srcIndex];
                srcIndex += 3;
            }
        }

        Marshal.Copy(rgbValues, 0, rgbBmpData.Scan0, rgbValues.Length);
        rgbBmp.UnlockBits(rgbBmpData);
        return rgbBmp;
    }

    private static void SaveJpegWithQuality(Image img, Stream stream, long quality)
    {
        ImageCodecInfo? encoder = ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
        if (encoder is null)
        {
            img.Save(stream, ImageFormat.Jpeg);
            return;
        }
        using var encoderParameters = new EncoderParameters(1);
        encoderParameters.Param[0] = new EncoderParameter(Encoder.Quality, quality);
        img.Save(stream, encoder, encoderParameters);
    }

    private static bool TryCollectPalette(
        BitmapData sourceData,
        int width,
        int height,
        CancellationToken cancellationToken,
        out Dictionary<int, byte> paletteMap,
        out List<Color> paletteColors)
    {
        int rowBytes = checked(width * 4);
        var row = new byte[rowBytes];
        paletteMap = new Dictionary<int, byte>();
        paletteColors = new List<Color>(256);

        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Marshal.Copy(GetRowPointer(sourceData, y, height), row, 0, rowBytes);
            for (int x = 0; x < width; x++)
            {
                int argbValue = ReadArgb(row, x);
                if (paletteMap.ContainsKey(argbValue))
                    continue;
                if (paletteMap.Count == 256)
                    return false;

                byte index = checked((byte)paletteMap.Count);
                paletteMap.Add(argbValue, index);
                paletteColors.Add(Color.FromArgb(argbValue));
            }
        }

        return true;
    }

    private static void WriteIndexedPixels(
        BitmapData sourceData,
        BitmapData indexedData,
        int width,
        int height,
        IReadOnlyDictionary<int, byte> paletteMap,
        CancellationToken cancellationToken)
    {
        int rowBytes = checked(width * 4);
        var row = new byte[rowBytes];
        int indexedStride = Math.Abs(indexedData.Stride);
        var indexedRow = new byte[indexedStride];

        for (int y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Marshal.Copy(GetRowPointer(sourceData, y, height), row, 0, rowBytes);
            Array.Clear(indexedRow, 0, indexedRow.Length);
            for (int x = 0; x < width; x++)
                indexedRow[x] = paletteMap[ReadArgb(row, x)];
            Marshal.Copy(indexedRow, 0, GetRowPointer(indexedData, y, height), indexedStride);
        }
    }

    private static int ReadArgb(byte[] row, int x)
    {
        int offset = x * 4;
        return (row[offset + 3] << 24) |
               (row[offset + 2] << 16) |
               (row[offset + 1] << 8) |
                row[offset];
    }

    private static IntPtr GetRowPointer(BitmapData data, int y, int height) =>
        data.Stride >= 0
            ? IntPtr.Add(data.Scan0, y * data.Stride)
            : IntPtr.Add(data.Scan0, (height - 1 - y) * -data.Stride);
}
