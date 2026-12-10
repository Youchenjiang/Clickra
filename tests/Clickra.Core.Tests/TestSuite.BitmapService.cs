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
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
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
