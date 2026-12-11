using Clickra.Core;
using Clickra.Core.Application;
using Clickra.Core.Processors;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string PdfCompressionCliProjectDirectory = "Clickra.CLI";
    private const string PdfCompressionDashboardDirectory = "Dashboard";
    private const string LevelKey = "level";
    private const string LevelSmall = "small";
    private const string LevelBalanced = "balanced";
    private const string LevelHigh = "high";

    public static void RegisterPdfCompressionTests(TestRunner runner)
    {
        RegisterPdfCompressionOptionAndProcessorTests(runner);
        RegisterPdfCompressionOptimizationTests(runner);
        RegisterPdfCompressionPresetTests(runner);
        RegisterPdfCompressionUseCaseTests(runner);
    }

    private static void RegisterPdfCompressionOptionAndProcessorTests(TestRunner runner)
    {

        runner.Run("PDF compression parses user-facing level aliases", () =>
        {
            Assert.True(PdfCompressionOptions.TryParseLevel("", out var defaultLevel), "Expected empty level to use default.");
            Assert.True(defaultLevel == PdfCompressionLevel.Balanced, "Expected empty level to map to balanced.");
            Assert.True(PdfCompressionOptions.TryParseLevel("screen", out var small), "Expected screen alias to parse.");
            Assert.True(small == PdfCompressionLevel.Small, "Expected screen alias to map to small.");
            Assert.True(PdfCompressionOptions.TryParseLevel("printer", out var highQuality), "Expected printer alias to parse.");
            Assert.True(highQuality == PdfCompressionLevel.HighQuality, "Expected printer alias to map to high quality.");
            Assert.True(!PdfCompressionOptions.TryParseLevel("lossless", out _), "Expected unknown level to fail.");
        });

        runner.Run("PDF compression rejects unsupported level options", () => RunWithTempFiles((input, output) =>
        {
            CreateSamplePdf(input);
            var processor = new PdfCompressionProcessor();
            var options = new Dictionary<string, object> { { LevelKey, "lossless" } };

            Assert.Throws<ArgumentException>(() =>
                processor.Process(new List<string> { input }, output, options));
        }));

        runner.Run("PDF compression writes optimized PDF without external tools", () => RunWithTempFiles((input, output) =>
        {
            CreateSamplePdf(input);
            var processor = new PdfCompressionProcessor();
            var options = new Dictionary<string, object> { { LevelKey, LevelSmall } };

            processor.Process(new List<string> { input }, output, options);

            Assert.True(File.Exists(output), "Expected optimized PDF to be written.");
            Assert.True(new FileInfo(output).Length > 0, "Expected optimized PDF to be non-empty.");
        }));

        runner.Run("PDF compression processor delegates selected level to engine", () => RunWithTempFiles((input, output) =>
        {
            CreateSamplePdf(input);
            var engine = new RecordingPdfCompressionEngine();
            var processor = new PdfCompressionProcessor(engine);
            var options = new Dictionary<string, object> { { LevelKey, LevelHigh } };

            processor.Process(new List<string> { input }, output, options);

            Assert.True(engine.Level == PdfCompressionLevel.HighQuality, "Expected high level to be delegated to engine.");
            Assert.Equal(input, engine.InputPath);
            Assert.Equal(output, engine.OutputPath);
        }));

        const string zhTwLocale = "zh-TW";

        runner.Run("PDF compression formats size reduction summary", () =>
        {
            string summary = NativePdfCompressionEngine.FormatCompressionSummary(5_308_416, 5_138_022, zhTwLocale);

            Assert.True(summary.Contains("5.06 MB → 4.9 MB"), $"Expected before and after sizes in summary, got: {summary}");
            Assert.True(summary.Contains("小了 3%"), $"Expected a whole-percent reduction in summary, got: {summary}");
        });

        runner.Run("PDF compression explains unchanged output size", () =>
        {
            string summary = NativePdfCompressionEngine.FormatCompressionSummary(1024, 1200, zhTwLocale);

            Assert.True(summary.Contains("已經很難再壓縮"), $"Expected unchanged-size explanation, got: {summary}");
        });

        runner.Run("PDF compression reports partial and total image downsample failures honestly", () =>
        {
            string partial = NativePdfCompressionEngine.FormatCompressionSummary(5_308_416, 4_000_000, zhTwLocale, failedImages: 2);
            Assert.True(partial.Contains("2 張圖片沒有壓縮"), $"Expected partial failure count, got: {partial}");

            string failedAll = NativePdfCompressionEngine.FormatCompressionSummary(1024, 1200, zhTwLocale, failedImages: 1);
            Assert.True(!failedAll.Contains("已經很難再壓縮"), $"Must not claim hardly compressible when images failed, got: {failedAll}");
            Assert.True(failedAll.Contains("1 張圖片沒有壓縮"), $"Expected failure count in unchanged summary, got: {failedAll}");

            string failedEnOne = NativePdfCompressionEngine.FormatCompressionSummary(1024, 1200, "en-US", failedImages: 1);
            Assert.True(failedEnOne.Contains("1 image couldn’t be compressed"), $"Expected singular English failure, got: {failedEnOne}");
        });

        runner.Run("PDF compression sample corpus generates valid 7-category PDFs and parses via PdfPig", () =>
        {
            string tempDir = Path.Combine(GetTestDataRoot(), $"pdf-corpus-{Guid.NewGuid():N}");
            try
            {
                IReadOnlyList<string> samples = PdfCompressionSampleCorpus.GenerateAll(tempDir);
                Assert.True(samples.Count == 7, $"Expected 7 corpus samples, got {samples.Count}");
                foreach (string sample in samples)
                {
                    var breakdown = PdfCompressionBenchmark.InspectPdf(sample);
                    Assert.True(breakdown.PageCount >= 1 && breakdown.FileBytes > 0, $"Invalid sample {sample}");
                    int pigPages = PdfCompressionBenchmark.VerifyWithPdfPig(sample);
                    Assert.True(pigPages == breakdown.PageCount, $"PdfPig page count mismatch for {sample}");
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Run("PDF compression items A, B, and I shrink Flate/SMask/duplicates losslessly and never bloat", () =>
        {
            string tempDir = Path.Combine(GetTestDataRoot(), $"pdf-abi-{Guid.NewGuid():N}");
            try
            {
                IReadOnlyList<string> samples = PdfCompressionSampleCorpus.GenerateAll(tempDir);
                var engine = new NativePdfCompressionEngine();

                foreach (string sample in samples)
                {
                    string name = Path.GetFileName(sample);
                    long inBytes = new FileInfo(sample).Length;

                    foreach (string level in new[] { LevelSmall, LevelBalanced, LevelHigh })
                    {
                        string outPath = Path.Combine(tempDir, $"{Path.GetFileNameWithoutExtension(name)}_{level}.pdf");
                        engine.Compress(sample, outPath, new Dictionary<string, object> { { LevelKey, level } });
                        long outBytes = new FileInfo(outPath).Length;

                        Assert.True(outBytes <= inBytes, $"Output bloated for {name} [{level}]: {inBytes} -> {outBytes}");
                        int expectedPages = PdfCompressionBenchmark.InspectPdf(sample).PageCount;
                        Assert.True(PdfCompressionBenchmark.VerifyWithPdfPig(outPath) == expectedPages,
                            $"PdfPig page count mismatch for {name} [{level}]");
                        PdfCompressionBenchmark.VerifyAllStreamsDecode(outPath);

                        var diff = PdfCompressionBenchmark.CompareVisuals(sample, outPath, null);
                        bool expectLossless = level == LevelHigh || name == "05_text_only.pdf";
                        if (expectLossless)
                        {
                            Assert.True(diff.MaxChannelDiff == 0,
                                $"Expected lossless visual identity for {name} [{level}], got maxDiff={diff.MaxChannelDiff}");
                        }
                        if (name == "04_charts_screenshots.pdf")
                        {
                            var outAudit = PdfCompressionBenchmark.InspectPdf(outPath);
                            Assert.True(outAudit.Images.All(im => im.Filter.Contains("Flate", StringComparison.OrdinalIgnoreCase)),
                                $"Expected 04_charts_screenshots [{level}] graphics to stay lossless Flate, never JPEG.");
                        }
                    }
                }

                long posterOut = new FileInfo(Path.Combine(tempDir, "01_poster_alpha_high.pdf")).Length;
                long posterIn = new FileInfo(Path.Combine(tempDir, "01_poster_alpha.pdf")).Length;
                Assert.True(posterOut < posterIn * 0.85, $"Expected >15% Flate+SMask lossless savings on 01_poster_alpha, got {posterIn} -> {posterOut}");

                long logoOut = new FileInfo(Path.Combine(tempDir, "06_repeated_logo_high.pdf")).Length;
                long logoIn = new FileInfo(Path.Combine(tempDir, "06_repeated_logo.pdf")).Length;
                Assert.True(logoOut < logoIn * 0.30, $"Expected >70% dedup savings on 06_repeated_logo, got {logoIn} -> {logoOut}");

                byte[] textIn = File.ReadAllBytes(Path.Combine(tempDir, "05_text_only.pdf"));
                byte[] textOut = File.ReadAllBytes(Path.Combine(tempDir, "05_text_only_high.pdf"));
                Assert.True(textIn.AsSpan().SequenceEqual(textOut), "Expected byte-for-byte original copy when output >= input.");

                // Items G, C, D, E, F: JPEG scan, photo album, same-size grid, and lossless graphics
                long scannedOut = new FileInfo(Path.Combine(tempDir, "02_scanned_doc_balanced.pdf")).Length;
                long scannedIn = new FileInfo(Path.Combine(tempDir, "02_scanned_doc.pdf")).Length;
                Assert.True(scannedOut < scannedIn * 0.75, $"Expected >25% savings on 02_scanned_doc at balanced, got {scannedIn} -> {scannedOut}");

                long photoOut = new FileInfo(Path.Combine(tempDir, "03_photo_album_balanced.pdf")).Length;
                long photoIn = new FileInfo(Path.Combine(tempDir, "03_photo_album.pdf")).Length;
                Assert.True(photoOut < photoIn * 0.30, $"Expected >70% savings on 03_photo_album at balanced, got {photoIn} -> {photoOut}");

                long gridOut = new FileInfo(Path.Combine(tempDir, "07_same_size_grid_balanced.pdf")).Length;
                long gridIn = new FileInfo(Path.Combine(tempDir, "07_same_size_grid.pdf")).Length;
                Assert.True(gridOut < gridIn * 0.50, $"Expected >50% savings on 07_same_size_grid at balanced, got {gridIn} -> {gridOut}");

                // Owner-password-restricted PDF must output unlocked file even when output >= input
                string lockedInput = Path.Combine(tempDir, "owner_locked.pdf");
                string unlockedOutput = Path.Combine(tempDir, "owner_unlocked.pdf");
                using (var lockedDoc = new PdfDocument())
                {
                    var p = lockedDoc.AddPage();
                    using (var gfx = XGraphics.FromPdfPage(p))
                        gfx.DrawRectangle(XBrushes.SteelBlue, 20, 20, 100, 40);
                    lockedDoc.SecuritySettings.OwnerPassword = "owner-secret";
                    lockedDoc.SecuritySettings.PermitModifyDocument = false;
                    lockedDoc.Save(lockedInput);
                }
                engine.Compress(lockedInput, unlockedOutput, new Dictionary<string, object> { { LevelKey, LevelHigh } });
                using var reopened = PdfSharp.Pdf.IO.PdfReader.Open(unlockedOutput, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
                Assert.True(reopened.SecurityHandler == null || reopened.SecurityHandler.Elements.Count == 0,
                    "Expected owner-encrypted PDF output to be unlocked even when output >= input.");

                // HighQuality must preserve existing /DecodeParms (/Predictor 15) without corrupting stream
                string predInput = Path.Combine(tempDir, "predictor_preserved.pdf");
                string predOutput = Path.Combine(tempDir, "predictor_preserved_high.pdf");
                byte[] expectedRawPixels = new byte[64 * 64 * 3];
                for (int i = 0; i < expectedRawPixels.Length; i++)
                    expectedRawPixels[i] = (byte)((i * 17) & 0xFF);
                using (var predDoc = new PdfDocument())
                {
                    var page = predDoc.AddPage();
                    byte[] predEncoded = new byte[64 * (64 * 3 + 1)];
                    for (int y = 0; y < 64; y++)
                    {
                        predEncoded[y * (64 * 3 + 1)] = 0; // None filter with Predictor 15 tag
                        Buffer.BlockCopy(expectedRawPixels, y * 64 * 3, predEncoded, y * (64 * 3 + 1) + 1, 64 * 3);
                    }
                    byte[] compressedPred = Clickra.Core.Modules.Pdf.Compression.Processing.PdfLosslessStreamOptimizer.CompressZlibBest(predEncoded);
                    var imgDict = new PdfSharp.Pdf.PdfDictionary(predDoc);
                    imgDict.Elements.SetName("/Type", "/XObject");
                    imgDict.Elements.SetName("/Subtype", "/Image");
                    imgDict.Elements.SetInteger("/Width", 64);
                    imgDict.Elements.SetInteger("/Height", 64);
                    imgDict.Elements.SetName("/ColorSpace", "/DeviceRGB");
                    imgDict.Elements.SetInteger("/BitsPerComponent", 8);
                    imgDict.Elements.SetName("/Filter", "/FlateDecode");
                    var dp = new PdfSharp.Pdf.PdfDictionary(predDoc);
                    dp.Elements.SetInteger("/Predictor", 15);
                    dp.Elements.SetInteger("/Colors", 3);
                    dp.Elements.SetInteger("/BitsPerComponent", 8);
                    dp.Elements.SetInteger("/Columns", 64);
                    imgDict.Elements["/DecodeParms"] = dp;
                    imgDict.CreateStream(compressedPred);
                    predDoc.Internals.AddObject(imgDict);
                    var res = new PdfSharp.Pdf.PdfDictionary(predDoc);
                    var xobjs = new PdfSharp.Pdf.PdfDictionary(predDoc);
                    xobjs.Elements.SetReference("/Im1", imgDict);
                    res.Elements["/XObject"] = xobjs;
                    page.Elements["/Resources"] = res;
                    var cs = new PdfSharp.Pdf.PdfDictionary(predDoc);
                    cs.CreateStream(System.Text.Encoding.ASCII.GetBytes("q 64 0 0 64 0 0 cm /Im1 Do Q\n"));
                    predDoc.Internals.AddObject(cs);
                    page.Elements.SetReference("/Contents", cs);
                    predDoc.Save(predInput);
                }
                engine.Compress(predInput, predOutput, new Dictionary<string, object> { { LevelKey, LevelHigh } });
                PdfCompressionBenchmark.VerifyAllStreamsDecode(predOutput);
                Assert.True(PdfCompressionBenchmark.CompareVisuals(predInput, predOutput, null).MaxChannelDiff == 0,
                    "Expected HighQuality to preserve /DecodeParms predictor stream with zero visual diff.");

                // Extreme DPI (> 2400) stays untouched; 1016 DPI clamps to >= 128px / max 4x downscale
                string extremeInput = Path.Combine(tempDir, "extreme_dpi.pdf");
                string extremeOutput = Path.Combine(tempDir, "extreme_dpi_balanced.pdf");
                using (var extDoc = new PdfDocument())
                {
                    var page = extDoc.AddPage();
                    byte[] raw400 = new byte[400 * 400 * 3];
                    for (int i = 0; i < raw400.Length; i++) raw400[i] = (byte)((i * 13) & 0xFF);
                    var imBadge = new PdfSharp.Pdf.PdfDictionary(extDoc);
                    imBadge.Elements.SetName("/Type", "/XObject");
                    imBadge.Elements.SetName("/Subtype", "/Image");
                    imBadge.Elements.SetInteger("/Width", 400);
                    imBadge.Elements.SetInteger("/Height", 400);
                    imBadge.Elements.SetName("/ColorSpace", "/DeviceRGB");
                    imBadge.Elements.SetInteger("/BitsPerComponent", 8);
                    imBadge.Elements.SetName("/Filter", "/FlateDecode");
                    imBadge.CreateStream(Clickra.Core.Modules.Pdf.Compression.Processing.PdfLosslessStreamOptimizer.CompressZlibBest(raw400));
                    extDoc.Internals.AddObject(imBadge);

                    byte[] rawLogo = new byte[1200 * 400 * 3];
                    for (int y = 0; y < 400; y++)
                    {
                        for (int x = 0; x < 1200; x++)
                        {
                            int idx = (y * 1200 + x) * 3;
                            rawLogo[idx] = (byte)((x * 255 / 1200) ^ ((y >> 3) * 17));
                            rawLogo[idx + 1] = (byte)(y * 255 / 400);
                            rawLogo[idx + 2] = (byte)(((x + y) * 19) & 0xFF);
                        }
                    }
                    var imLogo = new PdfSharp.Pdf.PdfDictionary(extDoc);
                    imLogo.Elements.SetName("/Type", "/XObject");
                    imLogo.Elements.SetName("/Subtype", "/Image");
                    imLogo.Elements.SetInteger("/Width", 1200);
                    imLogo.Elements.SetInteger("/Height", 400);
                    imLogo.Elements.SetName("/ColorSpace", "/DeviceRGB");
                    imLogo.Elements.SetInteger("/BitsPerComponent", 8);
                    imLogo.Elements.SetName("/Filter", "/FlateDecode");
                    imLogo.CreateStream(Clickra.Core.Modules.Pdf.Compression.Processing.PdfLosslessStreamOptimizer.CompressZlibBest(rawLogo));
                    extDoc.Internals.AddObject(imLogo);

                    var res = new PdfSharp.Pdf.PdfDictionary(extDoc);
                    var xobjs = new PdfSharp.Pdf.PdfDictionary(extDoc);
                    xobjs.Elements.SetReference("/ImBadge", imBadge);
                    xobjs.Elements.SetReference("/ImLogo", imLogo);
                    res.Elements["/XObject"] = xobjs;
                    page.Elements["/Resources"] = res;
                    // ImBadge: 400px at 28.34pt -> 1016 DPI (clamped to >=128px); ImLogo: 1200px at 24pt -> 3600 DPI (>2400, kept)
                    var cs = new PdfSharp.Pdf.PdfDictionary(extDoc);
                    cs.CreateStream(System.Text.Encoding.ASCII.GetBytes("q 28.34 0 0 28.34 10 10 cm /ImBadge Do Q\nq 24 0 0 8 50 10 cm /ImLogo Do Q\n"));
                    extDoc.Internals.AddObject(cs);
                    page.Elements.SetReference("/Contents", cs);
                    extDoc.Save(extremeInput);
                }
                engine.Compress(extremeInput, extremeOutput, new Dictionary<string, object> { { LevelKey, LevelBalanced } });
                var extremeAudit = PdfCompressionBenchmark.InspectPdf(extremeOutput);
                var outBadge = extremeAudit.Images.First(i => i.Width == i.Height);
                var outLogo = extremeAudit.Images.First(i => i.Width > i.Height);
                Assert.True(outBadge.Width >= 128 && outBadge.Height >= 128, $"Expected >=128px floor on 1016 DPI image, got {outBadge.Width}x{outBadge.Height}");
                Assert.True(outLogo.Width >= 300 && outLogo.Height >= 128 && outLogo.Width < 1200,
                    $"Expected 3600 DPI 1200x400 image to apply 4x cap & 128px floor, got {outLogo.Width}x{outLogo.Height}");

                // Anti-aliased screenshot (>256 distinct colors, >=70% top-16 coverage) must stay lossless Flate
                string uiShotInput = Path.Combine(tempDir, "aa_screenshot.pdf");
                string uiShotOutput = Path.Combine(tempDir, "aa_screenshot_balanced.pdf");
                using (var shotDoc = new PdfDocument())
                {
                    var page = shotDoc.AddPage();
                    byte[] shotRaw = new byte[300 * 300 * 3];
                    for (int y = 0; y < 300; y++)
                    {
                        for (int x = 0; x < 300; x++)
                        {
                            int idx = (y * 300 + x) * 3;
                            if (y < 290)
                            {
                                // 96% flat UI background
                                shotRaw[idx] = 245; shotRaw[idx + 1] = 247; shotRaw[idx + 2] = 250;
                            }
                            else
                            {
                                // 4% anti-aliased edge with >260 distinct colors
                                int v = (x + y * 3) % 270;
                                shotRaw[idx] = (byte)(v & 0xFF);
                                shotRaw[idx + 1] = (byte)((v >> 1) & 0xFF);
                                shotRaw[idx + 2] = (byte)((v * 7) & 0xFF);
                            }
                        }
                    }
                    var imShot = new PdfSharp.Pdf.PdfDictionary(shotDoc);
                    imShot.Elements.SetName("/Type", "/XObject");
                    imShot.Elements.SetName("/Subtype", "/Image");
                    imShot.Elements.SetInteger("/Width", 300);
                    imShot.Elements.SetInteger("/Height", 300);
                    imShot.Elements.SetName("/ColorSpace", "/DeviceRGB");
                    imShot.Elements.SetInteger("/BitsPerComponent", 8);
                    imShot.Elements.SetName("/Filter", "/FlateDecode");
                    imShot.CreateStream(Clickra.Core.Modules.Pdf.Compression.Processing.PdfLosslessStreamOptimizer.CompressZlibBest(shotRaw));
                    shotDoc.Internals.AddObject(imShot);
                    var res = new PdfSharp.Pdf.PdfDictionary(shotDoc);
                    var xobjs = new PdfSharp.Pdf.PdfDictionary(shotDoc);
                    xobjs.Elements.SetReference("/ImShot", imShot);
                    res.Elements["/XObject"] = xobjs;
                    page.Elements["/Resources"] = res;
                    var cs = new PdfSharp.Pdf.PdfDictionary(shotDoc);
                    cs.CreateStream(System.Text.Encoding.ASCII.GetBytes("q 72 0 0 72 10 10 cm /ImShot Do Q\n"));
                    shotDoc.Internals.AddObject(cs);
                    page.Elements.SetReference("/Contents", cs);
                    shotDoc.Save(uiShotInput);
                }
                engine.Compress(uiShotInput, uiShotOutput, new Dictionary<string, object> { { LevelKey, LevelBalanced } });
                PdfCompressionBenchmark.VerifyAllStreamsDecode(uiShotOutput);
                var shotAudit = PdfCompressionBenchmark.InspectPdf(uiShotOutput);
                Assert.True(shotAudit.Images.All(im => im.Filter.Contains("Flate", StringComparison.OrdinalIgnoreCase)),
                    "Expected anti-aliased screenshot (>=70% top-16 coverage) to stay lossless Flate, never JPEG.");

                // Item H: no-savings reason messages
                string textReason = NativePdfCompressionEngine.FormatCompressionSummary(
                    1024, 1024, "zh-TW", 0, Clickra.Core.Modules.Pdf.Compression.Processing.PdfCompressionNoSavingsReason.MainlyTextOrVectors);
                string smallReason = NativePdfCompressionEngine.FormatCompressionSummary(
                    1024, 1024, "en-US", 0, Clickra.Core.Modules.Pdf.Compression.Processing.PdfCompressionNoSavingsReason.ImagesAlreadySmall);
                string unsupportedReason = NativePdfCompressionEngine.FormatCompressionSummary(
                    1024, 1024, "zh-TW", 0, Clickra.Core.Modules.Pdf.Compression.Processing.PdfCompressionNoSavingsReason.UnsupportedImageFormats);
                Assert.True(textReason.Contains("文字和線條圖", StringComparison.Ordinal), $"Unexpected text reason: {textReason}");
                Assert.True(smallReason.Contains("already small", StringComparison.Ordinal), $"Unexpected small reason: {smallReason}");
                Assert.True(unsupportedReason.Contains("無法壓縮的圖片格式", StringComparison.Ordinal), $"Unexpected unsupported reason: {unsupportedReason}");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });
    }

    private static void AssertCompressionReducesSize(string input, string output, string level, string failureMessage)
    {
        new PdfCompressionProcessor().Process(
            new List<string> { input },
            output,
            new Dictionary<string, object> { { LevelKey, level } });

        long inputBytes = new FileInfo(input).Length;
        long outputBytes = new FileInfo(output).Length;
        Assert.True(outputBytes < inputBytes, $"{failureMessage} Input: {inputBytes}, output: {outputBytes}.");
    }

    private static void AssertAllEmbeddedFontsPreserved(string pdfPath)
    {
        using var doc = PdfSharp.Pdf.IO.PdfReader.Open(pdfPath, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        int descriptors = 0;
        foreach (var obj in doc.Internals.GetAllObjects())
        {
            if (obj is PdfDictionary dict && dict.Elements.GetName("/Type") == "/FontDescriptor")
            {
                descriptors++;
                Assert.True(dict.Elements.ContainsKey("/FontFile2"),
                    $"Font {dict.Elements.GetName("/FontName")} lost its embedded font file.");
            }
        }
        Assert.True(descriptors == 2, $"Expected both font descriptors to remain, found {descriptors}.");
    }

    private static void RegisterPdfCompressionOptimizationTests(TestRunner runner)
    {
        runner.Run("PDF compression minifies verbose page content streams", () => RunWithTempFiles((input, output) =>
        {
            CreateVerboseContentPdf(input);
            AssertCompressionReducesSize(input, output, LevelBalanced, "Expected content stream minification to reduce size.");
        }));

        runner.Run("PDF compression deduplicates repeated embedded font streams", () => RunWithTempFiles((input, output) =>
        {
            CreatePdfWithDuplicateFontStreams(input);
            AssertCompressionReducesSize(input, output, LevelBalanced, "Expected duplicate font streams to be deduplicated.");
        }));

        runner.Run("PDF compression keeps embedded fonts at every level", () => RunWithTempFiles((input, output) =>
        {
            // 3.21 and earlier removed fonts over 100 KB at "small"; the output then looked different
            // on computers without those fonts. Fonts must survive, even if an old caller asks.
            CreatePdfWithDuplicateFontStreams(input);
            new PdfCompressionProcessor().Process(
                new List<string> { input },
                output,
                new Dictionary<string, object> { { LevelKey, LevelSmall }, { "strip_fonts", true } });

            AssertAllEmbeddedFontsPreserved(output);
        }));

        runner.Run("PDF compression downsamples high-DPI images", () => RunWithTempFiles((input, output) =>
        {
            CreatePdfWithHighResImage(input);
            new PdfCompressionProcessor().Process(
                new List<string> { input },
                output,
                new Dictionary<string, object> { { LevelKey, LevelSmall } });

            Assert.True(File.Exists(output), "Expected output file to exist.");

            using var doc = PdfSharp.Pdf.IO.PdfReader.Open(output, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
            var objects = doc.Internals.GetAllObjects();
            bool foundImage = false;
            foreach (var obj in objects)
            {
                if (obj is PdfDictionary dict && dict.Elements.GetName("/Subtype") == "/Image")
                {
                    int w = dict.Elements.GetInteger("/Width");
                    int h = dict.Elements.GetInteger("/Height");
                    Assert.True(w < 1000, $"Expected image width to be downsampled from 1000, but got: {w}");
                    Assert.True(h < 1000, $"Expected image height to be downsampled from 1000, but got: {h}");
                    foundImage = true;
                }
            }
            Assert.True(foundImage, "Expected to find compressed image in output PDF.");
        }));

    }

    private static void RegisterPdfCompressionPresetTests(TestRunner runner)
    {
        runner.Run("PDF compression presets live in one table shared by the processor and the UIs", () =>
        {
            // The 0-2 slider maps onto the three levels.
            Assert.True(PdfCompressionOptions.FromSliderLevel(0) == PdfCompressionLevel.Small, "Slider 0 must mean small.");
            Assert.True(PdfCompressionOptions.FromSliderLevel(1) == PdfCompressionLevel.Balanced, "Slider 1 must mean balanced.");
            Assert.True(PdfCompressionOptions.FromSliderLevel(2) == PdfCompressionLevel.HighQuality, "Slider 2 must mean high quality.");
            Assert.Equal(LevelSmall, PdfCompressionOptions.ToOptionName(PdfCompressionLevel.Small));
            Assert.Equal(LevelBalanced, PdfCompressionOptions.ToOptionName(PdfCompressionLevel.Balanced));
            Assert.Equal(LevelHigh, PdfCompressionOptions.ToOptionName(PdfCompressionLevel.HighQuality));

            // The processor must take its numbers from that same table rather than repeating them,
            // otherwise a level change would compress with one set of values and report another.
            foreach (var level in new[] { PdfCompressionLevel.Small, PdfCompressionLevel.Balanced, PdfCompressionLevel.HighQuality })
            {
                var preset = PdfCompressionOptions.GetPreset(level);
                var settings = PdfCompressionSettings.Parse(new Dictionary<string, object>
                {
                    { LevelKey, PdfCompressionOptions.ToOptionName(level) }
                });
                Assert.True(settings.Level == level, $"The parsed level must round-trip for {level}.");
                Assert.True(settings.TargetDpi == preset.TargetDpi, $"{level} must use the preset DPI.");
                Assert.True(settings.JpegQuality == preset.JpegQuality, $"{level} must use the preset JPEG quality.");
                Assert.True(settings.RemoveMetadata == preset.RemoveMetadata, $"{level} must use the preset metadata flag.");
                Assert.True(settings.MinifyContent, $"{level} must always minify content streams.");
            }

            // Fonts are never removed and minification is always on, even when an old caller or a
            // saved 3.x setting still sends the retired keys (2026-11-20).
            var legacy = PdfCompressionSettings.Parse(new Dictionary<string, object>
            {
                { LevelKey, LevelSmall },
                { "strip_fonts", true },
                { "minify_content", false }
            });
            Assert.True(legacy.MinifyContent, "The retired minify_content key must not turn minification off.");
            Assert.True(legacy.RemoveMetadata, "Small still drops disposable metadata.");

            // Persisted slider values normalize through the settings registry before the use case snapshots them.
            string origLevel = ClickraStorage.GetSetting(ClickraSettings.PdfCompressImageLevel);
            try
            {
                Assert.Equal(0, ClickraSettings.NormalizePdfCompressLevel(0));
                Assert.Equal(1, ClickraSettings.NormalizePdfCompressLevel(1));
                Assert.Equal(2, ClickraSettings.NormalizePdfCompressLevel(2));
                Assert.Equal(2, ClickraSettings.NormalizePdfCompressLevel(3));
                Assert.Equal(1, ClickraSettings.NormalizePdfCompressLevel(4));
            }
            finally
            {
                ClickraStorage.SaveSetting(ClickraSettings.PdfCompressImageLevel, origLevel);
            }
        });
    }

    private static void RegisterPdfCompressionUseCaseTests(TestRunner runner)
    {
        runner.Run("PDF compression use case owns planning and saved options", () =>
        {
            string input = Path.Combine(Path.GetTempPath(), $"clickra-compress-plan-{Guid.NewGuid():N}.pdf");
            string originalLevel = ClickraStorage.GetSetting(ClickraSettings.PdfCompressImageLevel);
            try
            {
                ClickraStorage.SaveSetting(ClickraSettings.PdfCompressImageLevel, "0");
                var useCase = new CompressPdfUseCase();
                ConversionPlan plan = useCase.Plan(new ConversionRequest(
                    CompressPdfUseCase.CommandName,
                    new[] { input }));

                ClickraStorage.SaveSetting(ClickraSettings.PdfCompressImageLevel, "2");

                Assert.Equal(Path.Combine(ClickraStorage.GetOutputDir(input), Path.GetFileNameWithoutExtension(input) + "_compressed.pdf"), plan.Outputs[0]);
                Assert.Equal(LevelSmall, (string)plan.NormalizedOptions[CompressPdfUseCase.LevelOptionKey]);
                Assert.False(plan.NormalizedOptions.ContainsKey("strip_fonts"),
                    "PDF compression planning must not inject the retired strip-fonts option.");
                Assert.False(plan.NormalizedOptions.ContainsKey("minify_content"),
                    "PDF compression planning must not inject the retired minify-content option.");
                Assert.True(plan.RequiredCapabilities.Count == 0,
                    "PDF compression must not require a presentation interaction capability.");
            }
            finally
            {
                ClickraStorage.SaveSetting(ClickraSettings.PdfCompressImageLevel, originalLevel);
            }
        });

        runner.Run("PDF compression use case honors explicit level and output directory", () =>
        {
            string input = Path.Combine(Path.GetTempPath(), $"clickra-compress-plan-{Guid.NewGuid():N}.pdf");
            string outputDir = Path.Combine(Path.GetTempPath(), $"clickra-compress-out-{Guid.NewGuid():N}");
            var useCase = new CompressPdfUseCase();
            ConversionPlan plan = useCase.Plan(new ConversionRequest(
                CompressPdfUseCase.CommandName,
                new[] { input },
                new Dictionary<string, object> { [CompressPdfUseCase.LevelOptionKey] = LevelHigh },
                OutputOverride: outputDir));

            Assert.Equal(Path.Combine(Path.GetFullPath(outputDir), Path.GetFileNameWithoutExtension(input) + "_compressed.pdf"), plan.Outputs[0]);
            Assert.Equal(LevelHigh, (string)plan.NormalizedOptions[CompressPdfUseCase.LevelOptionKey]);
        });

        runner.Run("PDF compression use case can run without task tracking", () => RunWithTempFiles((input, output) =>
        {
            CreateSamplePdf(input);
            var useCase = new CompressPdfUseCase();
            ConversionPlan plan = useCase.Plan(new ConversionRequest(
                CompressPdfUseCase.CommandName,
                new[] { input },
                new Dictionary<string, object> { [CompressPdfUseCase.LevelOptionKey] = LevelBalanced },
                OutputOverride: Path.GetDirectoryName(output),
                TrackTaskLifecycle: false));
            var interaction = new DelegateConversionInteraction(
                (_, _, _, _) => Task.FromResult<string?>(null),
                (_, _, _) => Task.FromResult<string?>(null),
                (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));

            ConversionResult result = useCase.ExecuteAsync(plan, interaction, progress: null).GetAwaiter().GetResult();

            Assert.True(result.Status == ConversionResultStatus.Succeeded, result.Error ?? "Expected compression success.");
            Assert.True(string.IsNullOrEmpty(result.TaskId), "Untracked compression must not create a task identity.");
            Assert.True(File.Exists(plan.Outputs[0]), "Expected compressed output from application use case.");
            TryDelete(plan.Outputs[0]);
        }));

        runner.Run("PDF compression reports a missing input as a failure", () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), $"clickra-compress-missing-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            try
            {
                string first = Path.Combine(dir, "a.pdf");
                string missing = Path.Combine(dir, "b.pdf");
                string last = Path.Combine(dir, "c.pdf");
                CreatePdfWithDuplicateFontStreams(first);
                File.Copy(first, missing);
                File.Copy(first, last);
                var useCase = new CompressPdfUseCase();
                ConversionPlan plan = useCase.Plan(new ConversionRequest(
                    CompressPdfUseCase.CommandName,
                    new[] { first, missing, last },
                    new Dictionary<string, object> { [CompressPdfUseCase.LevelOptionKey] = LevelBalanced },
                    OutputOverride: Path.Combine(dir, "out"),
                    TrackTaskLifecycle: false));
                File.Delete(missing);
                var interaction = new DelegateConversionInteraction(
                    (_, _, _, _) => Task.FromResult<string?>(null),
                    (_, _, _) => Task.FromResult<string?>(null),
                    (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));

                ConversionResult result = useCase.ExecuteAsync(plan, interaction, progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Failed,
                    $"A missing input must fail the run, not report success (got {result.Status}).");
                Assert.True(result.FailureKind == ConversionFailureKind.FileNotFound,
                    $"The failure must say the file was not found (got {result.FailureKind}).");
                Assert.True(result.CompletedFiles == 1,
                    $"Only the file before the missing one counts as done (got {result.CompletedFiles}).");
            }
            finally
            {
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch (IOException)
                {
                    // Cleanup of temporary directory is best-effort.
                }
            }
        });

        runner.Run("PDF compression slider surfaces expose exactly three presets", TestPdfCompressionSliderSurfaces);
        runner.Run("PDF compression cancels cleanly mid-image optimization without leaving partial output or temp dirs", TestPdfCompressionMidRunCancellation);
        runner.Run("PDF compression reports continuous progress updates during image optimization", TestPdfCompressionContinuousImageProgress);
        runner.Run("PDF compression output streams are deterministic across repeated runs and parallelism", TestPdfCompressionDeterminism);
        runner.Run("PDF compression scales parallelism from injected available memory", TestPdfCompressionMemoryBasedParallelism);
    }

    private static void TestPdfCompressionMidRunCancellation()
    {
        RunWithTempFiles((input, output) =>
        {
            CreateMultiImagePdf(input, imageCount: 6, width: 600, height: 600);
            string tempRoot = Path.Combine(Path.GetTempPath(), "ClickraPdfCompression");
            string[] beforeDirs = Directory.Exists(tempRoot) ? Directory.GetDirectories(tempRoot) : Array.Empty<string>();

            var engine = new NativePdfCompressionEngine();
            var options = new Dictionary<string, object> { { LevelKey, LevelBalanced }, { "language", "en-US" } };
            using var cts = new CancellationTokenSource();

            Assert.Throws<OperationCanceledException>(() =>
                engine.Compress(input, output, options, (p, _, _) =>
                {
                    if (p > 20 && p < 85)
                        cts.Cancel();
                }, cts.Token));

            Assert.True(!File.Exists(output), "Canceled compression must not leave a partial output PDF.");
            string[] afterDirs = Directory.Exists(tempRoot) ? Directory.GetDirectories(tempRoot) : Array.Empty<string>();
            Assert.Equal(beforeDirs.Length, afterDirs.Length);
        });
    }

    private static void TestPdfCompressionContinuousImageProgress()
    {
        RunWithTempFiles((input, output) =>
        {
            CreateMultiImagePdf(input, imageCount: 6, width: 600, height: 600);
            var engine = new NativePdfCompressionEngine();
            var options = new Dictionary<string, object> { { LevelKey, LevelBalanced }, { "language", "en-US" } };
            var updates = new List<(int Progress, string Message)>();

            engine.Compress(input, output, options, (p, _, msg) => updates.Add((p, msg)));

            int[] imageStageProgress = updates
                .Where(u => u.Progress > 20 && u.Progress < 85)
                .Select(u => u.Progress)
                .Distinct()
                .ToArray();
            Assert.True(imageStageProgress.Length >= 3,
                $"Expected multiple distinct progress updates during image optimization, got {imageStageProgress.Length}.");

            for (int i = 1; i < updates.Count; i++)
            {
                Assert.True(updates[i].Progress >= updates[i - 1].Progress,
                    $"Expected monotonic progress, but {updates[i].Progress} < {updates[i - 1].Progress}.");
            }
            Assert.Equal(100, updates[^1].Progress);
        });
    }

    private static void TestPdfCompressionDeterminism()
    {
        RunWithTempFiles((input, outputA) =>
        {
            string outputB = Path.Combine(Path.GetTempPath(), $"clickra-compress-det-b-{Guid.NewGuid():N}.pdf");
            string outputSingle = Path.Combine(Path.GetTempPath(), $"clickra-compress-det-1-{Guid.NewGuid():N}.pdf");
            try
            {
                CreateMultiImagePdf(input, imageCount: 6, width: 500, height: 500);
                var engine = new NativePdfCompressionEngine();
                var options = new Dictionary<string, object> { { LevelKey, LevelBalanced } };

                engine.Compress(input, outputA, options, onProgress: null, maxDegreeOfParallelism: 0, CancellationToken.None);
                engine.Compress(input, outputB, options, onProgress: null, maxDegreeOfParallelism: 0, CancellationToken.None);
                engine.Compress(input, outputSingle, options, onProgress: null, maxDegreeOfParallelism: 1, CancellationToken.None);

                List<(string Type, string Subtype, byte[] Bytes)> streamsA = ExtractAllPdfStreams(outputA);
                List<(string Type, string Subtype, byte[] Bytes)> streamsB = ExtractAllPdfStreams(outputB);
                List<(string Type, string Subtype, byte[] Bytes)> streamsSingle = ExtractAllPdfStreams(outputSingle);

                Assert.Equal(streamsA.Count, streamsB.Count);
                Assert.Equal(streamsA.Count, streamsSingle.Count);

                for (int i = 0; i < streamsA.Count; i++)
                {
                    Assert.True(streamsA[i].Bytes.SequenceEqual(streamsB[i].Bytes),
                        $"Repeated parallel run stream #{i} ({streamsA[i].Type}/{streamsA[i].Subtype}) differed ({streamsA[i].Bytes.Length} vs {streamsB[i].Bytes.Length} bytes).");
                    Assert.True(streamsA[i].Bytes.SequenceEqual(streamsSingle[i].Bytes),
                        $"Parallel vs single-thread stream #{i} ({streamsA[i].Type}/{streamsA[i].Subtype}) differed ({streamsA[i].Bytes.Length} vs {streamsSingle[i].Bytes.Length} bytes).");
                }
            }
            finally
            {
                TryDelete(outputB);
                TryDelete(outputSingle);
            }
        });
    }

    private static void TestPdfCompressionMemoryBasedParallelism()
    {
        const long a4Pixels = 2480L * 3508L;
        int cpuCap = Math.Min(4, Math.Max(1, Environment.ProcessorCount));

        int highMem = PdfImageStreamCodec.ResolveImageParallelismForMaxPixels(
            a4Pixels, availableMemoryBytes: 64L * 1024 * 1024 * 1024);
        Assert.Equal(cpuCap, highMem);

        int mediumMem = PdfImageStreamCodec.ResolveImageParallelismForMaxPixels(
            a4Pixels, availableMemoryBytes: 4L * 1024 * 1024 * 1024);
        Assert.Equal(Math.Min(2, cpuCap), mediumMem);

        int lowMem = PdfImageStreamCodec.ResolveImageParallelismForMaxPixels(
            a4Pixels, availableMemoryBytes: 256L * 1024 * 1024);
        Assert.Equal(1, lowMem);

        int zeroMem = PdfImageStreamCodec.ResolveImageParallelismForMaxPixels(
            a4Pixels, availableMemoryBytes: 0L);
        Assert.Equal(1, zeroMem);

        int explicitOverride = PdfImageStreamCodec.ResolveImageParallelismForMaxPixels(
            a4Pixels, requested: 2, availableMemoryBytes: 64L * 1024 * 1024);
        Assert.Equal(2, explicitOverride);
    }

    private static List<(string Type, string Subtype, byte[] Bytes)> ExtractAllPdfStreams(string pdfPath)
    {
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
        var streams = new List<(string, string, byte[])>();
        foreach (PdfObject obj in doc.Internals.GetAllObjects())
        {
            if (obj is PdfDictionary dict && dict.Stream?.Value != null)
            {
                string type = dict.Elements.GetName("/Type");
                if (type == "/XRef" || type == "/ObjStm" || type == "/Metadata")
                    continue;
                streams.Add((type, dict.Elements.GetName("/Subtype"), dict.Stream.Value));
            }
        }
        return streams;
    }

    private static void CreateMultiImagePdf(string path, int imageCount, int width, int height)
    {
        using var document = new PdfDocument();
        int stride = width * 3;
        for (int idx = 0; idx < imageCount; idx++)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(300);
            page.Height = XUnit.FromPoint(300);

            byte[] rgb = new byte[stride * height];
            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int offset = row + x * 3;
                    rgb[offset] = (byte)((x * 3 + idx * 37) & 0xFF);
                    rgb[offset + 1] = (byte)((y * 5 + idx * 53) & 0xFF);
                    rgb[offset + 2] = (byte)(((x + y) * 2 + idx * 71) & 0xFF);
                }
            }

            var img = new PdfDictionary(document);
            img.Elements.SetName("/Type", "/XObject");
            img.Elements.SetName("/Subtype", "/Image");
            img.Elements.SetInteger("/Width", width);
            img.Elements.SetInteger("/Height", height);
            img.Elements.SetInteger("/BitsPerComponent", 8);
            img.Elements.SetName("/ColorSpace", "/DeviceRGB");
            img.CreateStream(rgb);
            document.Internals.AddObject(img);

            var xobjects = new PdfDictionary(document);
            xobjects.Elements.SetReference("/Im0", img);
            page.Resources.Elements["/XObject"] = xobjects;
            SetPageContent(page, Encoding.ASCII.GetBytes("q 60 0 0 60 10 10 cm /Im0 Do Q"));
        }
        document.Save(path);
    }

    private static void TestPdfCompressionSliderSurfaces()
    {
        SettingDescriptor descriptor = SettingPageRegistry.GetDescriptor(ClickraSettings.PdfCompressImageLevel)
            ?? throw new InvalidOperationException("PDF compression descriptor must be registered.");
        NumericSettingRange range = descriptor.GetEffectiveNumericRange()
            ?? throw new InvalidOperationException("PDF compression descriptor must expose a numeric range.");
        Assert.Equal(3, range.Max - range.Min + 1);
        Assert.Equal(3, descriptor.SliderLabels?.Count ?? 0);
    }

    private static void RunWithTempFiles(Action<string, string> testAction)
    {
        string input = Path.Combine(Path.GetTempPath(), $"clickra-compress-{Guid.NewGuid():N}.pdf");
        string output = Path.Combine(Path.GetTempPath(), $"clickra-compress-{Guid.NewGuid():N}_compressed.pdf");
        try
        {
            testAction(input, output);
        }
        finally
        {
            TryDelete(input);
            TryDelete(output);
        }
    }

    private static void CreateSamplePdf(string path)
    {
        using var document = new PdfDocument();
        document.Info.Title = "Clickra compression fixture";
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(300);
        page.Height = XUnit.FromPoint(300);
        document.Save(path);
    }

    private static void CreateVerboseContentPdf(string path)
    {
        using var document = new PdfDocument();
        document.Options.NoCompression = true;
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(300);
        page.Height = XUnit.FromPoint(300);

        var builder = new StringBuilder();
        for (int i = 0; i < 800; i++)
        {
            builder.AppendLine($"% generated content comment {i:0000} {i * 7919:X8} {i * 104729:X8} {i * 15485863:X8} should be removed");
            builder.AppendLine("q      1   0   0   1      0      0      cm");
            builder.AppendLine($"{10 + i % 40}      {20 + i % 70}      12      6      re       f");
            builder.AppendLine("Q");
        }

        SetPageContent(page, Encoding.ASCII.GetBytes(builder.ToString()));
        document.Save(path);
    }

    private static void CreatePdfWithDuplicateFontStreams(string path)
    {
        using var document = new PdfDocument();
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(300);
        page.Height = XUnit.FromPoint(300);

        byte[] fakeFontBytes = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("Clickra duplicate font payload 0123456789\n", 5000)));
        PdfDictionary fontFile1 = CreateFontFile(document, fakeFontBytes);
        PdfDictionary fontFile2 = CreateFontFile(document, fakeFontBytes);
        PdfDictionary descriptor1 = CreateFontDescriptor(document, "/ClickraFontA", fontFile1);
        PdfDictionary descriptor2 = CreateFontDescriptor(document, "/ClickraFontB", fontFile2);
        PdfDictionary font1 = CreateFont(document, "/ClickraFontA", descriptor1);
        PdfDictionary font2 = CreateFont(document, "/ClickraFontB", descriptor2);

        var fonts = new PdfDictionary(document);
        fonts.Elements.SetReference("/F1", font1);
        fonts.Elements.SetReference("/F2", font2);
        page.Resources.Elements["/Font"] = fonts;
        SetPageContent(page, Encoding.ASCII.GetBytes("BT /F1 12 Tf 20 260 Td (A) Tj /F2 12 Tf 20 240 Td (B) Tj ET"));

        document.Save(path);
    }

    private static void CreatePdfWithHighResImage(string path)
    {
        using var document = new PdfDocument();
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(300);
        page.Height = XUnit.FromPoint(300);

        using var bmp = new System.Drawing.Bitmap(1000, 1000, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var bmpData = bmp.LockBits(
            new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
            System.Drawing.Imaging.ImageLockMode.WriteOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            int bytes = Math.Abs(bmpData.Stride) * bmp.Height;
            byte[] buffer = new byte[bytes];
            for (int i = 0; i < bytes; i += 4)
            {
                buffer[i] = (byte)(i & 0xFF);
                buffer[i + 1] = (byte)((i >> 8) & 0xFF);
                buffer[i + 2] = (byte)((i >> 16) & 0xFF);
                buffer[i + 3] = 255;
            }
            System.Runtime.InteropServices.Marshal.Copy(buffer, 0, bmpData.Scan0, bytes);
        }
        finally
        {
            bmp.UnlockBits(bmpData);
        }

        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        ms.Position = 0;

        using var gfx = XGraphics.FromPdfPage(page);
        using var ximg = XImage.FromStream(ms);
        gfx.DrawImage(ximg, 10, 10, 30, 30);
        document.Save(path);
    }

    private static void SetPageContent(PdfPage page, byte[] bytes)
    {
        PdfContent content = page.Contents.AppendContent();
        if (content.Stream == null)
            content.CreateStream(bytes);
        else
            content.Stream.Value = bytes;
        content.Elements.Remove("/Filter");
    }

    private static PdfDictionary CreateFontFile(PdfDocument document, byte[] bytes)
    {
        var fontFile = new PdfDictionary(document);
        fontFile.Elements.SetInteger("/Length1", bytes.Length);
        fontFile.CreateStream(bytes);
        document.Internals.AddObject(fontFile);
        return fontFile;
    }

    private static PdfDictionary CreateFontDescriptor(PdfDocument document, string fontName, PdfDictionary fontFile)
    {
        var descriptor = new PdfDictionary(document);
        descriptor.Elements.SetName("/Type", "/FontDescriptor");
        descriptor.Elements.SetName("/FontName", fontName);
        descriptor.Elements.SetInteger("/Flags", 4);
        descriptor.Elements.SetReference("/FontFile2", fontFile);
        document.Internals.AddObject(descriptor);
        return descriptor;
    }

    private static PdfDictionary CreateFont(PdfDocument document, string fontName, PdfDictionary descriptor)
    {
        var font = new PdfDictionary(document);
        font.Elements.SetName("/Type", "/Font");
        font.Elements.SetName("/Subtype", "/TrueType");
        font.Elements.SetName("/BaseFont", fontName);
        font.Elements.SetReference("/FontDescriptor", descriptor);
        document.Internals.AddObject(font);
        return font;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* Best-effort cleanup; ignore file access errors */ }
    }

    private sealed class RecordingPdfCompressionEngine : IPdfCompressionEngine
    {
        public string InputPath { get; private set; } = "";
        public string OutputPath { get; private set; } = "";
        public PdfCompressionLevel Level { get; private set; }

        public void Compress(
            string inputPath,
            string outputPath,
            Dictionary<string, object>? options,
            Action<int, int, string>? onProgress = null,
            CancellationToken cancellationToken = default)
        {
            InputPath = inputPath;
            OutputPath = outputPath;
            var settings = PdfCompressionSettings.Parse(options);
            Level = settings.Level;
        }
    }
}
