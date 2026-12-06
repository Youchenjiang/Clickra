using System;
using System.IO;
using Avalonia;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterBatch3SettingsAndMainWindowTests(TestRunner runner)
    {
        runner.Run("Batch 3 settings: SettingsViewModel persists changes and guards RestartNow when busy", TestSettingsViewModelPersistenceAndRestart);
        runner.Run("Batch 3 shell: MainWindowViewModel switches tabs and raises OpenSettings section", TestMainWindowViewModelNavigationAndOpenSettings);
    }

    private static void TestSettingsViewModelPersistenceAndRestart()
    {
        string prevTheme = SettingsController.DesktopTheme;
        var prevAppTheme = Application.Current?.RequestedThemeVariant;
        string prevLang = SettingsController.Language;
        bool prevQuiet = SettingsController.QuietMode;
        bool prevNotify = SettingsController.NotificationsEnabled;
        string prevTranslateLang = SettingsController.TranslationTargetLanguage;
        string prevTranslateEngine = SettingsController.TranslateEngine;
        string prevAiEndpoint = SettingsController.TranslateAiEndpoint;
        string prevAiModel = SettingsController.TranslateAiModel;
        string prevAiKey = SettingsController.TranslateAiApiKey;
        string prevPdfImgFmt = SettingsController.PdfToImageFormat;
        int prevPdfImgDpi = SettingsController.PdfToImageDpi;
        bool prevPdfImgStitch = SettingsController.PdfToImageStitch;
        int prevImgMaxDim = SettingsController.ImageCompressionMaxDimension;
        string prevMdTheme = SettingsController.MarkdownTheme;
        string prevMdPaper = SettingsController.MarkdownPaper;
        string prevMdText = SettingsController.MarkdownTextSize;
        string prevMdCode = SettingsController.MarkdownCodeTheme;
        string prevPrintDuplex = SettingsController.PrintDuplex;
        string prevPrintOrient = SettingsController.PrintOrientation;
        bool prevPrintFit = SettingsController.PrintFitToPage;
        bool prevPrintDarken = SettingsController.PrintDarkenText;
        int prevPrintPagesPerSheet = SettingsController.PrintPagesPerSheet;
        string prevPrintOrder = SettingsController.PrintPageOrder;
        bool prevPrintBorder = SettingsController.PrintPageBorder;
        string prevPrintScale = SettingsController.PrintScale;
        int prevPrintScalePct = SettingsController.PrintScalePercent;

        try
        {
            var vm = new SettingsViewModel();
            bool busy = true;
            vm.IsBusy = () => busy;

            bool restartFired = false;
            vm.RestartRequested += (_, _) => restartFired = true;

            vm.ThemeIndex = 1;
            vm.QuietMode = !prevQuiet;
            vm.NotifyWhenDone = !prevNotify;
            vm.TranslateLanguageIndex = 1;
            vm.TranslateEngineIndex = 1;
            Assert.True(vm.IsCustomAi, "TranslateEngineIndex 1 must enable IsCustomAi.");
            vm.AiEndpoint = "https://example.invalid/v1";
            vm.AiModel = "model-x";
            vm.AiApiKey = "key-y";
            vm.PdfImageFormatIndex = 1;
            vm.PdfImageDpiIndex = 2;
            vm.PdfImageStitch = !prevPdfImgStitch;
            vm.ImageMaxDimIndex = 2;
            vm.MarkdownThemeIndex = 1;
            vm.MarkdownPaperIndex = 1;
            vm.MarkdownTextSizeIndex = 2;
            vm.MarkdownCodeIndex = 1;
            vm.PrintDuplexIndex = 1;
            vm.PrintOrientationIndex = 1;
            vm.PrintFitToPage = !prevPrintFit;
            vm.PrintDarkenText = !prevPrintDarken;
            vm.PrintPagesPerSheetIndex = 2;
            vm.PrintPageOrderIndex = 1;
            vm.PrintPageBorder = !prevPrintBorder;
            vm.PrintScaleIndex = 2;
            Assert.True(vm.PrintIsCustomScale, "PrintScaleIndex 2 must enable PrintIsCustomScale.");
            vm.PrintScalePercent = 125;

            // RestartNow must be blocked while IsBusy returns true, then allowed once idle
            vm.NotifyBusyChanged();
            Assert.True(!vm.CanRestartNow && vm.RestartHint.Length > 0, "Busy state must disable CanRestartNow.");
            vm.RestartNow();
            Assert.True(!restartFired, "RestartNow must not fire while busy.");

            busy = false;
            vm.NotifyBusyChanged();
            Assert.True(vm.CanRestartNow, "Idle state must re-enable CanRestartNow.");
            vm.RestartNow();
            Assert.True(restartFired, "RestartNow must fire RestartRequested when idle.");

            // Re-open SettingsViewModel and verify persistence
            var reloaded = new SettingsViewModel();
            Assert.Equal(1, reloaded.ThemeIndex);
            Assert.Equal(!prevQuiet, reloaded.QuietMode);
            Assert.Equal(!prevNotify, reloaded.NotifyWhenDone);
            Assert.Equal(1, reloaded.TranslateLanguageIndex);
            Assert.Equal(1, reloaded.TranslateEngineIndex);
            Assert.Equal("https://example.invalid/v1", reloaded.AiEndpoint);
            Assert.Equal("model-x", reloaded.AiModel);
            Assert.Equal("key-y", reloaded.AiApiKey);
            Assert.Equal(1, reloaded.PdfImageFormatIndex);
            Assert.Equal(2, reloaded.PdfImageDpiIndex);
            Assert.Equal(!prevPdfImgStitch, reloaded.PdfImageStitch);
            Assert.Equal(2, reloaded.ImageMaxDimIndex);
            Assert.Equal(1, reloaded.MarkdownThemeIndex);
            Assert.Equal(1, reloaded.MarkdownPaperIndex);
            Assert.Equal(2, reloaded.MarkdownTextSizeIndex);
            Assert.Equal(1, reloaded.MarkdownCodeIndex);
            Assert.Equal(1, reloaded.PrintDuplexIndex);
            Assert.Equal(1, reloaded.PrintOrientationIndex);
            Assert.Equal(!prevPrintFit, reloaded.PrintFitToPage);
            Assert.Equal(!prevPrintDarken, reloaded.PrintDarkenText);
            Assert.Equal(2, reloaded.PrintPagesPerSheetIndex);
            Assert.Equal(1, reloaded.PrintPageOrderIndex);
            Assert.Equal(!prevPrintBorder, reloaded.PrintPageBorder);
            Assert.Equal(2, reloaded.PrintScaleIndex);
            Assert.Equal(125m, reloaded.PrintScalePercent);
        }
        finally
        {
            SettingsController.DesktopTheme = prevTheme;
            if (Application.Current is not null) Application.Current.RequestedThemeVariant = prevAppTheme;
            SettingsController.Language = prevLang;
            SettingsController.QuietMode = prevQuiet;
            SettingsController.NotificationsEnabled = prevNotify;
            SettingsController.TranslationTargetLanguage = prevTranslateLang;
            SettingsController.TranslateEngine = prevTranslateEngine;
            SettingsController.TranslateAiEndpoint = prevAiEndpoint;
            SettingsController.TranslateAiModel = prevAiModel;
            SettingsController.TranslateAiApiKey = prevAiKey;
            SettingsController.PdfToImageFormat = prevPdfImgFmt;
            SettingsController.PdfToImageDpi = prevPdfImgDpi;
            SettingsController.PdfToImageStitch = prevPdfImgStitch;
            SettingsController.ImageCompressionMaxDimension = prevImgMaxDim;
            SettingsController.MarkdownTheme = prevMdTheme;
            SettingsController.MarkdownPaper = prevMdPaper;
            SettingsController.MarkdownTextSize = prevMdText;
            SettingsController.MarkdownCodeTheme = prevMdCode;
            SettingsController.PrintDuplex = prevPrintDuplex;
            SettingsController.PrintOrientation = prevPrintOrient;
            SettingsController.PrintFitToPage = prevPrintFit;
            SettingsController.PrintDarkenText = prevPrintDarken;
            SettingsController.PrintPagesPerSheet = prevPrintPagesPerSheet;
            SettingsController.PrintPageOrder = prevPrintOrder;
            SettingsController.PrintPageBorder = prevPrintBorder;
            SettingsController.PrintScale = prevPrintScale;
            SettingsController.PrintScalePercent = prevPrintScalePct;
        }
    }

    private static void TestMainWindowViewModelNavigationAndOpenSettings()
    {
        var main = new MainWindowViewModel();
        Assert.True(main.IsConvertPage && !main.IsHistoryPage && !main.IsSettingsPage, "Initial page must be Convert.");
        Assert.True(main.ConvertTabLabel.Length > 0 && main.HistoryTabLabel.Length > 0 && main.SettingsTabLabel.Length > 0,
            "Tab labels must be localized.");

        main.IsHistoryPage = true;
        Assert.True(main.IsHistoryPage && !main.IsConvertPage, "Setting IsHistoryPage must switch to History.");

        SettingsSection? requestedSection = null;
        main.SettingsSectionRequested += (_, args) => requestedSection = args.Section;
        main.OpenSettings(SettingsSection.ContextMenu);
        Assert.True(main.IsSettingsPage, "OpenSettings must switch to Settings page.");
        Assert.Equal(SettingsSection.ContextMenu, requestedSection);

        main.IsConvertPage = true;
        Assert.True(main.IsConvertPage, "Setting IsConvertPage must switch back to Convert.");
    }
}
