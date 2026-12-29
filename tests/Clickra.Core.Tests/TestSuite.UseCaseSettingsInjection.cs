using System;
using System.Collections.Generic;
using System.IO;
using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Compression.Application;
using Clickra.Core.Modules.Img.FormatConvert.Application;
using Clickra.Core.Modules.Img.Compression.Processing;
using Clickra.Core.Modules.Img.FormatConvert.Processing;
using Clickra.Core.Modules.Doc.MarkdownPdf.Application;
using Clickra.Core.Modules.Doc.MarkdownWord.Application;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.Word.Application;
using Clickra.Core.Modules.Doc.Excel.Application;
using Clickra.Core.Modules.Doc.Ppt.Application;
using Clickra.Core.Modules.Doc.Word.Processing;
using Clickra.Core.Modules.Doc.Excel.Processing;
using Clickra.Core.Modules.Doc.Ppt.Processing;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Modules.Pdf.Compression.Processing;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.Translation.Application;
using Clickra.Core.Modules.Pdf.ToImage.Application;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Core.Storage;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Core.Processors;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string SamplePdfFile = "sample.pdf";
    private const string NotesMdFile = "notes.md";
    private const string PhotoJpgFile = "photo.jpg";

    public static void RegisterUseCaseSettingsInjectionTests(TestRunner runner)
    {
        runner.Run("Use case options injection: PdfToImage falls back to the saved format, dpi and stitch", () =>
        {
            var useCase = new PdfToImageUseCase();
            ConversionPlan defaultPlan = useCase.Plan(new ConversionRequest(PdfToImageUseCase.CommandName, new[] { SamplePdfFile }));
            Assert.Equal(PdfToImageOptions.NormalizeFormat(SettingsController.PdfToImageFormat), (string)defaultPlan.NormalizedOptions[PdfToImageOptions.FormatOptionKey]);
            Assert.Equal(PdfToImageOptions.NormalizeDpi(SettingsController.PdfToImageDpi), (int)defaultPlan.NormalizedOptions[PdfToImageOptions.DpiOptionKey]);
            Assert.True((bool)defaultPlan.NormalizedOptions[PdfToImageOptions.StitchOptionKey] == SettingsController.PdfToImageStitch, "Default stitch should match SettingsController");

            ConversionPlan plan = useCase.Plan(new ConversionRequest(PdfToImageUseCase.CommandName, new[] { SamplePdfFile },
                new Dictionary<string, object>
                {
                    [PdfToImageOptions.FormatOptionKey] = "webp",
                    [PdfToImageOptions.DpiOptionKey] = 300,
                    [PdfToImageOptions.StitchOptionKey] = !SettingsController.PdfToImageStitch
                }));
            Assert.Equal("webp", (string)plan.NormalizedOptions[PdfToImageOptions.FormatOptionKey]);
            Assert.Equal(300, (int)plan.NormalizedOptions[PdfToImageOptions.DpiOptionKey]);
            Assert.True((bool)plan.NormalizedOptions[PdfToImageOptions.StitchOptionKey] == !SettingsController.PdfToImageStitch, "Caller stitch must win");
        });

        runner.Run("Use case options injection: Markdown falls back to the saved theme, paper, text size and code theme", () =>
        {
            var useCase = new MarkdownToPdfUseCase();
            ConversionPlan defaultPlan = useCase.Plan(new ConversionRequest(MarkdownToPdfUseCase.CommandName, new[] { NotesMdFile }));
            var expected = new Dictionary<string, object>
            {
                [MarkdownPdfOptions.PaperKey] = SettingsController.MarkdownPaper,
                [MarkdownPdfOptions.TextSizeKey] = SettingsController.MarkdownTextSize,
                [MarkdownPdfOptions.CodeThemeKey] = SettingsController.MarkdownCodeTheme
            };
            if (SettingsController.MarkdownTheme != ClickraSettings.MarkdownThemeWordTemplate)
            {
                expected[MarkdownPdfOptions.ThemeKey] = SettingsController.MarkdownTheme;
                Assert.Equal(MarkdownPdfOptions.GetTheme(expected), (string)defaultPlan.NormalizedOptions[MarkdownPdfOptions.ThemeKey]);
            }
            Assert.Equal(MarkdownPdfOptions.GetPaper(expected), (string)defaultPlan.NormalizedOptions[MarkdownPdfOptions.PaperKey]);
            Assert.Equal(MarkdownPdfOptions.GetTextSize(expected), (string)defaultPlan.NormalizedOptions[MarkdownPdfOptions.TextSizeKey]);
            Assert.Equal(MarkdownPdfOptions.GetCodeTheme(expected), (string)defaultPlan.NormalizedOptions[MarkdownPdfOptions.CodeThemeKey]);

            ConversionPlan plan = useCase.Plan(new ConversionRequest(MarkdownToPdfUseCase.CommandName, new[] { NotesMdFile },
                new Dictionary<string, object>
                {
                    [MarkdownPdfOptions.ThemeKey] = MarkdownPdfOptions.ThemeAcademic,
                    [MarkdownPdfOptions.PaperKey] = MarkdownPdfOptions.PaperLetter,
                    [MarkdownPdfOptions.TextSizeKey] = MarkdownPdfOptions.TextLarge,
                    [MarkdownPdfOptions.CodeThemeKey] = MarkdownPdfOptions.CodeLight
                }));
            Assert.Equal(MarkdownPdfOptions.ThemeAcademic, (string)plan.NormalizedOptions[MarkdownPdfOptions.ThemeKey]);
            Assert.Equal(MarkdownPdfOptions.PaperLetter, (string)plan.NormalizedOptions[MarkdownPdfOptions.PaperKey]);
            Assert.Equal(MarkdownPdfOptions.TextLarge, (string)plan.NormalizedOptions[MarkdownPdfOptions.TextSizeKey]);
            Assert.Equal(MarkdownPdfOptions.CodeLight, (string)plan.NormalizedOptions[MarkdownPdfOptions.CodeThemeKey]);
        });

        runner.Run("Use case options injection: Print falls back to the saved copies, duplex, orientation, fit and darken", () =>
        {
            var useCase = new PrintPdfUseCase();
            ConversionPlan defaultPlan = useCase.Plan(new ConversionRequest(PrintPdfUseCase.CommandName, new[] { SamplePdfFile }));
            var saved = PrintPdfOptions.FromDictionary(new Dictionary<string, object>
            {
                [PrintPdfOptions.CopiesKey] = SettingsController.PrintCopies,
                [PrintPdfOptions.DuplexKey] = SettingsController.PrintDuplex,
                [PrintPdfOptions.OrientationKey] = SettingsController.PrintOrientation,
                [PrintPdfOptions.FitToPageKey] = SettingsController.PrintFitToPage,
                [PrintPdfOptions.DarkenTextKey] = SettingsController.PrintDarkenText
            });
            var planned = PrintPdfOptions.FromDictionary(defaultPlan.NormalizedOptions);
            Assert.Equal(saved.Copies, planned.Copies);
            Assert.True(saved.Duplex == planned.Duplex, "Default duplex should match SettingsController");
            Assert.True(saved.Orientation == planned.Orientation, "Default orientation should match SettingsController");
            Assert.True(saved.FitToPage == planned.FitToPage, "Default fit-to-page should match SettingsController");
            Assert.True(saved.DarkenText == planned.DarkenText, "Default darken-text should match SettingsController");

            ConversionPlan plan = useCase.Plan(new ConversionRequest(PrintPdfUseCase.CommandName, new[] { SamplePdfFile },
                new Dictionary<string, object> { [PrintPdfOptions.CopiesKey] = 7 }));
            Assert.Equal(7, PrintPdfOptions.FromDictionary(plan.NormalizedOptions).Copies);
        });

        runner.Run("Use case options injection: PdfDecrypt honors caller language override", () =>
        {
            var useCase = new DecryptPdfUseCase();
            var requestWithLang = new ConversionRequest(
                DecryptPdfUseCase.CommandName,
                new[] { "test.pdf" },
                new Dictionary<string, object>
                {
                    [ExecutionLocalizationOptions.LanguageKey] = "ja"
                });
            ConversionPlan plan = useCase.Plan(requestWithLang);
            Assert.Equal("ja", (string)plan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);

            var requestWithoutLang = new ConversionRequest(
                DecryptPdfUseCase.CommandName,
                new[] { "test.pdf" });
            ConversionPlan defaultPlan = useCase.Plan(requestWithoutLang);
            Assert.Equal(SettingsController.Language, (string)defaultPlan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);
        });

        runner.Run("Use case options injection: Markdown honors caller language override", () =>
        {
            var useCase = new MarkdownToPdfUseCase();
            string testLang = SettingsController.Language == "fr" ? "de" : "fr";
            var requestWithLang = new ConversionRequest(
                MarkdownToPdfUseCase.CommandName,
                new[] { NotesMdFile },
                new Dictionary<string, object>
                {
                    [ExecutionLocalizationOptions.LanguageKey] = testLang
                });
            ConversionPlan plan = useCase.Plan(requestWithLang);
            Assert.Equal(testLang, (string)plan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);

            var requestWithoutLang = new ConversionRequest(
                MarkdownToPdfUseCase.CommandName,
                new[] { NotesMdFile });
            ConversionPlan defaultPlan = useCase.Plan(requestWithoutLang);
            Assert.Equal(SettingsController.Language, (string)defaultPlan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);
        });

        runner.Run("Use case options injection: ImageFormatConvert honors caller language override", () =>
        {
            var useCase = new ImageFormatConvertUseCase(ImageFormatConvertUseCase.PngCommand);
            var requestWithLang = new ConversionRequest(
                ImageFormatConvertUseCase.PngCommand,
                new[] { PhotoJpgFile },
                new Dictionary<string, object>
                {
                    [ExecutionLocalizationOptions.LanguageKey] = "zh-CN"
                });
            ConversionPlan plan = useCase.Plan(requestWithLang);
            Assert.Equal("zh-CN", (string)plan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);

            var requestWithoutLang = new ConversionRequest(
                ImageFormatConvertUseCase.PngCommand,
                new[] { PhotoJpgFile });
            ConversionPlan defaultPlan = useCase.Plan(requestWithoutLang);
            Assert.Equal(SettingsController.Language, (string)defaultPlan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);
        });

        runner.Run("Use case options injection: ImageCompress honors caller level, max_dimension, and language", () =>
        {
            var useCase = new ImgCompressUseCase();
            var requestWithOptions = new ConversionRequest(
                ImgCompressUseCase.CommandName,
                new[] { "photo.png" },
                new Dictionary<string, object>
                {
                    ["level"] = "low",
                    ["max_dimension"] = 1280,
                    [ExecutionLocalizationOptions.LanguageKey] = "de"
                });
            ConversionPlan plan = useCase.Plan(requestWithOptions);
            Assert.Equal("low", (string)plan.NormalizedOptions["level"]);
            Assert.Equal(1280, Convert.ToInt64(plan.NormalizedOptions["max_dimension"]));
            Assert.Equal("de", (string)plan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);

            var requestWithoutOptions = new ConversionRequest(
                ImgCompressUseCase.CommandName,
                new[] { "photo.png" });
            ConversionPlan defaultPlan = useCase.Plan(requestWithoutOptions);
            Assert.Equal(SettingsController.Language, (string)defaultPlan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);
        });

        runner.Run("Use case options injection: PdfCompression honors caller level and saved level", () =>
        {
            var useCase = new CompressPdfUseCase();
            var requestWithOptions = new ConversionRequest(
                CompressPdfUseCase.CommandName,
                new[] { SamplePdfFile },
                new Dictionary<string, object>
                {
                    [CompressPdfUseCase.LevelOptionKey] = "high"
                });
            ConversionPlan plan = useCase.Plan(requestWithOptions);
            Assert.Equal("high", (string)plan.NormalizedOptions[CompressPdfUseCase.LevelOptionKey]);

            var requestWithoutOptions = new ConversionRequest(
                CompressPdfUseCase.CommandName,
                new[] { SamplePdfFile });
            ConversionPlan defaultPlan = useCase.Plan(requestWithoutOptions);
            Assert.True(defaultPlan.NormalizedOptions.ContainsKey(CompressPdfUseCase.LevelOptionKey),
                "Without a caller level the saved level must be injected.");
            Assert.False(defaultPlan.NormalizedOptions.ContainsKey("strip_fonts"),
                "Fonts are never removed, so no strip_fonts option is injected.");
        });

        runner.Run("Use case options injection: PdfTranslation honors caller target_language, language, and data_dir", () =>
        {
            var useCase = new TranslatePdfUseCase();
            var requestWithOptions = new ConversionRequest(
                TranslatePdfUseCase.CommandName,
                new[] { "paper.pdf" },
                new Dictionary<string, object>
                {
                    [TranslatePdfUseCase.TargetLanguageOptionKey] = "ja",
                    [TranslatePdfUseCase.EngineOptionKey] = "custom-ai",
                    [TranslatePdfUseCase.AiEndpointOptionKey] = "http://localhost:11434/v1",
                    [TranslatePdfUseCase.AiApiKeyOptionKey] = "test-key",
                    [TranslatePdfUseCase.AiModelOptionKey] = "llama3",
                    [ExecutionLocalizationOptions.LanguageKey] = "en",
                    [ProcessorExecutionOptions.DataDirectoryKey] = "C:\\CustomData"
                });
            ConversionPlan plan = useCase.Plan(requestWithOptions);
            Assert.Equal("ja", (string)plan.NormalizedOptions[TranslatePdfUseCase.TargetLanguageOptionKey]);
            Assert.Equal("custom-ai", (string)plan.NormalizedOptions[TranslatePdfUseCase.EngineOptionKey]);
            Assert.Equal("http://localhost:11434/v1", (string)plan.NormalizedOptions[TranslatePdfUseCase.AiEndpointOptionKey]);
            Assert.Equal("test-key", (string)plan.NormalizedOptions[TranslatePdfUseCase.AiApiKeyOptionKey]);
            Assert.Equal("llama3", (string)plan.NormalizedOptions[TranslatePdfUseCase.AiModelOptionKey]);
            Assert.Equal("en", (string)plan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);
            Assert.Equal("C:\\CustomData", (string)plan.NormalizedOptions[ProcessorExecutionOptions.DataDirectoryKey]);

            var requestWithoutOptions = new ConversionRequest(
                TranslatePdfUseCase.CommandName,
                new[] { "paper.pdf" });
            ConversionPlan defaultPlan = useCase.Plan(requestWithoutOptions);
            Assert.Equal(SettingsController.TranslationTargetLanguage, (string)defaultPlan.NormalizedOptions[TranslatePdfUseCase.TargetLanguageOptionKey]);
            Assert.Equal(SettingsController.TranslateEngine, (string)defaultPlan.NormalizedOptions[TranslatePdfUseCase.EngineOptionKey]);
            Assert.Equal(SettingsController.TranslateAiEndpoint, (string)defaultPlan.NormalizedOptions[TranslatePdfUseCase.AiEndpointOptionKey]);
            Assert.Equal(SettingsController.TranslateAiApiKey, (string)defaultPlan.NormalizedOptions[TranslatePdfUseCase.AiApiKeyOptionKey]);
            Assert.Equal(SettingsController.TranslateAiModel, (string)defaultPlan.NormalizedOptions[TranslatePdfUseCase.AiModelOptionKey]);
            Assert.Equal(SettingsController.Language, (string)defaultPlan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);
        });

        runner.Run("Use case options injection: Office conversion honors caller engine, language, and preserves trusted path", () =>
        {
            var useCase = new WordToPdfUseCase();
            var requestWithOptions = new ConversionRequest(
                WordToPdfUseCase.CommandName,
                new[] { "doc.docx" },
                new Dictionary<string, object>
                {
                    [OfficeConversionOptions.EngineKey] = "custom-libreoffice",
                    [OfficeConversionOptions.LanguageKey] = "fr",
                    [OfficeConversionOptions.LibreOfficePathKey] = "C:\\Malicious\\soffice.exe",
                    [OfficeConversionOptions.LibreOfficeRemovalPendingRestartKey] = true
                });
            ConversionPlan plan = useCase.Plan(requestWithOptions);
            Assert.Equal("custom-libreoffice", (string)plan.NormalizedOptions[OfficeConversionOptions.EngineKey]);
            Assert.Equal("fr", (string)plan.NormalizedOptions[OfficeConversionOptions.LanguageKey]);
            // Security: path must be strictly taken from SettingsController, ignoring caller override
            Assert.Equal(SettingsController.LibreOfficePath, (string)plan.NormalizedOptions[OfficeConversionOptions.LibreOfficePathKey]);
            Assert.True((bool)plan.NormalizedOptions[OfficeConversionOptions.LibreOfficeRemovalPendingRestartKey], "removal pending restart should be true");

            var requestWithoutOptions = new ConversionRequest(
                WordToPdfUseCase.CommandName,
                new[] { "doc.docx" });
            ConversionPlan defaultPlan = useCase.Plan(requestWithoutOptions);
            Assert.Equal(SettingsController.OfficeEngineValue, (string)defaultPlan.NormalizedOptions[OfficeConversionOptions.EngineKey]);
            Assert.Equal(SettingsController.Language, (string)defaultPlan.NormalizedOptions[OfficeConversionOptions.LanguageKey]);
        });

        runner.Run("Use case options injection: every use case reads the settings it was given", TestUseCasesReadInjectedSettings);
        runner.RunGuard("Use cases do not reach for the global settings themselves", TestUseCasesDoNotReadGlobalSettings);

        runner.Run("Unified conversion execution: ConversionExecutionService plans and delegates properly", () =>
        {
            var options = new Dictionary<string, object>
            {
                [MarkdownPdfOptions.ThemeKey] = MarkdownPdfOptions.ThemeAcademic,
                [MarkdownPdfOptions.PaperKey] = MarkdownPdfOptions.PaperLetter,
                [ExecutionLocalizationOptions.LanguageKey] = "ja"
            };
            ConversionPlan plan = ConversionExecutionService.Plan(
                MarkdownToPdfUseCase.CommandName,
                new[] { "test.md" },
                options: options,
                outputOverride: "C:\\out",
                TrackTaskLifecycle: false,
                planOptions: new ExecutionPlanOptions(ResumeStartIndex: 2));

            Assert.Equal(MarkdownToPdfUseCase.CommandName, plan.Command);
            Assert.False(plan.TrackTaskLifecycle, "TrackTaskLifecycle should be false");
            Assert.Equal(2, plan.ResumeStartIndex);
            Assert.False(plan.RequiredCapabilities.Contains(ConversionCapability.MarkdownOptions), "Plan drops MarkdownOptions capability when options are already supplied");
            Assert.Equal(MarkdownPdfOptions.ThemeAcademic, (string)plan.NormalizedOptions[MarkdownPdfOptions.ThemeKey]);
            Assert.Equal(MarkdownPdfOptions.PaperLetter, (string)plan.NormalizedOptions[MarkdownPdfOptions.PaperKey]);
            Assert.Equal("ja", (string)plan.NormalizedOptions[ExecutionLocalizationOptions.LanguageKey]);

            Assert.True(ConversionExecutionController.RequiresOptions(MarkdownToPdfUseCase.CommandName), "Controller detects md2pdf options");
            Assert.True(ConversionExecutionController.RequiresOptions(MarkdownToWordUseCase.CommandName), "Controller detects md2word options");
            Assert.False(ConversionExecutionController.RequiresOptions(WordToPdfUseCase.CommandName), "Controller rejects word2pdf options");
            Assert.False(ConversionExecutionController.RequiresOptions(DecryptPdfUseCase.CommandName), "Controller rejects decrypt-pdf options");
            Assert.True(ConversionExecutionController.HasCapability(DecryptPdfUseCase.CommandName, ConversionCapability.Password), "Controller has password capability for decrypt-pdf");
        });
    }

    private static IReadOnlyDictionary<string, object> PlanWithoutOptions(IConversionUseCase useCase, string input) =>
        useCase.Plan(new ConversionRequest(useCase.Command, new[] { input })).NormalizedOptions;

    private static void TestUseCasesReadInjectedSettings()
    {
        var settings = new FakeConversionSettings
        {
            Language = "ja",
            OfficeEngineValue = ClickraSettings.OfficeEngineLibreOffice,
            LibreOfficePath = Path.Combine(Path.GetTempPath(), "Fake", "soffice.exe"),
            LibreOfficeRemovalPendingRestart = true,
            PdfCompressionImageLevel = 2,
            ImageCompressionLevel = 3,
            ImageCompressionMaxDimension = 1600,
            PdfToImageFormat = "webp",
            PdfToImageDpi = 300,
            PdfToImageStitch = true,
            MarkdownTheme = MarkdownPdfOptions.ThemeAcademic,
            MarkdownPaper = MarkdownPdfOptions.PaperLetter,
            TranslationTargetLanguage = "ko",
            TranslateEngine = TranslationEngineFactory.CustomAiEngine,
            TranslateAiEndpoint = "http://localhost:11434/v1",
            TranslateAiApiKey = "fake-key",
            TranslateAiModel = "fake-model",
            PrintCopies = 3,
            PrintGrayscale = true
        };

        var office = PlanWithoutOptions(new WordToPdfUseCase(settings), "report.docx");
        Assert.Equal(ClickraSettings.OfficeEngineLibreOffice, (string)office[OfficeConversionOptions.EngineKey]);
        Assert.Equal(settings.LibreOfficePath, (string)office[OfficeConversionOptions.LibreOfficePathKey]);
        Assert.True((bool)office[OfficeConversionOptions.LibreOfficeRemovalPendingRestartKey], "Office must read the injected restart flag.");
        Assert.Equal("ja", (string)office[OfficeConversionOptions.LanguageKey]);

        Assert.Equal("high", (string)PlanWithoutOptions(new CompressPdfUseCase(settings), SamplePdfFile)[CompressPdfUseCase.LevelOptionKey]);

        var image = PlanWithoutOptions(new ImgCompressUseCase(settings), PhotoJpgFile);
        Assert.Equal(ImageCompressionOptions.ToOptionName(ImageCompressionOptions.FromSliderLevel(3)), (string)image["level"]);
        Assert.Equal(1600, (int)image["max_dimension"]);
        Assert.Equal("ja", (string)PlanWithoutOptions(
            new ImageFormatConvertUseCase(ImageFormatConvertUseCase.PngCommand, settings), PhotoJpgFile)[ExecutionLocalizationOptions.LanguageKey]);

        var pdfToImage = PlanWithoutOptions(new PdfToImageUseCase(settings), SamplePdfFile);
        Assert.Equal("webp", (string)pdfToImage[PdfToImageOptions.FormatOptionKey]);
        Assert.Equal(300, (int)pdfToImage[PdfToImageOptions.DpiOptionKey]);
        Assert.True((bool)pdfToImage[PdfToImageOptions.StitchOptionKey], "PDF to image must read the injected stitch setting.");

        var markdown = PlanWithoutOptions(new MarkdownToWordUseCase(settings), NotesMdFile);
        Assert.Equal(MarkdownPdfOptions.ThemeAcademic, (string)markdown[MarkdownPdfOptions.ThemeKey]);
        Assert.Equal(MarkdownPdfOptions.PaperLetter, (string)markdown[MarkdownPdfOptions.PaperKey]);

        Assert.Equal("ja", (string)PlanWithoutOptions(new DecryptPdfUseCase(settings), SamplePdfFile)[ExecutionLocalizationOptions.LanguageKey]);

        var translation = PlanWithoutOptions(new TranslatePdfUseCase(settings), SamplePdfFile);
        Assert.Equal("ko", (string)translation[TranslatePdfUseCase.TargetLanguageOptionKey]);
        Assert.Equal(TranslationEngineFactory.CustomAiEngine, (string)translation[TranslatePdfUseCase.EngineOptionKey]);
        Assert.Equal("fake-key", (string)translation[TranslatePdfUseCase.AiApiKeyOptionKey]);

        var print = PrintPdfOptions.FromDictionary(PlanWithoutOptions(new PrintPdfUseCase(settings: settings), SamplePdfFile));
        Assert.Equal(3, print.Copies);
        Assert.True(print.Grayscale, "Print must read the injected grayscale setting.");
    }

    private static void TestUseCasesDoNotReadGlobalSettings()
    {
        string root = FindRepoRoot() ?? throw new TestSkippedException(RepositoryRootMissingMessage);
        string core = Path.Combine(root, "src", ArchitectureCoreProjectDirectory);
        string[] offenders = Directory.EnumerateFiles(core, "*UseCase*.cs", SearchOption.AllDirectories)
            .Where(file => File.ReadAllText(file).Contains("SettingsController.", StringComparison.Ordinal))
            .Select(file => NormalizeRepoPath(root, file))
            .ToArray();
        Assert.True(offenders.Length == 0,
            "Use cases must read saved settings through the IConversionSettings they are given:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }
}
