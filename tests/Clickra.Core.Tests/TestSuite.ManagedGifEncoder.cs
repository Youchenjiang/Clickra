using System;
using System.Diagnostics;
using System.IO;
using Clickra.Core.Rendering;
using SkiaSharp;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterManagedGifEncoderTests(TestRunner runner)
    {
        runner.Run("ManagedGifEncoder: exact palette is lossless for low-color and transparent images", TestManagedGifExactAndTransparency);
        runner.Run("ManagedGifEncoder: 255/256/257 color boundary and adjacent +/-1 colors", TestManagedGifColorBoundaries);
        runner.Run("ManagedGifEncoder: gradient and synthetic photo PSNR meets threshold", TestManagedGifAdaptivePsnr);
        runner.Run("ManagedGifEncoder: LZW boundaries (1x1, solid, noise reset, 1xN, Nx1)", TestManagedGifLzwBoundaries);
        runner.Run("ManagedGifEncoder: invalid dimensions throw ArgumentOutOfRangeException", TestManagedGifDimensionGuard);
        runner.Run("ManagedGifEncoder: 4000x3000 benchmark completes cleanly", TestManagedGifLargeBenchmark);
    }

    private static SKBitmap EncodeAndDecodeGif(byte[] bgra, int width, int height, out int gifBytes)
    {
        using var ms = new MemoryStream();
        ManagedGifEncoder.EncodeBgra32(ms, bgra, width, height, width * 4);
        byte[] data = ms.ToArray();
        gifBytes = data.Length;
        Assert.True(data.Length > 10 && data[0] == 'G' && data[1] == 'I' && data[2] == 'F' && data[^1] == 0x3B,
            "Output must have GIF header and trailer.");
        SKBitmap? decoded = SKBitmap.Decode(data);
        Assert.True(decoded != null, "SkiaSharp must decode ManagedGifEncoder output.");
        Assert.True(decoded!.Width == width && decoded.Height == height,
            $"Decoded size {decoded.Width}x{decoded.Height} != expected {width}x{height}.");
        return decoded;
    }

    private static void TestManagedGifExactAndTransparency()
    {
        const int w = 4, h = 4;
        byte[] bgra = BuildExactSampleWithTransparentOrigin(w, h);
        using SKBitmap decoded = EncodeAndDecodeGif(bgra, w, h, out _);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                AssertExactPixelMatch(decoded.GetPixel(x, y), bgra, x, y, w);
            }
        }
    }

    private static byte[] BuildExactSampleWithTransparentOrigin(int w, int h)
    {
        byte[] bgra = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int off = (y * w + x) * 4;
                if (x == 0 && y == 0)
                    continue;
                bgra[off] = (byte)(x * 70);
                bgra[off + 1] = (byte)(y * 70);
                bgra[off + 2] = 180;
                bgra[off + 3] = 255;
            }
        }
        return bgra;
    }

    private static void AssertExactPixelMatch(SKColor c, byte[] bgra, int x, int y, int w)
    {
        if (x == 0 && y == 0)
        {
            Assert.True(c.Alpha == 0, "Transparent pixel must remain transparent.");
            return;
        }
        int off = (y * w + x) * 4;
        Assert.True(c.Alpha == 255 && c.Red == bgra[off + 2] && c.Green == bgra[off + 1] && c.Blue == bgra[off],
            $"Exact pixel mismatch at ({x},{y}): got ({c.Red},{c.Green},{c.Blue},{c.Alpha}).");
    }

    private static void TestManagedGifColorBoundaries()
    {
        // Two colors differing by 1 must remain distinct (not merged by 15-bit histogram).
        byte[] adj = [100, 100, 100, 255, 101, 100, 100, 255];
        using (SKBitmap dAdj = EncodeAndDecodeGif(adj, 2, 1, out _))
        {
            SKColor c0 = dAdj.GetPixel(0, 0);
            SKColor c1 = dAdj.GetPixel(1, 0);
            Assert.True(c0.Blue == 100 && c1.Blue == 101, $"Adjacent +/-1 colors merged: {c0.Blue} vs {c1.Blue}.");
        }

        // 255, 256, and 257 distinct opaque colors must all encode/decode cleanly.
        foreach (int count in new[] { 255, 256, 257 })
        {
            byte[] buf = new byte[count * 4];
            for (int i = 0; i < count; i++)
            {
                buf[i * 4] = (byte)(i & 0xFF);
                buf[i * 4 + 1] = (byte)((i >> 8) * 120);
                buf[i * 4 + 2] = (byte)((i * 3) & 0xFF);
                buf[i * 4 + 3] = 255;
            }
            using SKBitmap dec = EncodeAndDecodeGif(buf, count, 1, out _);
            if (count <= 256)
            {
                SKColor last = dec.GetPixel(count - 1, 0);
                int off = (count - 1) * 4;
                Assert.True(last.Red == buf[off + 2] && last.Green == buf[off + 1] && last.Blue == buf[off],
                    $"Exact palette failed at count={count}.");
            }
        }
    }

    private static void TestManagedGifAdaptivePsnr()
    {
        const int w = 128, h = 128;
        byte[] bgra = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int off = (y * w + x) * 4;
                bgra[off] = (byte)(x * 2);
                bgra[off + 1] = (byte)(y * 2);
                bgra[off + 2] = (byte)((x + y) % 256);
                bgra[off + 3] = 255;
            }
        }
        using SKBitmap decoded = EncodeAndDecodeGif(bgra, w, h, out int gifBytes);
        double mse = 0;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                SKColor c = decoded.GetPixel(x, y);
                int off = (y * w + x) * 4;
                double dr = c.Red - bgra[off + 2];
                double dg = c.Green - bgra[off + 1];
                double db = c.Blue - bgra[off];
                mse += (dr * dr + dg * dg + db * db) / 3.0;
            }
        }
        mse /= (w * h);
        double psnr = mse == 0 ? 99.0 : 10.0 * Math.Log10((255.0 * 255.0) / mse);
        Console.WriteLine($"[GIF] 128x128 gradient: size={gifBytes} bytes, PSNR={psnr:F2} dB");
        Assert.True(psnr >= 26.0, $"Adaptive GIF PSNR too low: {psnr:F2} dB (expected >= 26 dB).");
    }

    private static void TestManagedGifLzwBoundaries()
    {
        // 1x1
        using var d1 = EncodeAndDecodeGif([10, 20, 30, 255], 1, 1, out _);
        Assert.Equal(1, d1.Width);
        // 1x64 and 64x1
        byte[] strip = new byte[64 * 4];
        for (int i = 0; i < 64; i++) { strip[i * 4] = (byte)(i * 4); strip[i * 4 + 3] = 255; }
        using var d2 = EncodeAndDecodeGif(strip, 1, 64, out _);
        Assert.Equal(64, d2.Height);
        using var d3 = EncodeAndDecodeGif(strip, 64, 1, out _);
        Assert.Equal(64, d3.Width);
        // Solid 128x128
        byte[] solid = new byte[128 * 128 * 4];
        for (int i = 0; i < solid.Length; i += 4) { solid[i] = 200; solid[i + 1] = 100; solid[i + 2] = 50; solid[i + 3] = 255; }
        using var d4 = EncodeAndDecodeGif(solid, 128, 128, out _);
        Assert.Equal(128, d4.Width);
        // Random noise 128x128 (triggers LZW dictionary reset)
        byte[] noise = new byte[128 * 128 * 4];
        System.Security.Cryptography.RandomNumberGenerator.Fill(noise);
        for (int i = 3; i < noise.Length; i += 4) noise[i] = 255;
        using var d5 = EncodeAndDecodeGif(noise, 128, 128, out _);
        Assert.Equal(128, d5.Width);
    }

    private static void TestManagedGifDimensionGuard()
    {
        bool threw = false;
        try
        {
            using var ms = new MemoryStream();
            ManagedGifEncoder.EncodeBgra32(ms, new byte[4], 70000, 1, 70000 * 4);
        }
        catch (ArgumentOutOfRangeException)
        {
            threw = true;
        }
        Assert.True(threw, "Width > 65535 must throw ArgumentOutOfRangeException.");
    }

    private static void TestManagedGifLargeBenchmark()
    {
        const int w = 4000, h = 3000;
        byte[] bgra = new byte[w * h * 4];
        for (int y = 0; y < h; y += 4)
        {
            int row = y * w * 4;
            for (int x = 0; x < w; x += 4)
            {
                int off = row + x * 4;
                bgra[off] = (byte)(x & 0xFF);
                bgra[off + 1] = (byte)(y & 0xFF);
                bgra[off + 2] = 128;
                bgra[off + 3] = 255;
            }
        }
        long memBefore = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        using var ms = new MemoryStream();
        ManagedGifEncoder.EncodeBgra32(ms, bgra, w, h, w * 4);
        sw.Stop();
        long memDeltaMb = (GC.GetAllocatedBytesForCurrentThread() - memBefore) / (1024 * 1024);
        Console.WriteLine($"[GIF] 4000x3000 benchmark: {sw.ElapsedMilliseconds} ms, alloc={memDeltaMb} MB, size={ms.Length / 1024} KB");
        Assert.True(ms.Length > 0, "4000x3000 GIF output must be non-empty.");
    }
}
