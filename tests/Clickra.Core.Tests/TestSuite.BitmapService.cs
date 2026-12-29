using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Clickra.Core.Modules.Pdf.Compression.Processing;
using Clickra.Core.Rendering;
using SkiaSharp;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterBitmapServiceTests(TestRunner runner)
    {
        runner.Run("Bitmap service contract: Windows implementation", () =>
            BitmapServiceContractTests.RunContract(WindowsBitmapService.Instance));
        runner.Run("Bitmap service contract: Skia implementation", () =>
            BitmapServiceContractTests.RunContract(SkiaBitmapService.Instance));
        runner.Run("Bitmap service contract: cross-platform classification and resize parity",
            BitmapServiceContractTests.RunCrossPlatformParityContract);
    }
}

internal static class BitmapServiceContractTests
{
    public static void RunContract(IBitmapService service)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"clickra-bmp-contract-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            CheckFileRoundTrips(service, tempDir);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }

        CheckGrayscalePixels(service);
        CheckGrayscaleJpegSizes(service);
        CheckInvalidArgumentsAreRejected(service);
        CheckRgbPixels(service);
    }

    private static void AssertSize(IBitmapImage image, int width, int height, string what) =>
        Assert(image.Width == width && image.Height == height, $"{what}: expected {width}x{height}, got {image.Width}x{image.Height}");

    private static void AssertStartsLikeJpeg(byte[] bytes, string what) =>
        Assert(bytes.Length > 2 && bytes[0] == 0xFF && bytes[1] == 0xD8, $"{what} must start with SOI marker");

    private static void AssertThrows<TException>(Action action, string failureMessage) where TException : Exception
    {
        bool threw = false;
        try { action(); }
        catch (TException) { threw = true; }
        Assert(threw, failureMessage);
    }

    /// <summary>Loads, resizes, stitches, splits and saves two PNG files.</summary>
    private static void CheckFileRoundTrips(IBitmapService service, string tempDir)
    {
        string pngPath = Path.Combine(tempDir, "sample.png");
        string alphaPath = Path.Combine(tempDir, "alpha.png");
        byte[] pngBytes = CreateSamplePngBytes(64, 48, transparentStrip: false);
        File.WriteAllBytes(pngPath, pngBytes);
        File.WriteAllBytes(alphaPath, CreateSamplePngBytes(32, 24, transparentStrip: true));

        BitmapMetadata meta = service.GetMetadata(pngPath);
        Assert(meta.Width == 64 && meta.Height == 48, $"Expected 64x48 metadata, got {meta.Width}x{meta.Height}");
        Assert(meta.HorizontalDpi > 0 && meta.VerticalDpi > 0, "DPI must be positive");
        Assert(service.IsWebpEncoderAvailable(), "WebP encoder must be available");
        Assert(!service.IsMultiFrameImage(pngPath, ".png"), "PNG must not report multi-frame");

        using IBitmapImage fromFile = service.LoadFromFile(pngPath);
        using IBitmapImage fromBytes = service.LoadFromBytes(pngBytes);
        AssertSize(fromFile, 64, 48, "LoadFromFile");
        AssertSize(fromBytes, 64, 48, "LoadFromBytes");

        using IBitmapImage resized = service.ResizeHighQuality(fromFile, 32, 24);
        AssertSize(resized, 32, 24, "ResizeHighQuality");

        using IBitmapImage alphaImg = service.LoadFromFile(alphaPath);
        using IBitmapImage stitched = service.StitchVertical([fromFile, alphaImg]);
        AssertSize(stitched, 64, 72, "StitchVertical");

        CheckAlphaSplit(service, fromFile, alphaImg);
        CheckSavedFormats(service, resized, tempDir);
        _ = service.TryCreateIndexedPngBitmap(fromFile, CancellationToken.None);
    }

    private static void CheckAlphaSplit(IBitmapService service, IBitmapImage opaque, IBitmapImage transparent)
    {
        service.SplitRgbaAndEncodeJpeg(transparent, 80, extractAlpha: true, out byte[] jpgBytes, out byte[]? alphaChannel);
        AssertStartsLikeJpeg(jpgBytes, "JPEG output");
        Assert(alphaChannel is not null && alphaChannel.Length == 32 * 24, "Extracted alpha channel size mismatch");
        Assert(alphaChannel![0] == 0 && alphaChannel[(32 * 24) - 1] == 255, "Alpha channel values were not preserved");

        using var reuseStream = new MemoryStream();
        service.SaveToStream(transparent, reuseStream, ClickraImageFormat.Png);
        Assert(reuseStream.Length > 8, "Source image must remain usable (not double-disposed) after SplitRgbaAndEncodeJpeg");

        service.SplitRgbaAndEncodeJpeg(opaque, 80, extractAlpha: false, out byte[] opaqueJpg, out byte[]? noAlpha);
        AssertStartsLikeJpeg(opaqueJpg, "Opaque JPEG");
        Assert(noAlpha is null, "Alpha channel must be null when extractAlpha is false");
    }

    private static void CheckSavedFormats(IBitmapService service, IBitmapImage image, string tempDir)
    {
        foreach (var (format, ext) in new[]
        {
            (ClickraImageFormat.Png, ".png"),
            (ClickraImageFormat.Jpeg, ".jpg"),
            (ClickraImageFormat.Webp, ".webp"),
        })
        {
            string outPath = Path.Combine(tempDir, $"out{ext}");
            service.SaveToFile(image, outPath, format, 85);
            Assert(File.Exists(outPath) && new FileInfo(outPath).Length > 0, $"Saved {format} file is empty");
            using IBitmapImage decoded = service.LoadFromFile(outPath);
            AssertSize(decoded, image.Width, image.Height, $"Re-decoded {format}");
        }

        using var stream = new MemoryStream();
        service.SaveToStream(image, stream, ClickraImageFormat.Png);
        Assert(stream.Length > 8, "SaveToStream PNG produced empty stream");
    }

    private static byte[] CreateGrayPixels() =>
        Enumerable.Range(0, 16 * 16).Select(i => (byte)(i % 4 * 60)).ToArray();

    private static void CheckGrayscalePixels(IBitmapService service)
    {
        byte[] grayRaw = CreateGrayPixels();
        using IBitmapImage grayBmp = service.LoadFromRawPixels(16, 16, 1, grayRaw);
        AssertSize(grayBmp, 16, 16, "Raw gray bitmap");
        Assert(service.CountDistinctColors(grayBmp, 257) == 4, "Expected 4 distinct colors in grayRaw.");
        byte[] grayRoundtrip = service.EncodeRawPixels(grayBmp, 1);
        Assert(grayRoundtrip.Length == 256 && grayRoundtrip[1] == grayRaw[1], "Expected 1-channel raw pixel roundtrip.");
        Assert(PdfImageStreamCodec.IsSupportedJpegStream(service.EncodeJpeg(grayBmp, 1, 80), 1),
            "Expected 1-channel grayscale JPEG SOF0 component count == 1.");
    }

    /// <summary>One-channel JPEGs at a single pixel, at odd widths, and at a large size.</summary>
    private static void CheckGrayscaleJpegSizes(IBitmapService service)
    {
        foreach (var (width, height) in new[] { (1, 1), (17, 13), (101, 63), (2048, 1024) })
        {
            byte[] pixels = new byte[width * height];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = (byte)((i * 29) & 0xFF);
            using IBitmapImage image = service.LoadFromRawPixels(width, height, 1, pixels);
            byte[] jpeg = service.EncodeJpeg(image, 1, 80);
            Assert(PdfImageStreamCodec.IsSupportedJpegStream(jpeg, 1), $"Expected 1-channel grayscale JPEG for {width}x{height}.");
            using IBitmapImage decoded = service.LoadFromBytes(jpeg);
            AssertSize(decoded, width, height, "Decoded grayscale JPEG");
        }
    }

    private static void CheckInvalidArgumentsAreRejected(IBitmapService service)
    {
        using IBitmapImage gray = service.LoadFromRawPixels(16, 16, 1, CreateGrayPixels());
        AssertThrows<ArgumentOutOfRangeException>(() => service.EncodeJpeg(gray, 4, 80),
            "EncodeJpeg must reject unsupported channel count 4.");
        AssertThrows<ArgumentOutOfRangeException>(() => service.LoadFromRawPixels(0, 10, 1, Array.Empty<byte>()).Dispose(),
            "LoadFromRawPixels must reject zero width.");

#if !WINDOWS
        if (ReferenceEquals(service, WindowsBitmapService.Instance))
        {
            AssertThrows<PlatformNotSupportedException>(() => service.EncodeJpeg(gray, 1, 80),
                "WindowsBitmapService on non-WINDOWS target must throw PlatformNotSupportedException for 1-ch JPEG.");
        }
#endif
    }

    private static void CheckRgbPixels(IBitmapService service)
    {
        byte[] rgbRaw = new byte[16 * 16 * 3];
        for (int i = 0; i < 256; i++)
        {
            rgbRaw[i * 3] = (byte)i;
            rgbRaw[i * 3 + 1] = (byte)(255 - i);
            rgbRaw[i * 3 + 2] = (byte)((i * 3) & 0xFF);
        }
        using IBitmapImage rgbBmp = service.LoadFromRawPixels(16, 16, 3, rgbRaw);
        Assert(service.CountDistinctColors(rgbBmp, 257) == 256, "Expected 256 distinct colors.");
        Assert(PdfImageStreamCodec.IsSupportedJpegStream(service.EncodeJpeg(rgbBmp, 3, 80), 3),
            "Expected 3-channel RGB JPEG SOF0 component count == 3.");
    }

    public static void RunCrossPlatformParityContract()
    {
        const int w = 64;
        const int h = 48;
        byte[] raw = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int idx = (y * w + x) * 3;
                if (x >= 16 && x < 48 && y >= 12 && y < 36)
                {
                    raw[idx] = 20; raw[idx + 1] = 120; raw[idx + 2] = 220;
                }
                else
                {
                    raw[idx] = (byte)(x * 4);
                    raw[idx + 1] = (byte)(y * 5);
                    raw[idx + 2] = (byte)((x + y) * 2);
                }
            }
        }

        using IBitmapImage winImg = WindowsBitmapService.Instance.LoadFromRawPixels(w, h, 3, raw);
        using IBitmapImage skiaImg = SkiaBitmapService.Instance.LoadFromRawPixels(w, h, 3, raw);

        BitmapColorProfile winProfile = WindowsBitmapService.Instance.AnalyzeColorProfile(winImg, 257);
        BitmapColorProfile skiaProfile = SkiaBitmapService.Instance.AnalyzeColorProfile(skiaImg, 257);
        Assert(winProfile.DistinctColors == skiaProfile.DistinctColors,
            $"Color count mismatch: win={winProfile.DistinctColors}, skia={skiaProfile.DistinctColors}");
        Assert(Math.Abs(winProfile.Top16Coverage - skiaProfile.Top16Coverage) < 1e-9,
            $"Top16 coverage mismatch: win={winProfile.Top16Coverage}, skia={skiaProfile.Top16Coverage}");

        byte[] areaA = ManagedPixelResizer.ResizeArea(raw, w, h, 32, 24, 3);
        byte[] areaB = ManagedPixelResizer.ResizeArea(raw, w, h, 32, 24, 3);
        Assert(areaA.Length == 32 * 24 * 3 && areaA.SequenceEqual(areaB),
            "ManagedPixelResizer.ResizeArea must be deterministic.");

        using IBitmapImage winResized = WindowsBitmapService.Instance.ResizeHighQuality(winImg, 32, 24, preserveDpi: false);
        using IBitmapImage skiaResized = SkiaBitmapService.Instance.ResizeHighQuality(skiaImg, 32, 24, preserveDpi: false);
        byte[] winPx = WindowsBitmapService.Instance.EncodeRawPixels(winResized, 3);
        byte[] skiaPx = SkiaBitmapService.Instance.EncodeRawPixels(skiaResized, 3);
        Assert(winPx.Length == skiaPx.Length, "Resized pixel buffer length mismatch.");

        long absSum = 0;
        for (int i = 0; i < winPx.Length; i++)
            absSum += Math.Abs(winPx[i] - skiaPx[i]);
        double meanAbsDiff = (double)absSum / winPx.Length;
        Assert(meanAbsDiff <= 8.0, $"Cross-platform ResizeHighQuality meanAbsDiff too high: {meanAbsDiff:F2}");
    }

    private static byte[] CreateSamplePngBytes(int width, int height, bool transparentStrip)
    {
        using var bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte alpha = transparentStrip && y < height / 2 ? (byte)0 : (byte)255;
                bmp.SetPixel(x, y, new SKColor((byte)(x * 4), (byte)(y * 4), 120, alpha));
            }
        }
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
