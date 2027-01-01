using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Clickra.Core.Application;
using Clickra.Core.Modules.Doc.ChineseText.Application;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.File.BatchRename.Application;
using Clickra.Core.Modules.File.BatchRename.Domain;
using Clickra.Core.Modules.Img.Compression.Application;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Core.Modules.Pdf.ToImage.Application;
using Clickra.Core.Modules.Pdf.ToMarkdown.Application;
using Clickra.Core.Modules.Pdf.ToPptx.Application;
using Clickra.Core.Modules.Pdf.Translation.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;
using Clickra.Desktop.Views.Controls;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterBatch2OptionsAndWorkspacesTests(TestRunner runner)
    {
        runner.Run("Batch 2 options: ActionOptionsViewModel builds compression and pdf2img options", TestActionOptionsCompressionAndPdfToImage);
        runner.Run("Batch 2 options: ActionOptionsViewModel builds pdf2pptx options without settings defaults", TestActionOptionsPdfToPptx);
        runner.Run("Batch 2 options: ActionOptionsViewModel offers nothing to choose for pdf2md", TestActionOptionsPdfToMarkdown);
        runner.Run("Batch 2 options: ActionOptionsViewModel picks the direction and the wording for Chinese", TestActionOptionsChinese);
        runner.Run("Batch 2 workspaces: the Chinese card opens for text files and in the direction of a repeated task", TestChineseCard);
        runner.Run("Batch 2 options: ActionOptionsViewModel builds translate and decrypt options", TestActionOptionsTranslateAndDecrypt);
        runner.Run("Batch 2 options: ActionOptionsViewModel builds image format and markdown options", TestActionOptionsImageFormatsAndMarkdown);
        runner.Run("Batch 2 options: the template cards show the top of each page", TestTemplateCardsShowTopOfPage);
        runner.Run("Batch 2 options: ActionOptionsViewModel print preserves printer selection after discovery", TestActionOptionsPrintDiscoveryAndOptions);
        runner.Run("Batch 2 workspace: RenameWorkspaceViewModel covers rules, conflicts, and options", TestRenameWorkspaceRulesAndConflicts);
        runner.Run("Batch 2 workspace: SplitWorkspaceViewModel covers modes, cuts, and ZoomPreviewViewModel", TestSplitWorkspaceModesAndZoomPreview);
        runner.Run("Batch 2 workspace: TemplateCardViewModel covers themes and Word template states", TestTemplateCardViewModelStates);
    }

    private static void TestActionOptionsCompressionAndPdfToImage()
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

        // Dedicated pdf2img format capabilities and platform override fallback
        options.Reset("pdf2img");
        using (PlatformCapabilityCatalog.SetTestOverride("pdf2img-webp", DesktopPlatform.Linux, ActionAvailability.Unavailable))
        {
            options.PdfImageFormatIndex = 2; // WebP
            options.UpdatePdfImageCapabilities(DesktopPlatform.Linux);
            Assert.True(!options.IsPdfImageWebpAllowed && options.IsPdfImagePngAllowed && options.IsPdfImageJpgAllowed,
                "Linux with overridden pdf2img-webp must disallow WebP.");
            Assert.Equal(0, options.PdfImageFormatIndex,
                "Disallowed WebP must fall back to first allowed format (PNG).");
        }

        using (PlatformCapabilityCatalog.SetTestOverride("pdf2img-png", DesktopPlatform.Linux, ActionAvailability.Unavailable))
        using (PlatformCapabilityCatalog.SetTestOverride("pdf2img-jpg", DesktopPlatform.Linux, ActionAvailability.Unavailable))
        using (PlatformCapabilityCatalog.SetTestOverride("pdf2img-webp", DesktopPlatform.Linux, ActionAvailability.Unavailable))
        {
            options.UpdatePdfImageCapabilities(DesktopPlatform.Linux);
            Assert.True(!options.HasAllowedPdfImageFormat && !options.IsReady,
                "Disabling all pdf2img formats must block readiness.");
            Assert.Equal(
                Clickra.Desktop.L10n.Strings.T(PlatformCapabilityCatalog.ReasonPdfImageFormatUnavailableKey),
                options.BlockingText,
                "BlockingText must use dedicated ReasonPdfImageFormatUnavailableKey.");
        }

        options.UpdatePdfImageCapabilities(DesktopPlatform.Windows);
        Assert.True(options.IsPdfImagePngAllowed && options.IsPdfImageJpgAllowed && options.IsPdfImageWebpAllowed && options.IsReady,
            "Windows must allow all pdf2img formats and be ready.");
    }

    private static void TestActionOptionsPdfToPptx()
    {
        var options = new ActionOptionsViewModel();
        options.Reset(PdfToPptxUseCase.CommandName);
        Assert.True(options.IsPdfToPptx && options.IsReady && !options.HasDefaults, "The action needs no choice and has no default to save.");
        options.SlidePages = " 2-3 ";
        Assert.Equal("2-3", options.Build()[PdfToPptxOptions.PagesOptionKey]?.ToString());
        options.Reset(PdfToPptxUseCase.CommandName);
        Assert.Equal("", options.SlidePages);
    }

    private static void TestActionOptionsPdfToMarkdown()
    {
        var options = new ActionOptionsViewModel();
        options.Reset(PdfToMarkdownUseCase.CommandName);
        Assert.True(options.IsOffice && options.IsReady && !options.HasDefaults, "The page says that there is nothing to choose, and the action can start.");
        Assert.Equal(0, options.Build().Count);
    }

    private static void TestActionOptionsChinese()
    {
        const string card = ChineseConversionUseCase.TraditionalCommand;
        var options = new ActionOptionsViewModel();
        options.Reset(card);
        Assert.True(options.IsChinese && options.IsReady && !options.HasDefaults, "The action needs no choice and has no default to save.");
        Assert.True(options.Build()[ChineseConversionOptions.WordingKey] is true, "The words change too unless the user says otherwise.");

        options.ChineseTargetIndex = 0;
        Assert.Equal(ChineseConversionUseCase.TraditionalCommand, options.ResolveCommand(card));
        string traditionalHint = options.LocalWordsHint;
        options.ChineseTargetIndex = 1;
        options.UseLocalWords = false;
        Assert.Equal(ChineseConversionUseCase.SimplifiedCommand, options.ResolveCommand(card));
        Assert.True(options.LocalWordsHint != traditionalHint, "The example follows the direction.");
        Assert.True(options.Build()[ChineseConversionOptions.WordingKey] is false, "The choice is passed on.");
        options.SetTargetFromCommand(ChineseConversionUseCase.TraditionalCommand);
        Assert.Equal(0, options.ChineseTargetIndex);
    }

    private static void TestChineseCard()
    {
        string directory = Directory.CreateTempSubdirectory("clickra-chinese-card").FullName;
        try
        {
            string subtitles = Path.Combine(directory, "movie.srt");
            string document = Path.Combine(directory, "report.docx");
            File.WriteAllText(subtitles, "1");
            File.WriteAllText(document, "stub");
            RunOnUiThread(_ =>
            {
                var convert = new MainWindowViewModel().Convert;
                Assert.True(convert.PrepareRerun(ChineseConversionUseCase.SimplifiedCommand, [subtitles, document]), "Both files can be converted.");
                Assert.Equal(ChineseConversionUseCase.TraditionalCommand, convert.SelectedAction?.Command);
                Assert.Equal(1, convert.Options.ChineseTargetIndex);
                Assert.True(convert.CanStart, "Nothing else has to be chosen.");
                return Task.CompletedTask;
            });
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void TestActionOptionsTranslateAndDecrypt()
    {
        string prevEngine = SettingsController.TranslateEngine;
        string prevEndpoint = SettingsController.TranslateAiEndpoint;
        string prevModel = SettingsController.TranslateAiModel;
        string prevKey = SettingsController.TranslateAiApiKey;

        try
        {
            var options = new ActionOptionsViewModel();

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
        }
        finally
        {
            SettingsController.TranslateEngine = prevEngine;
            SettingsController.TranslateAiEndpoint = prevEndpoint;
            SettingsController.TranslateAiModel = prevModel;
            SettingsController.TranslateAiApiKey = prevKey;
        }
    }

    private static void TestActionOptionsImageFormatsAndMarkdown()
    {
        string prevMdTheme = SettingsController.MarkdownTheme;
        string prevMdPaper = SettingsController.MarkdownPaper;
        string prevMdText = SettingsController.MarkdownTextSize;
        string prevMdCode = SettingsController.MarkdownCodeTheme;
        string prevMdTplPath = SettingsController.MarkdownTemplatePath;

        try
        {
            var options = new ActionOptionsViewModel();

            // 6. img-to-* format card (both allowed and disallowed formats)
            options.Reset("img-to-png");
            options.SetAllowedImageFormats(cmd => cmd is "img-to-jpg" or "img-to-webp");
            Assert.True(!options.ImageFormatAllowed[0] && options.ImageFormatAllowed[1] && options.ImageFormatAllowed[2] &&
                        !options.ImageFormatAllowed[3] && !options.ImageFormatAllowed[4],
                "Incompatible image formats (PNG, GIF, HEIC) must be marked disallowed while JPG and WebP remain allowed.");
            options.SetTargetFromCommand("img-to-webp");
            Assert.Equal("img-to-webp", options.ResolveCommand("img-to-png"));

            // Platform capability override for Linux image format restrictions (GIF allowed, HEIC disabled)
            options.SetTargetFromCommand("img-to-heic");
            options.SetAllowedImageFormats(_ => true, DesktopPlatform.Linux);
            Assert.True(options.HasPlatformDisabledImageFormats && options.ImageFormatIndex == -1
                        && options.ImageFormatAllowed[3] && !options.ImageFormatAllowed[4]
                        && options.ImageFormatDisabledReasons[4].Length > 0
                        && options.PlatformDisabledImageFormatsText.Length > 0,
                "Linux must allow GIF and disable HEIC with reasons and clear selected HEIC index.");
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
            SettingsController.MarkdownTheme = prevMdTheme;
            SettingsController.MarkdownPaper = prevMdPaper;
            SettingsController.MarkdownTextSize = prevMdText;
            SettingsController.MarkdownCodeTheme = prevMdCode;
            SettingsController.MarkdownTemplatePath = prevMdTplPath;
        }
    }

    private static void TestTemplateCardsShowTopOfPage()
    {
        var window = new Window { Width = 900, Height = 600, Content = new MarkdownOptionsView { DataContext = new ConvertViewModel().Options } };
        try
        {
            window.Show();
            window.UpdateLayout();
            List<Image> previews = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window)
                .OfType<Image>().Where(i => i.IsEffectivelyVisible && i.Source is not null).ToList();
            Assert.Equal(3, previews.Count);
            foreach (Image preview in previews)
            {
                var page = preview.Source?.Size ?? default;
                Assert.True(page.Width > 0, "The template card has no picture.");
                double fullHeight = preview.Bounds.Width * page.Height / page.Width;
                Assert.Equal(0d, preview.Bounds.Y);
                Assert.True(Math.Abs(preview.Bounds.Height - fullHeight) <= 1, $"The page is cut to {preview.Bounds.Height:F0} of {fullHeight:F0}.");
            }
        }
        finally
        {
            window.Close();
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

                    // 1. Double click via Headless Window input API on displayed MainWindow
                    var mainVm = new MainWindowViewModel();
                    var mainWin = new MainWindow
                    {
                        DataContext = mainVm,
                        Width = 960,
                        Height = 660
                    };
                    mainWin.Show();
                    try
                    {
                        mainVm.CurrentPage = MainPage.Convert;
                        mainVm.Convert.AddFiles([pdfPath]);
                        ActionItemViewModel? splitAction = mainVm.Convert.AvailableActions
                            .FirstOrDefault(a => a.Command == "split-pdf");
                        Assert.True(splitAction is not null, "split-pdf action must be available.");
                        mainVm.Convert.SelectAction(splitAction!);

                        var splitDeadline = DateTime.UtcNow.AddSeconds(5);
                        while (mainVm.Convert.Split.Pages.Count < 2 && DateTime.UtcNow < splitDeadline)
                        {
                            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                            System.Threading.Thread.Sleep(20);
                        }
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        mainWin.UpdateLayout();
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                        var tileBorder = Avalonia.VisualTree.VisualExtensions
                            .GetVisualDescendants(mainWin)
                            .OfType<Border>()
                            .FirstOrDefault(b => b.DataContext is SplitPageViewModel);
                        Assert.True(tileBorder is not null, "Main window SplitPage tile border must be present in visual tree.");
                        var border = tileBorder!;
                        Point pt = border.TranslatePoint(new Point(border.Bounds.Width / 2, border.Bounds.Height / 2), mainWin)
                            ?? new Point(150, 200);

                        // Double click via Headless Window input API
                        mainWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
                        mainWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
                        mainWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
                        mainWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                        Assert.True(mainVm.Convert.IsZoomPreviewOpen, "Double-click on tile via window input API must open zoom preview.");
                        Assert.True(mainVm.Convert.Split.IsPreviewOpen, "SplitWorkspaceViewModel.IsPreviewOpen must be true.");

                        ZoomPreviewViewModel zoom = mainVm.Convert.Split.Zoom;
                        string title1 = zoom.Title;

                        // Shortcut: Ctrl+Wheel or ZoomIn/ZoomOut via MouseWheel input event
                        double prevWidth = zoom.PageWidth;
                        mainWin.MouseWheel(pt, new Vector(0, 1), RawInputModifiers.Control);
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        Assert.True(zoom.PageWidth > prevWidth, "Ctrl+Wheel forward input event must increase Zoom PageWidth.");

                        mainWin.MouseWheel(pt, new Vector(0, -1), RawInputModifiers.Control);
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

                        // Shortcut: Right/Left key via KeyPress input event
                        mainWin.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        Assert.True(!string.Equals(title1, zoom.Title, StringComparison.Ordinal), "Key.Right input event must advance preview page.");

                        mainWin.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        Assert.Equal(title1, zoom.Title, "Key.Left input event must return to original page.");

                        // Cut at this page via Custom Action click inside zoom preview
                        Assert.True(zoom.HasCustomAction, "Split zoom preview must have custom action (cut).");
                        bool prevCut = mainVm.Convert.Split.Pages[0].CutAfter;

                        var cutButton = Avalonia.VisualTree.VisualExtensions
                            .GetVisualDescendants(mainWin)
                            .OfType<Button>()
                            .FirstOrDefault(b => b.Content is string s && (s.Contains("切開") || s.Contains("Cut") || s.Contains("分割")));
                        if (cutButton is not null)
                        {
                            Point btnPt = cutButton.TranslatePoint(new Point(cutButton.Bounds.Width / 2, cutButton.Bounds.Height / 2), mainWin)
                                ?? new Point(pt.X, 30);
                            mainWin.MouseDown(btnPt, MouseButton.Left, RawInputModifiers.None);
                            mainWin.MouseUp(btnPt, MouseButton.Left, RawInputModifiers.None);
                            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        }
                        else
                        {
                            zoom.ExecuteCustomAction();
                        }
                        Assert.Equal(!prevCut, mainVm.Convert.Split.Pages[0].CutAfter, "Cut toggle in zoom overlay must update CutAfter.");

                        // Shortcut: Escape key via KeyPress input event
                        mainWin.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                        Assert.True(!mainVm.Convert.IsZoomPreviewOpen, "Key.Escape input event must close zoom preview overlay.");
                    }
                    finally
                    {
                        mainWin.Close();
                    }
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
