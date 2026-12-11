using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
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
            string pngPath = Path.Combine(tempDir, "sample.png");
            string alphaPath = Path.Combine(tempDir, "alpha.png");
            byte[] pngBytes = CreateSamplePngBytes(64, 48, transparentStrip: false);
            byte[] alphaBytesFile = CreateSamplePngBytes(32, 24, transparentStrip: true);
            File.WriteAllBytes(pngPath, pngBytes);
            File.WriteAllBytes(alphaPath, alphaBytesFile);

            BitmapMetadata meta = service.GetMetadata(pngPath);
            Assert(meta.Width == 64 && meta.Height == 48, $"Expected 64x48 metadata, got {meta.Width}x{meta.Height}");
            Assert(meta.HorizontalDpi > 0 && meta.VerticalDpi > 0, "DPI must be positive");
            Assert(service.IsWebpEncoderAvailable(), "WebP encoder must be available");
            Assert(!service.IsMultiFrameImage(pngPath, ".png"), "PNG must not report multi-frame");

            using IBitmapImage fromFile = service.LoadFromFile(pngPath);
            using IBitmapImage fromBytes = service.LoadFromBytes(pngBytes);
            Assert(fromFile.Width == 64 && fromFile.Height == 48, "LoadFromFile dimensions mismatch");
            Assert(fromBytes.Width == 64 && fromBytes.Height == 48, "LoadFromBytes dimensions mismatch");

            using IBitmapImage resized = service.ResizeHighQuality(fromFile, 32, 24);
            Assert(resized.Width == 32 && resized.Height == 24, $"Expected resized 32x24, got {resized.Width}x{resized.Height}");

            using IBitmapImage alphaImg = service.LoadFromFile(alphaPath);
            using IBitmapImage stitched = service.StitchVertical([fromFile, alphaImg]);
            Assert(stitched.Width == 64 && stitched.Height == 72, $"Expected stitched 64x72, got {stitched.Width}x{stitched.Height}");

            service.SplitRgbaAndEncodeJpeg(alphaImg, 80, extractAlpha: true, out byte[] jpgBytes, out byte[]? alphaChannel);
            Assert(jpgBytes.Length > 2 && jpgBytes[0] == 0xFF && jpgBytes[1] == 0xD8, "JPEG output must start with SOI marker");
            Assert(alphaChannel is not null && alphaChannel.Length == 32 * 24, "Extracted alpha channel size mismatch");
            Assert(alphaChannel![0] == 0 && alphaChannel[(32 * 24) - 1] == 255, "Alpha channel values were not preserved");

            using var reuseStream = new MemoryStream();
            service.SaveToStream(alphaImg, reuseStream, ClickraImageFormat.Png);
            Assert(reuseStream.Length > 8, "Source image must remain usable (not double-disposed) after SplitRgbaAndEncodeJpeg");

            service.SplitRgbaAndEncodeJpeg(fromFile, 80, extractAlpha: false, out byte[] opaqueJpg, out byte[]? noAlpha);
            Assert(opaqueJpg.Length > 2 && opaqueJpg[0] == 0xFF && opaqueJpg[1] == 0xD8, "Opaque JPEG must start with SOI marker");
            Assert(noAlpha is null, "Alpha channel must be null when extractAlpha is false");

            foreach (var (format, ext) in new[]
            {
                (ClickraImageFormat.Png, ".png"),
                (ClickraImageFormat.Jpeg, ".jpg"),
                (ClickraImageFormat.Webp, ".webp"),
            })
            {
                string outPath = Path.Combine(tempDir, $"out{ext}");
                service.SaveToFile(resized, outPath, format, 85);
                Assert(File.Exists(outPath) && new FileInfo(outPath).Length > 0, $"Saved {format} file is empty");
                using IBitmapImage decoded = service.LoadFromFile(outPath);
                Assert(decoded.Width == 32 && decoded.Height == 24, $"Re-decoded {format} dimensions mismatch");
            }

            using var stream = new MemoryStream();
            service.SaveToStream(resized, stream, ClickraImageFormat.Png);
            Assert(stream.Length > 8, "SaveToStream PNG produced empty stream");
            _ = service.TryCreateIndexedPngBitmap(fromFile, CancellationToken.None);

            // Raw pixel load, color counting, and 1-ch / 3-ch JPEG encoding contracts
            byte[] grayRaw = new byte[16 * 16];
            for (int i = 0; i < grayRaw.Length; i++) grayRaw[i] = (byte)(i % 4 * 60);
            using IBitmapImage grayBmp = service.LoadFromRawPixels(16, 16, 1, grayRaw);
            Assert(grayBmp.Width == 16 && grayBmp.Height == 16, "Expected 16x16 raw gray bitmap.");
            Assert(service.CountDistinctColors(grayBmp, 257) == 4, "Expected 4 distinct colors in grayRaw.");
            byte[] grayRoundtrip = service.EncodeRawPixels(grayBmp, 1);
            Assert(grayRoundtrip.Length == 256 && grayRoundtrip[1] == grayRaw[1], "Expected 1-channel raw pixel roundtrip.");
            byte[] grayJpg = service.EncodeJpeg(grayBmp, 1, 80);
            Assert(Clickra.Core.Modules.Pdf.Compression.Processing.PdfImageStreamCodec.IsSupportedJpegStream(grayJpg, 1),
                "Expected 1-channel grayscale JPEG SOF0 component count == 1.");

            // Edge-case dimensions for 1-channel grayscale JPEG (1x1, odd widths, large) and failure-path checks
            foreach (var (gw, gh) in new[] { (1, 1), (17, 13), (101, 63), (2048, 1024) })
            {
                byte[] edgePixels = new byte[gw * gh];
                for (int i = 0; i < edgePixels.Length; i++)
                    edgePixels[i] = (byte)((i * 29) & 0xFF);
                using IBitmapImage edgeBmp = service.LoadFromRawPixels(gw, gh, 1, edgePixels);
                byte[] edgeJpg = service.EncodeJpeg(edgeBmp, 1, 80);
                Assert(Clickra.Core.Modules.Pdf.Compression.Processing.PdfImageStreamCodec.IsSupportedJpegStream(edgeJpg, 1),
                    $"Expected 1-channel grayscale JPEG for {gw}x{gh}.");
                using IBitmapImage decodedEdge = service.LoadFromBytes(edgeJpg);
                Assert(decodedEdge.Width == gw && decodedEdge.Height == gh,
                    $"Decoded grayscale JPEG dimensions mismatch for {gw}x{gh}: got {decodedEdge.Width}x{decodedEdge.Height}.");
            }

            bool threwOnBadChannel = false;
            try { _ = service.EncodeJpeg(grayBmp, 4, 80); }
            catch (ArgumentOutOfRangeException) { threwOnBadChannel = true; }
            Assert(threwOnBadChannel, "EncodeJpeg must reject unsupported channel count 4.");

            bool threwOnBadRaw = false;
            try { using var _ = service.LoadFromRawPixels(0, 10, 1, Array.Empty<byte>()); }
            catch (ArgumentOutOfRangeException) { threwOnBadRaw = true; }
            Assert(threwOnBadRaw, "LoadFromRawPixels must reject zero width.");

#if !WINDOWS
            if (ReferenceEquals(service, WindowsBitmapService.Instance))
            {
                bool threwNotSupported = false;
                try { _ = service.EncodeJpeg(grayBmp, 1, 80); }
                catch (PlatformNotSupportedException) { threwNotSupported = true; }
                Assert(threwNotSupported, "WindowsBitmapService on non-WINDOWS target must throw PlatformNotSupportedException for 1-ch JPEG.");
            }
#endif

            byte[] rgbRaw = new byte[16 * 16 * 3];
            for (int i = 0; i < 256; i++)
            {
                rgbRaw[i * 3] = (byte)i;
                rgbRaw[i * 3 + 1] = (byte)(255 - i);
                rgbRaw[i * 3 + 2] = (byte)((i * 3) & 0xFF);
            }
            using IBitmapImage rgbBmp = service.LoadFromRawPixels(16, 16, 3, rgbRaw);
            Assert(service.CountDistinctColors(rgbBmp, 257) == 256, "Expected 256 distinct colors.");
            byte[] rgbJpg = service.EncodeJpeg(rgbBmp, 3, 80);
            Assert(Clickra.Core.Modules.Pdf.Compression.Processing.PdfImageStreamCodec.IsSupportedJpegStream(rgbJpg, 3),
                "Expected 3-channel RGB JPEG SOF0 component count == 3.");
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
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
