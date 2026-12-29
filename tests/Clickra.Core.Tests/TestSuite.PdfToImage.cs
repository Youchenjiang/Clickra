using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.ToImage.Application;
using Clickra.Core.Modules.Pdf.ToImage.Processing;
using PdfSharp.Pdf;

#pragma warning disable CA1416 // Validate platform compatibility

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string FormatOptionKey = "format";
    private const string PagesOptionKey = "pages";
    private const string StitchOptionKey = "stitch";
    private const string DpiOptionKey = "dpi";

    public static void RegisterPdfToImageTests(TestRunner runner)
    {
        RegisterPdfToImageConversionTests(runner);
        RegisterPdfToImageRendererTests(runner);
    }

    private static void RegisterPdfToImageConversionTests(TestRunner runner)
    {
        runner.Run("PdfToImageOptions normalizes format and DPI parameters correctly", () =>
        {
            Assert.Equal("png", PdfToImageOptions.NormalizeFormat(""));
            Assert.Equal("png", PdfToImageOptions.NormalizeFormat("PNG"));
            Assert.Equal("jpg", PdfToImageOptions.NormalizeFormat("jpg"));
            Assert.Equal("jpg", PdfToImageOptions.NormalizeFormat(".jpeg"));
            Assert.Equal("webp", PdfToImageOptions.NormalizeFormat("webp"));
            Assert.Equal("png", PdfToImageOptions.NormalizeFormat("invalid"));

            Assert.Equal(72, PdfToImageOptions.NormalizeDpi(10));
            Assert.Equal(600, PdfToImageOptions.NormalizeDpi(1200));
            Assert.Equal(300, PdfToImageOptions.NormalizeDpi(300));
        });

        runner.Run("PdfToImageUseCase plans output paths and normalizes options", () =>
        {
            var useCase = ConversionUseCases.GetRequired(PdfToImageUseCase.CommandName);
            Assert.True(useCase is PdfToImageUseCase, "Expected use case to be PdfToImageUseCase instance.");

            string inputPath = CreatePdfForImageTest("test-plan", 2);
            try
            {
                var request = new ConversionRequest(
                    PdfToImageUseCase.CommandName,
                    new[] { inputPath },
                    new Dictionary<string, object>
                    {
                        [FormatOptionKey] = "jpg",
                        [DpiOptionKey] = 300,
                        [PagesOptionKey] = "1-2",
                        [StitchOptionKey] = true
                    });

                var plan = useCase.Plan(request);
                Assert.Equal(1, plan.Inputs.Count);
                Assert.Equal(1, plan.Outputs.Count);
                Assert.True(plan.Outputs[0].EndsWith(".png", StringComparison.OrdinalIgnoreCase), "Default plan output ends with .png");
                Assert.Equal("jpg", (string)plan.NormalizedOptions[FormatOptionKey]);
                Assert.Equal(300, (int)plan.NormalizedOptions[DpiOptionKey]);
                Assert.Equal("1-2", (string)plan.NormalizedOptions[PagesOptionKey]);
                Assert.True((bool)plan.NormalizedOptions[StitchOptionKey], "Stitch option must be true.");
            }
            finally
            {
                DeleteTempFileSafe(inputPath);
            }
        });

        runner.Run("PdfToImageProcessor converts single-page PDF to PNG", () =>
            WithTempPdfContext("test-single", 1, (inputPath, outDir, _) =>
            {
                string outputPath = Path.Combine(outDir, "test-single.png");
                var processor = new PdfToImageProcessor();
                processor.Process(
                    new List<string> { inputPath },
                    outputPath,
                    new Dictionary<string, object> { [FormatOptionKey] = "png", [DpiOptionKey] = 150 });

                Assert.True(File.Exists(outputPath), $"Expected output file {outputPath} to exist.");
                using var bmp = new Bitmap(outputPath);
                Assert.True(bmp.Width > 0 && bmp.Height > 0, "Bitmap must have positive dimensions.");
            }));

        runner.Run("PdfToImageProcessor converts multi-page PDF to per-page PNGs", () =>
            WithTempPdfContext("test-multi", 3, (inputPath, outDir, baseName) =>
            {
                string outputPath = Path.Combine(outDir, "test-multi.png");
                var processor = new PdfToImageProcessor();
                processor.Process(
                    new List<string> { inputPath },
                    outputPath,
                    new Dictionary<string, object> { [FormatOptionKey] = "png", [DpiOptionKey] = 150, [PagesOptionKey] = "all", [StitchOptionKey] = false });

                string p1 = Path.Combine(outDir, $"{baseName}_page_001.png");
                string p2 = Path.Combine(outDir, $"{baseName}_page_002.png");
                string p3 = Path.Combine(outDir, $"{baseName}_page_003.png");

                Assert.True(File.Exists(p1), $"Expected page 1 file {p1} to exist.");
                Assert.True(File.Exists(p2), $"Expected page 2 file {p2} to exist.");
                Assert.True(File.Exists(p3), $"Expected page 3 file {p3} to exist.");
            }));

        runner.Run("PdfToImageProcessor stitches multiple pages into a vertical long image", () =>
            WithTempPdfContext("test-stitch", 3, (inputPath, outDir, _) =>
            {
                string outputPath = Path.Combine(outDir, "test-stitch_long.png");
                var processor = new PdfToImageProcessor();
                processor.Process(
                    new List<string> { inputPath },
                    outputPath,
                    new Dictionary<string, object> { [FormatOptionKey] = "png", [DpiOptionKey] = 150, [StitchOptionKey] = true });

                Assert.True(File.Exists(outputPath), $"Expected stitched file {outputPath} to exist.");
                using var bmp = new Bitmap(outputPath);
                Assert.True(bmp.Height >= bmp.Width, "Stitched vertical image height should be greater than or equal to width.");
            }));

        runner.Run("PdfToImageProcessor respects custom page range specification", () =>
            WithTempPdfContext("test-range", 5, (inputPath, outDir, baseName) =>
            {
                string outputPath = Path.Combine(outDir, "test-range.png");
                var processor = new PdfToImageProcessor();
                processor.Process(
                    new List<string> { inputPath },
                    outputPath,
                    new Dictionary<string, object> { [FormatOptionKey] = "jpg", [DpiOptionKey] = 150, [PagesOptionKey] = "2-3" });

                string p1 = Path.Combine(outDir, $"{baseName}_page_001.jpg");
                string p2 = Path.Combine(outDir, $"{baseName}_page_002.jpg");
                string p3 = Path.Combine(outDir, $"{baseName}_page_003.jpg");

                Assert.False(File.Exists(p1), "Page 1 was not selected and should not exist.");
                Assert.True(File.Exists(p2), "Page 2 was selected and must exist.");
                Assert.True(File.Exists(p3), "Page 3 was selected and must exist.");
            }));

        runner.Run("PdfToImageProcessor numbers images instead of replacing existing files", () =>
        {
            foreach (string format in new[] { "png", "jpg", "webp" })
                AssertPdfToImageKeepsExisting(format, pages: "1-2", stitch: false, "_page_001", "_page_002");
            foreach (string format in new[] { "jpg", "webp" })
            {
                AssertPdfToImageKeepsExisting(format, pages: "1", stitch: false, "");
                AssertPdfToImageKeepsExisting(format, pages: "all", stitch: true, "_stitched");
            }
        });

        runner.Run("PdfToImageProcessor fails gracefully on invalid page ranges", () =>
            WithTempPdfContext("test-invalid", 2, (inputPath, outDir, _) =>
            {
                string outputPath = Path.Combine(outDir, "test-invalid.png");
                var processor = new PdfToImageProcessor();
                bool threw = false;
                try
                {
                    processor.Process(
                        new List<string> { inputPath },
                        outputPath,
                        new Dictionary<string, object> { [PagesOptionKey] = "99-100" });
                }
                catch (ArgumentException)
                {
                    threw = true;
                }
                Assert.True(threw, "Processor must throw ArgumentException when page range resolves to empty.");
            }));
    }

    private static void RegisterPdfToImageRendererTests(TestRunner runner)
    {
        runner.Run("PdfToImageProcessor, PdfPageThumbnailRenderer, and PrintPreviewQuery route through IPdfPageRenderer", () =>
            WithTempPdfContext("test-renderer-di", 1, (inputPath, _, _) =>
            {
                var original = Clickra.Core.Rendering.PdfPageRendererProvider.Current;
                var stub = new CountingStubPdfPageRenderer();
                Clickra.Core.Rendering.PdfPageRendererProvider.Current = stub;
                try
                {
                    using var dpiBmp = PdfToImageProcessor.RenderPageToBitmap(inputPath, 1, 150);
                    Assert.True(dpiBmp is not null, "RenderPageToBitmap should return a bitmap from IPdfPageRenderer.");
                    Assert.Equal(1, stub.DpiCalls);

                    using var thumbBmp = Clickra.Core.Rendering.PdfPageThumbnailRenderer.RenderPageFromFile(inputPath, 1, 120, "Segoe UI");
                    Assert.True(thumbBmp is not null, "RenderPageFromFile should return a bitmap from IPdfPageRenderer.");
                    Assert.Equal(1, stub.WidthCalls);

                    using var previewBmp = Clickra.Core.Modules.Pdf.Print.Application.PrintPreviewQuery.RenderPage(inputPath, 1, 120);
                    Assert.True(previewBmp is not null, "PrintPreviewQuery.RenderPage should return a bitmap from IPdfPageRenderer.");
                    Assert.Equal(2, stub.WidthCalls);
                }
                finally
                {
                    Clickra.Core.Rendering.PdfPageRendererProvider.Current = original;
                }
            }));

        runner.Run("PdfToImageProcessor emits exact round(pt * dpi / 72) pixels and embedded DPI across A4/Letter/Custom and stitch mode", () =>
        {
            string outDir = Path.Combine(Path.GetTempPath(), $"clickra-pdf2img-sizes-{Guid.NewGuid():N}");
            Directory.CreateDirectory(outDir);
            try
            {
                var specs = new (string Name, double WidthPt, double HeightPt)[]
                {
                    ("a4", 595, 842),
                    ("letter", 612, 792),
                    ("custom", 100, 100),
                };
                int[] dpis = [72, 150, 300];
                string[] formats = ["png", "jpg", "webp"];
                var processor = new PdfToImageProcessor();

                foreach (var (name, wPt, hPt) in specs)
                {
                    string pdfPath = Path.Combine(outDir, $"{name}.pdf");
                    using (var doc = new PdfDocument())
                    {
                        var p = doc.AddPage();
                        p.Width = PdfSharp.Drawing.XUnit.FromPoint(wPt);
                        p.Height = PdfSharp.Drawing.XUnit.FromPoint(hPt);
                        doc.Save(pdfPath);
                    }

                    foreach (int dpi in dpis)
                    {
                        int expW = (int)Math.Round(wPt * dpi / 72.0);
                        int expH = (int)Math.Round(hPt * dpi / 72.0);

                        foreach (string fmt in formats)
                        {
                            string outPath = Path.Combine(outDir, $"{name}_{dpi}.{fmt}");
                            processor.Process(
                                new List<string> { pdfPath },
                                outPath,
                                new Dictionary<string, object>
                                {
                                    [FormatOptionKey] = fmt,
                                    [DpiOptionKey] = dpi,
                                    [PagesOptionKey] = "1",
                                    [StitchOptionKey] = false,
                                });

                            Assert.True(File.Exists(outPath), $"Expected {outPath} to exist.");
                            var (w, h, hDpi, vDpi) = ReadImageDimensionsAndEmbeddedDpi(outPath, fmt);
                            Assert.Equal(expW, w);
                            Assert.Equal(expH, h);
                            Assert.True(Math.Abs(hDpi - dpi) <= 1.5, $"{name} {dpi} {fmt}: expected hDpi~={dpi}, got {hDpi}");
                            Assert.True(Math.Abs(vDpi - dpi) <= 1.5, $"{name} {dpi} {fmt}: expected vDpi~={dpi}, got {vDpi}");
                        }
                    }
                }

                // Stitch mode: 2 pages of 100x100 pt at 150 DPI -> 208 x 416 px with 150 DPI metadata
                string stitchPdf = Path.Combine(outDir, "stitch_2p.pdf");
                using (var doc = new PdfDocument())
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var p = doc.AddPage();
                        p.Width = PdfSharp.Drawing.XUnit.FromPoint(100);
                        p.Height = PdfSharp.Drawing.XUnit.FromPoint(100);
                    }
                    doc.Save(stitchPdf);
                }

                string stitchOut = Path.Combine(outDir, "stitch_2p_150.png");
                processor.Process(
                    new List<string> { stitchPdf },
                    stitchOut,
                    new Dictionary<string, object>
                    {
                        [FormatOptionKey] = "png",
                        [DpiOptionKey] = 150,
                        [PagesOptionKey] = "all",
                        [StitchOptionKey] = true,
                    });

                var (sw, sh, shDpi, svDpi) = ReadImageDimensionsAndEmbeddedDpi(stitchOut, "png");
                Assert.Equal(208, sw);
                Assert.Equal(416, sh);
                Assert.True(Math.Abs(shDpi - 150) <= 1.5, $"Stitch PNG expected hDpi~=150, got {shDpi}");
                Assert.True(Math.Abs(svDpi - 150) <= 1.5, $"Stitch PNG expected vDpi~=150, got {svDpi}");
            }
            finally
            {
                DeleteTempDirectorySafe(outDir);
            }
        });
    }

    private static (int Width, int Height, double HorizontalDpi, double VerticalDpi) ReadImageDimensionsAndEmbeddedDpi(string path, string format)
    {
        byte[] data = File.ReadAllBytes(path);
        return format switch
        {
            "png" => ReadPngDimensionsAndDpi(data),
            "jpg" => ReadJpgDimensionsAndDpi(data),
            _ => ReadWebpDimensionsAndDpi(data),
        };
    }

    private static (int Width, int Height, double HorizontalDpi, double VerticalDpi) ReadPngDimensionsAndDpi(byte[] data)
    {
        int w = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16, 4));
        int h = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20, 4));
        double hDpi = 0, vDpi = 0;
        int pos = 8;
        while (pos + 12 <= data.Length)
        {
            int len = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(pos, 4));
            if (data.AsSpan(pos + 4, 4).SequenceEqual("pHYs"u8) && len == 9)
            {
                uint px = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 8, 4));
                uint py = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 12, 4));
                if (data[pos + 16] == 1)
                {
                    hDpi = px / 39.37007874;
                    vDpi = py / 39.37007874;
                }
                break;
            }
            pos += 12 + len;
        }
        return (w, h, hDpi, vDpi);
    }

    private static (int Width, int Height, double HorizontalDpi, double VerticalDpi) ReadJpgDimensionsAndDpi(byte[] data)
    {
        int w = 0, h = 0;
        double hDpi = 0, vDpi = 0;
        int i = 2;
        while (i + 4 <= data.Length && data[i] == 0xFF)
        {
            byte m = data[i + 1];
            if (m is 0xD8 or 0xD9 or 0xDA) break;
            int segLen = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 2, 2));
            if (m == 0xE0 && segLen >= 16 && data.AsSpan(i + 4, 5).SequenceEqual("JFIF\0"u8) && data[i + 11] == 1)
            {
                hDpi = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 12, 2));
                vDpi = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 14, 2));
            }
            else if (m is 0xC0 or 0xC2 && i + 9 <= data.Length)
            {
                h = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 5, 2));
                w = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 7, 2));
            }
            i += 2 + segLen;
        }
        return (w, h, hDpi, vDpi);
    }

    private static (int Width, int Height, double HorizontalDpi, double VerticalDpi) ReadWebpDimensionsAndDpi(byte[] data)
    {
        // WebP (RIFF/WEBP with VP8X + EXIF)
        int webpW = 0, webpH = 0;
        double whDpi = 0, wvDpi = 0;
        int p = 12;
        while (p + 8 <= data.Length)
        {
            uint sz = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p + 4, 4));
            if (data.AsSpan(p, 4).SequenceEqual("VP8X"u8) && sz >= 10)
            {
                webpW = (data[p + 12] | (data[p + 13] << 8) | (data[p + 14] << 16)) + 1;
                webpH = (data[p + 15] | (data[p + 16] << 8) | (data[p + 17] << 16)) + 1;
            }
            else if (data.AsSpan(p, 4).SequenceEqual("EXIF"u8) && sz >= 66)
            {
                int tiffStart = p + 8;
                uint xNum = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(tiffStart + 50, 4));
                uint xDen = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(tiffStart + 54, 4));
                uint yNum = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(tiffStart + 58, 4));
                uint yDen = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(tiffStart + 62, 4));
                if (xDen > 0 && yDen > 0)
                {
                    whDpi = (double)xNum / xDen;
                    wvDpi = (double)yNum / yDen;
                }
            }
            p += 8 + (int)sz + ((int)sz & 1);
        }
        return (webpW, webpH, whDpi, wvDpi);
    }

    private sealed class CountingStubPdfPageRenderer : Clickra.Core.Rendering.IPdfPageRenderer
    {
        public int WidthCalls { get; private set; }
        public int DpiCalls { get; private set; }

        public Clickra.Core.Rendering.IBitmapImage? RenderPageToWidth(string filePath, int pageNumber1Based, int targetWidth, string fontName, string? password = null)
        {
            WidthCalls++;
            return CreateSolidImage(Math.Max(1, targetWidth), Math.Max(1, targetWidth));
        }

        public Clickra.Core.Rendering.IBitmapImage? RenderPageAtDpi(string filePath, int pageNumber1Based, int dpi, string? password = null)
        {
            DpiCalls++;
            return CreateSolidImage(100, 100);
        }

        private static Clickra.Core.Rendering.IBitmapImage CreateSolidImage(int width, int height)
        {
            byte[] pixels = new byte[width * height * 4];
            Array.Fill(pixels, (byte)255);
            return Clickra.Core.Rendering.BitmapServiceProvider.Current.LoadFromRawPixels(width, height, 4, pixels);
        }
    }

    /// <summary>
    /// Converts a 2-page PDF while every expected image name (source name + suffix) is already taken:
    /// the existing files must stay as they were and each new image must get "(2)".
    /// </summary>
    private static void AssertPdfToImageKeepsExisting(string format, string pages, bool stitch, params string[] suffixes) =>
        WithTempPdfContext("test-keep", 2, (inputPath, outDir, baseName) =>
        {
            foreach (string suffix in suffixes)
                File.WriteAllText(Path.Combine(outDir, $"{baseName}{suffix}.{format}"), "existing");

            new PdfToImageProcessor().Process(
                new List<string> { inputPath },
                Path.Combine(outDir, "planned.unused"),
                new Dictionary<string, object>
                {
                    [FormatOptionKey] = format,
                    [DpiOptionKey] = 72,
                    [PagesOptionKey] = pages,
                    [StitchOptionKey] = stitch,
                });

            foreach (string suffix in suffixes)
            {
                Assert.Equal("existing", File.ReadAllText(Path.Combine(outDir, $"{baseName}{suffix}.{format}")));
                Assert.True(new FileInfo(Path.Combine(outDir, $"{baseName}{suffix} (2).{format}")).Length > 0,
                    $"Expected a numbered {format} image for '{suffix}'.");
            }
            Assert.Equal(suffixes.Length * 2, Directory.GetFiles(outDir).Length);
        });

    private static void WithTempPdfContext(string name, int pageCount, Action<string, string, string> action)
    {
        string inputPath = CreatePdfForImageTest(name, pageCount);
        string baseName = Path.GetFileNameWithoutExtension(inputPath);
        string outDir = Path.Combine(Path.GetTempPath(), $"clickra-pdf2img-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outDir);
        try
        {
            action(inputPath, outDir, baseName);
        }
        finally
        {
            DeleteTempFileSafe(inputPath);
            DeleteTempDirectorySafe(outDir);
        }
    }

    private static string CreatePdfForImageTest(string name, int pageCount)
    {
        string path = Path.Combine(Path.GetTempPath(), $"{name}-{Guid.NewGuid():N}.pdf");
        using var doc = new PdfDocument();
        for (int i = 0; i < pageCount; i++)
        {
            doc.AddPage();
        }
        doc.Save(path);
        return path;
    }

    private static void DeleteTempFileSafe(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception) // skipcq: CS-R1008
        {
            // Best-effort cleanup of temporary test files
        }
    }

    private static void DeleteTempDirectorySafe(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (Exception) // skipcq: CS-R1008
        {
            // Best-effort cleanup of temporary test directories
        }
    }
}
