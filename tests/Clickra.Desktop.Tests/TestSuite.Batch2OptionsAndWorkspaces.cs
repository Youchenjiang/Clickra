using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Threading;
using Clickra.Core.Application;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.File.BatchRename.Application;
using Clickra.Core.Modules.File.BatchRename.Domain;
using Clickra.Core.Modules.Img.Compression.Application;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Core.Modules.Pdf.ToImage.Application;
using Clickra.Core.Modules.Pdf.Translation.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterBatch2OptionsAndWorkspacesTests(TestRunner runner)
    {
        runner.Run("Batch 2 options: ActionOptionsViewModel builds execution options for all commands", TestActionOptionsBuildsEveryCommand);
        runner.Run("Batch 2 options: ActionOptionsViewModel print preserves printer selection after discovery", TestActionOptionsPrintDiscoveryAndOptions);
        runner.Run("Batch 2 workspace: RenameWorkspaceViewModel covers rules, conflicts, and options", TestRenameWorkspaceRulesAndConflicts);
        runner.Run("Batch 2 workspace: SplitWorkspaceViewModel covers modes, cuts, and ZoomPreviewViewModel", TestSplitWorkspaceModesAndZoomPreview);
        runner.Run("Batch 2 workspace: TemplateCardViewModel covers themes and Word template states", TestTemplateCardViewModelStates);
    }

    private static void TestActionOptionsBuildsEveryCommand()
    {
        string prevEngine = SettingsController.TranslateEngine;
        string prevEndpoint = SettingsController.TranslateAiEndpoint;
        string prevModel = SettingsController.TranslateAiModel;
        string prevKey = SettingsController.TranslateAiApiKey;
        string prevMdTheme = SettingsController.MarkdownTheme;
        string prevMdPaper = SettingsController.MarkdownPaper;
        string prevMdText = SettingsController.MarkdownTextSize;
        string prevMdCode = SettingsController.MarkdownCodeTheme;
        string prevMdTplPath = SettingsController.MarkdownTemplatePath;

        try
        {
            var options = new ActionOptionsViewModel();

            // 1. compress-pdf
            options.Reset(CompressPdfCommand);
            options.PdfLevel = 2;
            Dictionary<string, object> compressBuilt = options.Build();
            Assert.Equal("high", compressBuilt[CompressPdfUseCase.LevelOptionKey]?.ToString());

            // 2. img-compress
            options.Reset("img-compress");
            options.ImageLevel = 0;
            options.ImageMaxDimIndex = 1;
            Dictionary<string, object> imgCompressBuilt = options.Build();
            ImageCompressionLevel expectedImgLevel = ImageCompressionOptions.FromSliderLevel(0);
            Assert.Equal(ImageCompressionOptions.ToOptionName(expectedImgLevel), imgCompressBuilt["level"]?.ToString());
            Assert.Equal(ImageCompressionOptions.GetQuality(expectedImgLevel), Convert.ToInt32(imgCompressBuilt["quality"]));
            Assert.Equal(ActionOptionsViewModel.MaxDimValues[1], Convert.ToInt32(imgCompressBuilt["max_dimension"]));

            // 3. pdf2img
            options.Reset(PdfToImageCommand);
            options.PdfImageFormatIndex = 1; // JPG
            options.PdfImageDpiIndex = 2; // 150
            options.PdfImagePages = "1-2";
            options.PdfImageStitch = true;
            Dictionary<string, object> pdf2imgBuilt = options.Build();
            Assert.Equal("jpg", pdf2imgBuilt[PdfToImageOptions.FormatOptionKey]?.ToString());
            Assert.Equal(150, Convert.ToInt32(pdf2imgBuilt[PdfToImageOptions.DpiOptionKey]));
            Assert.Equal("1-2", pdf2imgBuilt[PdfToImageOptions.PagesOptionKey]?.ToString());
            Assert.Equal(true, pdf2imgBuilt[PdfToImageOptions.StitchOptionKey]);

            // 4. translate-pdf (standard + custom AI)
            options.Reset("translate-pdf");
            options.TranslateLanguageIndex = 0;
            options.TranslateEngineIndex = 1; // custom AI
            options.EditAi();
            Assert.True(options.ShowAiFields && !options.IsReady && options.BlockingText.Length > 0,
                "Incomplete custom AI must block start.");
            options.AiEndpoint = "https://example.invalid/v1";
            options.AiModel = "test-model";
            options.AiApiKey = "test-key";
            options.RememberAi = false;
            Assert.True(options.IsReady, "Complete custom AI must be ready.");
            Dictionary<string, object> translateBuilt = options.Build();
            Assert.Equal("https://example.invalid/v1", translateBuilt[TranslatePdfUseCase.AiEndpointOptionKey]?.ToString());
            Assert.Equal("test-model", translateBuilt[TranslatePdfUseCase.AiModelOptionKey]?.ToString());

            // 5. decrypt-pdf
            options.Reset("decrypt-pdf");
            options.DecryptNeedsPassword = true;
            Assert.True(!options.IsReady && options.BlockingText.Length > 0, "Empty decrypt password must block.");
            options.Password = "secret";
            Assert.True(options.IsReady, "Provided decrypt password must unblock.");
            Assert.Equal("secret", options.Build()["password"]?.ToString());

            // 6. img-to-* format card (both allowed and disallowed formats)
            options.Reset("img-to-png");
            options.SetAllowedImageFormats(cmd => cmd is "img-to-jpg" or "img-to-webp");
            Assert.True(!options.ImageFormatAllowed[0] && options.ImageFormatAllowed[1] && options.ImageFormatAllowed[2] &&
                        !options.ImageFormatAllowed[3] && !options.ImageFormatAllowed[4],
                "Incompatible image formats (PNG, GIF, HEIC) must be marked disallowed while JPG and WebP remain allowed.");
            options.SetImageFormatFromCommand("img-to-webp");
            Assert.Equal("img-to-webp", options.ResolveCommand("img-to-png"));

            // Platform capability override for non-Windows image format restrictions (GIF/HEIC disabled)
            options.SetImageFormatFromCommand("img-to-gif");
            options.SetAllowedImageFormats(_ => true, DesktopPlatform.Linux);
            Assert.True(options.HasPlatformDisabledImageFormats && options.ImageFormatIndex == -1
                        && !options.ImageFormatAllowed[3] && !options.ImageFormatAllowed[4]
                        && options.ImageFormatDisabledReasons[3].Length > 0
                        && options.PlatformDisabledImageFormatsText.Length > 0,
                "Non-Windows must disable GIF and HEIC with reasons and clear selected GIF index.");
            options.SetAllowedImageFormats(_ => true, DesktopPlatform.Windows);
            Assert.True(!options.HasPlatformDisabledImageFormats && options.ImageFormatAllowed[3] && options.ImageFormatAllowed[4],
                "Windows must allow all output image formats.");

            // ConvertViewModel context-menu intro properties
            Assert.True(ConvertViewModel.IsContextMenuSupported
                        && ConvertViewModel.MenuIntroEntryText.Length > 0
                        && ConvertViewModel.MenuIntroLinkText.Length > 0
                        && ConvertViewModel.MenuIntroTitleText.Length > 0
                        && ConvertViewModel.MenuIntroBodyText.Length > 0
                        && ConvertViewModel.MenuIntroPropertiesText.Length > 0,
                "ConvertViewModel context-menu intro properties must all resolve non-empty.");

            // 7. md2pdf & SaveDefault
            options.Reset("md2pdf");
            options.MarkdownThemeIndex = 1;
            options.MarkdownPaperIndex = 1;
            options.MarkdownTextSizeIndex = 2;
            options.MarkdownCodeIndex = 1;
            Dictionary<string, object> mdBuilt = options.Build();
            Assert.Equal(MarkdownPdfOptions.ThemeMinimal, mdBuilt[MarkdownPdfOptions.ThemeKey]?.ToString());
            Assert.Equal(MarkdownPdfOptions.PaperLetter, mdBuilt[MarkdownPdfOptions.PaperKey]?.ToString());
            Assert.Equal(MarkdownPdfOptions.TextLarge, mdBuilt[MarkdownPdfOptions.TextSizeKey]?.ToString());
            Assert.Equal(MarkdownPdfOptions.CodeLight, mdBuilt[MarkdownPdfOptions.CodeThemeKey]?.ToString());
            options.SaveDefault();
            Assert.True(options.ShowSavedNote || options.JustSavedDefault, "SaveDefault must mark default saved.");
        }
        finally
        {
            SettingsController.TranslateEngine = prevEngine;
            SettingsController.TranslateAiEndpoint = prevEndpoint;
            SettingsController.TranslateAiModel = prevModel;
            SettingsController.TranslateAiApiKey = prevKey;
            SettingsController.MarkdownTheme = prevMdTheme;
            SettingsController.MarkdownPaper = prevMdPaper;
            SettingsController.MarkdownTextSize = prevMdText;
            SettingsController.MarkdownCodeTheme = prevMdCode;
            SettingsController.MarkdownTemplatePath = prevMdTplPath;
        }
    }

    private static void TestActionOptionsPrintDiscoveryAndOptions()
    {
        string prevPrinter = SettingsController.PrintPrinter;
        string prevPaper = SettingsController.PrintPaper;
        try
        {
            RunOnUiThread(async ct =>
            {
                var options = new ActionOptionsViewModel();
                options.Reset("print-pdf");

                await WaitUntilAsync(() => !options.IsLoadingPrinters, ct);

                if (options.HasPrinters)
                {
                    Assert.True(options.PrinterIndex >= 0 && options.IsReady,
                        "When printers exist, PrinterIndex must remain selected (>= 0) after discovery.");
                    string selectedPrinter = options.Printers[options.PrinterIndex];
                    SettingsController.PrintPrinter = selectedPrinter;

                    // Re-reset after printer list is cached to verify saved printer selection is preserved.
                    var reloaded = new ActionOptionsViewModel();
                    reloaded.Reset("print-pdf");
                    await WaitUntilAsync(() => !reloaded.IsLoadingPrinters, ct);
                    Assert.True(reloaded.PrinterIndex >= 0, "Reloaded PrinterIndex must stay valid.");
                    Assert.Equal(selectedPrinter, reloaded.Printers[reloaded.PrinterIndex]);

                    reloaded.Copies = 2;
                    reloaded.PrintPages = "1";
                    reloaded.Collate = false;
                    reloaded.DarkenText = true;
                    Dictionary<string, object> built = reloaded.Build();
                    Assert.Equal(selectedPrinter, built[PrintPdfOptions.PrinterNameKey]?.ToString());
                    Assert.Equal(2, Convert.ToInt32(built[PrintPdfOptions.CopiesKey]));
                    Assert.Equal("1", built[PrintPdfOptions.PageRangeKey]?.ToString());
                    Assert.Equal(false, built[PrintPdfOptions.CollateKey]);
                    Assert.Equal(true, built[PrintPdfOptions.DarkenTextKey]);
                }
                else
                {
                    Assert.True(!options.IsReady && options.BlockingText.Length > 0,
                        "Without printers, print-pdf must block start with message.");
                }
            });
        }
        finally
        {
            SettingsController.PrintPrinter = prevPrinter;
            SettingsController.PrintPaper = prevPaper;
        }
    }

    private static void TestRenameWorkspaceRulesAndConflicts()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b2_rename_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string fileA = Path.Combine(dir, "Report_Alpha.pdf");
            string fileB = Path.Combine(dir, "Report_Beta.pdf");
            File.WriteAllText(fileA, "a");
            File.WriteAllText(fileB, "b");

            var rename = new RenameWorkspaceViewModel();
            rename.SetFiles([fileA, fileB]);
            Assert.True(!rename.CanRename && rename.ChangeCount == 0, "Default state has no changes.");

            rename.UseReplace = true;
            rename.FindText = "Report";
            rename.ReplaceWith = "Doc";
            rename.UseAffix = true;
            rename.Prefix = "01_";
            rename.Suffix = "_v2";
            rename.UseNumbering = true;
            rename.StartNumber = "10";
            rename.ExtensionIndex = 3;
            rename.CustomExtension = "txt";

            Assert.True(rename.IsCustomExtension && rename.CanRename && !rename.HasProblems,
                "Valid rename rules must produce changes with zero conflicts.");
            Assert.Equal(2, rename.ChangeCount);
            Dictionary<string, object> execOpts = rename.BuildExecutionOptions();
            var plan = (BatchRenamePlan)execOpts["plan"];
            Assert.Equal(2, plan.ValidCount);
            Assert.Equal("01_Doc_Alpha_v2_10.txt", plan.Items[0].NewName);
            Assert.Equal("01_Doc_Beta_v2_11.txt", plan.Items[1].NewName);

            // Conflict scenario: mapping both files to identical name must block execution
            var conflict = new RenameWorkspaceViewModel();
            conflict.SetFiles([fileA, fileB]);
            conflict.UseReplace = true;
            conflict.UseRegex = true;
            conflict.FindText = ".*";
            conflict.ReplaceWith = "SameName";
            Assert.True(conflict.HasProblems && conflict.ProblemCount > 0 && !conflict.CanRename,
                "Conflicting target filenames must set HasProblems and block CanRename.");
        }
        finally
        {
            TryDeleteDir(dir);
        }
    }

    private static void TestSplitWorkspaceModesAndZoomPreview()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b2_split_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, "multi.pdf"), pages: 3);

        try
        {
            RunOnUiThread(async ct =>
            {
                var split = new SplitWorkspaceViewModel();
                try
                {
                    split.SetFiles([pdfPath]);
                    await WaitUntilAsync(() => split.TotalPages == 3 && split.Pages.Count == 3 && split.Pages.All(page => page.HasThumbnail), ct);

                    // Mode 0: Custom cuts
                    split.Mode = 0;
                    Assert.True(!split.IsReady && split.BlockingText.Length > 0, "Custom mode without cuts must block.");
                    split.Pages[0].ToggleCut();
                    Assert.True(split.IsReady && split.PartCount == 2, "Adding 1 cut on 3 pages must yield 2 parts.");
                    Dictionary<string, object> customOpts = split.BuildOptions();
                    Assert.Equal(
                        PdfSplitSpecBuilder.BuildSegmentSpec(0, split.PagesPerPart, 3, [(1, 1), (2, 3)]),
                        customOpts[SplitPdfUseCase.PagesOptionKey]?.ToString());

                    // Mode 2: Fixed pages per part
                    split.Mode = 2;
                    split.PagesPerPart = 2;
                    Assert.True(split.IsFixed && split.IsReady && split.PartCount == 2,
                        "Fixed mode (2 pages/part on 3 pages) must yield 2 parts.");
                    Dictionary<string, object> fixedOpts = split.BuildOptions();
                    Assert.Equal(
                        PdfSplitSpecBuilder.BuildSegmentSpec(2, 2, 3, [(1, 2), (3, 3)]),
                        fixedOpts[SplitPdfUseCase.PagesOptionKey]?.ToString());

                    // ZoomPreviewViewModel navigation and zoom controls
                    split.Pages[0].OpenPreview();
                    Assert.True(split.IsPreviewOpen, "OpenPreview must open ZoomPreviewViewModel.");
                    ZoomPreviewViewModel zoom = split.Zoom;
                    string title1 = zoom.Title;
                    split.ZoomInPreview();
                    split.ZoomOutPreview();
                    split.TogglePreviewFit();
                    zoom.Next();
                    Assert.True(!string.Equals(title1, zoom.Title, StringComparison.Ordinal), "Zoom Next must advance page.");
                    zoom.Previous();
                    Assert.Equal(title1, zoom.Title);
                    zoom.Close();
                    Assert.True(!split.IsPreviewOpen, "Zoom Close must close SplitWorkspaceViewModel preview.");
                }
                finally
                {
                    split.DisposeThumbnails();
                    Dispatcher.UIThread.RunJobs();
                }
            });
        }
        finally
        {
            TryDeleteDir(dir);
        }
    }

    private static void TestTemplateCardViewModelStates()
    {
        var themeCard = new TemplateCardViewModel("Minimal", MarkdownPdfOptions.ThemeMinimal);
        Assert.True(!themeCard.IsWord && themeCard.ShowPaper,
            "Built-in theme card must show paper.");

        var options = new ActionOptionsViewModel();
        options.Reset("md2pdf");
        TemplateCardViewModel wordCard = options.TemplateCards[^1];
        Assert.True(wordCard.IsWord && wordCard.ShowAddDocx && !wordCard.ShowWordMark && !wordCard.ShowBroken,
            "Empty Word template card must show add-docx state.");

        string missingDocx = Path.Combine(Path.GetTempPath(), $"missing_tpl_{Guid.NewGuid():N}.docx");
        options.SetTemplate(missingDocx);
        Assert.True(options.HasTemplateError && wordCard.ShowBroken && !wordCard.ShowWordMark && !wordCard.ShowPaper,
            "Missing/unusable Word template must put Word card into ShowBroken state.");

        options.SetTemplate("");
        Assert.True(wordCard.ShowAddDocx && !wordCard.ShowBroken,
            "Clearing template path must restore Word card to ShowAddDocx state.");
    }
}
