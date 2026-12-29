using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Clickra.Core.Application;
using Clickra.Core.Modules.File.BatchRename.Application;
using Clickra.Core.Modules.File.BatchRename.Domain;
using Clickra.Core.Modules.File.BatchRename.Processing;
using Clickra.Core.Modules.Pdf.Print.Processing;
using Clickra.Core.Modules.Pdf.Translation.Model;
using Clickra.Core.Modules.Pdf.Translation.Pipeline;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Settings.Presentation;
using Clickra.Core.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterBatch4CoreGapsTests(TestRunner runner)
    {
        runner.Run("Batch 4 Core: PdfAnnotationPatternBuilder and PdfAnnotationTextMatcher cover patterns and scoring", TestPdfAnnotationPatternBuilderAndTextMatcher);
        runner.Run("Batch 4 Core: BatchRenameUseCase validates, resolves files, plans, and executes renames", TestBatchRenameUseCaseValidationAndExecution);
        runner.Run("Batch 4 Core: SettingsPresentationController reads, writes, and maps descriptors", TestSettingsPresentationControllerReadWrite);
        runner.Run("Batch 4 Core: PdfPageThumbnailRenderer and PdfPrintProcessor read pages and render thumbnails", TestPdfThumbnailRendererAndPrintReaders);
    }

    private static void TestPdfAnnotationPatternBuilderAndTextMatcher()
    {
        List<string> romanPatterns = PdfAnnotationPatternBuilder.BuildAnnotationSearchPatterns("III. Experimental Setup");
        Assert.True(romanPatterns.Count > 0, "Roman section heading must produce search patterns.");
        Assert.True(romanPatterns.Any(p => p.Contains("III", StringComparison.Ordinal)),
            "Roman section heading patterns must include 'III'.");
        Assert.True(romanPatterns.Any(p => p.Contains("三", StringComparison.Ordinal)),
            "Roman section heading patterns must include Chinese numeral '三'.");

        List<string> emptyPatterns = PdfAnnotationPatternBuilder.BuildAnnotationSearchPatterns("   ");
        Assert.Equal(0, emptyPatterns.Count);

        Assert.True(PdfAnnotationPatternBuilder.CharEqualsNormalized('a', 'A'),
            "Lowercase ASCII character must match uppercase via CharEqualsNormalized.");
        Assert.True(PdfAnnotationPatternBuilder.IsRomanNumeralPattern("IV"),
            "Roman numeral IV must be recognized.");
        Assert.True(!PdfAnnotationPatternBuilder.IsRomanNumeralPattern("Hello"),
            "Non-Roman word must not be recognized as Roman numeral.");

        Assert.Equal("III", PdfAnnotationPatternBuilder.ExtractRomanSectionNumeral("III. Method"));
        Assert.Equal("三", PdfAnnotationPatternBuilder.RomanToChineseSectionNumeral("III"));

        const string expectedNormalized = "1.2   Introduction";
        Assert.Equal(expectedNormalized, PdfAnnotationPatternBuilder.NormalizeAnnotationSearchText("  1.2   Introduction\u00A0 "));
        Assert.Equal(expectedNormalized, PdfAnnotationTextMatcher.NormalizeAnnotationSearchText("  1.2   Introduction\u00A0 "));

        var renderedChars = new List<RenderedChar>
        {
            new() { Character = 'H', Left = 10, Right = 18, Bottom = 20, Top = 32 },
            new() { Character = 'e', Left = 18, Right = 25, Bottom = 20, Top = 32 },
            new() { Character = 'l', Left = 25, Right = 29, Bottom = 20, Top = 32 },
            new() { Character = 'l', Left = 29, Right = 33, Bottom = 20, Top = 32 },
            new() { Character = 'o', Left = 33, Right = 41, Bottom = 20, Top = 32 }
        };
        var para = new PdfParagraph { X0 = 0, Y0 = 0, X1 = 100, Y1 = 50 };
        List<RenderedChar>? matchedChars = PdfAnnotationTextMatcher.FindAnnotationCharacters(
            renderedChars,
            new ParagraphAnnotationInfo
            {
                PdfAnnotation = null!,
                Text = "Hello",
                RelCenterX = 0.25,
                RelCenterY = 0.5,
                RelWidth = 0.3
            },
            para);
        Assert.True(matchedChars is { Count: 5 }, "FindAnnotationCharacters must match all 5 characters of 'Hello'.");

        var letters = new List<PdfLetter>
        {
            new() { Value = "H", Left = 10, Right = 18, Bottom = 20, Top = 32 }
        };
        int score = PdfAnnotationTextMatcher.ScoreAnnotationParagraph(para, letters, annotCenterX: 14, annotCenterY: 26);
        Assert.True(score > 0, $"ScoreAnnotationParagraph must return a positive score for overlapping paragraph, got {score}.");
    }

    private static void TestBatchRenameUseCaseValidationAndExecution()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b4_rename_" + Guid.NewGuid().ToString("N"));
        string subDir = Path.Combine(dir, "sub");
        Directory.CreateDirectory(subDir);
        try
        {
            string fileA = Path.Combine(dir, "alpha.txt");
            string fileB = Path.Combine(dir, "beta.txt");
            string fileC = Path.Combine(subDir, "gamma.txt");
            File.WriteAllText(fileA, "a");
            File.WriteAllText(fileB, "b");
            File.WriteAllText(fileC, "c");

            List<string> shallow = BatchRenameUseCase.ResolveTargetFiles([dir], recursive: false);
            Assert.Equal(2, shallow.Count);
            List<string> deep = BatchRenameUseCase.ResolveTargetFiles([dir], recursive: true);
            Assert.Equal(3, deep.Count);

            var useCase = new BatchRenameUseCase();
            ConversionValidationResult invalid = useCase.Validate(new ConversionRequest("batch-rename", Array.Empty<string>()));
            Assert.True(!invalid.IsValid, "Empty inputs must fail Validate.");

            var options = new BatchRenameOptions(Prefix: "pre_", Suffix: "_suf");
            BatchRenamePlan plan = BatchRenameUseCase.Plan([fileA, fileB], options);
            Assert.True(plan.CanExecute && plan.ValidCount == 2, "Valid affix plan must be executable.");

            var request = new ConversionRequest(
                "batch-rename",
                [fileA, fileB],
                Options: new Dictionary<string, object> { ["options"] = options, ["plan"] = plan });
            ConversionValidationResult valid = useCase.Validate(request);
            Assert.True(valid.IsValid, "Valid batch-rename request must pass Validate.");

            ConversionPlan planned = useCase.Plan(request);
            Assert.Equal(2, planned.Outputs.Count);

            ConversionResult result = useCase.ExecuteAsync(planned, new MockPasswordInteraction(), progress: null).GetAwaiter().GetResult();
            Assert.True(result.Status == ConversionResultStatus.Succeeded, "UseCase ExecuteAsync must succeed.");
            Assert.Equal(2, result.Outputs.Count);
            Assert.True(File.Exists(Path.Combine(dir, "pre_alpha_suf.txt")), "Renamed fileA must exist.");
            Assert.True(File.Exists(Path.Combine(dir, "pre_beta_suf.txt")), "Renamed fileB must exist.");
        }
        finally
        {
            TryDeleteTestDir(dir);
        }
    }

    private static void TestSettingsPresentationControllerReadWrite()
    {
        SettingsPresentationController ctrl = SettingsPresentationController.Shared;
        bool prevQuiet = SettingsController.QuietMode;
        int prevDim = SettingsController.ImageCompressionMaxDimension;
        string prevLang = SettingsController.Language;
        string prevKey = SettingsController.TranslateAiApiKey;

        try
        {
            ctrl.EnsureFresh();
            SettingDescriptor quietDesc = ctrl.GetRequiredDescriptor(SettingsContract.QuietMode);
            ctrl.WriteBool(quietDesc, !prevQuiet);
            Assert.True(ctrl.ReadBool(quietDesc) == !prevQuiet, "ReadBool must reflect written value.");

            SettingDescriptor dpiDesc = ctrl.GetRequiredDescriptor(SettingsContract.ImageCompressionMaxDimension);
            ctrl.WriteInt(dpiDesc, 2560);
            Assert.Equal(2560, ctrl.ReadInt(dpiDesc));

            SettingDescriptor langDesc = ctrl.GetRequiredDescriptor(SettingsContract.Language);
            ctrl.WriteChoice(langDesc, "en-US");
            Assert.Equal("en-US", ctrl.ReadChoice(langDesc));

            SettingDescriptor aiKeyDesc = ctrl.GetRequiredDescriptor(SettingsContract.TranslateAiApiKey);
            ctrl.WriteText(aiKeyDesc, "test-secret");
            Assert.Equal("test-secret", ctrl.ReadText(aiKeyDesc));

            Assert.True(ctrl.IsImageCompressionDescriptor(dpiDesc) && !ctrl.IsImageCompressionDescriptor(quietDesc),
                "IsImageCompressionDescriptor must distinguish image compression settings from QuietMode.");
            _ = ctrl.IsPrimaryRendererSetting(quietDesc);
            Assert.True(ctrl.GetPdfCompressionSliderLabelKey(0).Length > 0, "Slider label key must be non-empty.");
            Assert.True(ctrl.GetOfficeEngineLabelKey("auto").Length > 0, "Office engine label key must be non-empty.");
            Assert.True(ctrl.GetDownloadsDirectory().Length > 0 && ctrl.GetDataDirectory().Length > 0,
                "Storage directories must be non-empty.");
            _ = ctrl.GetLibreOfficeState();
            _ = ctrl.GetOfficeReadiness();
            _ = ctrl.IsOfficeCommandReady("word2pdf");
            Assert.True(ctrl.GetOfficeUnavailableErrorKey().Length > 0, "Office unavailable key must be non-empty.");
        }
        finally
        {
            SettingsController.QuietMode = prevQuiet;
            SettingsController.ImageCompressionMaxDimension = prevDim;
            SettingsController.Language = prevLang;
            SettingsController.TranslateAiApiKey = prevKey;
        }
    }

    private static void TestPdfThumbnailRendererAndPrintReaders()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b4_pdf_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string pdfPath = Path.Combine(dir, "mixed_orientations.pdf");

        try
        {
            using (var doc = new PdfDocument())
            {
                PdfPage portrait = doc.AddPage();
                portrait.Width = XUnit.FromPoint(595);
                portrait.Height = XUnit.FromPoint(842);
                using (XGraphics gfx = XGraphics.FromPdfPage(portrait))
                {
                    gfx.DrawRectangle(XBrushes.Black, 50, 50, 200, 200);
                }

                PdfPage landscape = doc.AddPage();
                landscape.Width = XUnit.FromPoint(842);
                landscape.Height = XUnit.FromPoint(595);
                doc.Save(pdfPath);
            }

            Dictionary<int, (float widthPt, float heightPt)> dims = PdfPrintProcessor.ReadPageDimensions(pdfPath, [1, 2]);
            Assert.Equal(2, dims.Count);
            Assert.True(Math.Abs(dims[1].widthPt - 595f) < 1f && Math.Abs(dims[1].heightPt - 842f) < 1f,
                $"Page 1 dimensions expected ~595x842, got {dims[1].widthPt}x{dims[1].heightPt}.");
            Assert.True(Math.Abs(dims[2].widthPt - 842f) < 1f && Math.Abs(dims[2].heightPt - 595f) < 1f,
                $"Page 2 dimensions expected ~842x595, got {dims[2].widthPt}x{dims[2].heightPt}.");

            Dictionary<int, bool> orientations = PdfPrintProcessor.ReadPageOrientations(pdfPath, [1, 2]);
            Assert.True(!orientations[1] && orientations[2], "Page 1 portrait, Page 2 landscape.");

            string fontZhTw = PdfPageThumbnailRenderer.GetTextFontName("zh-TW");
            Assert.True(fontZhTw.Length > 0, "zh-TW font name must be non-empty.");
            Assert.True(PdfPageThumbnailRenderer.GetTextFontName("ja-JP").Length > 0, "ja-JP font name must be non-empty.");

            using System.Drawing.Bitmap? bmp = PdfPageThumbnailRenderer.RenderPageFromFile(pdfPath, 1, 120, fontZhTw);
            Assert.True(bmp is not null && bmp.Width > 0 && bmp.Height > 0,
                "RenderPageFromFile must render a positive-size bitmap for page 1.");
            bool hasDarkPixel = false;
            for (int y = 0; y < bmp!.Height && !hasDarkPixel; y += 2)
            {
                for (int x = 0; x < bmp.Width; x += 2)
                {
                    System.Drawing.Color px = bmp.GetPixel(x, y);
                    if (px.R < 128 && px.G < 128 && px.B < 128)
                    {
                        hasDarkPixel = true;
                        break;
                    }
                }
            }
            Assert.True(hasDarkPixel, "Rendered thumbnail bitmap must contain the drawn black rectangle, not just blank white pixels.");
            using System.Drawing.Bitmap? outOfRange = PdfPageThumbnailRenderer.RenderPageFromFile(pdfPath, 99, 120, fontZhTw);
            Assert.True(outOfRange is null, "Out-of-range page must return null.");
        }
        finally
        {
            TryDeleteTestDir(dir);
        }
    }

    private static void TryDeleteTestDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // Best-effort cleanup of temp directory.
        }
    }
}
