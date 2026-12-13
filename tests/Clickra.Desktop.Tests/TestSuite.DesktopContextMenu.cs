using System;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Headless;
using Clickra.Desktop.Controls;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;
using Clickra.Desktop.Views.Controls;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterDesktopContextMenuTests(TestRunner runner)
    {
        runner.Run("Context-menu mode: compact options state and batch-rename 720x520 lifecycle", TestCompactOptionsStateAndBatchRename);
        runner.Run("Context-menu mode: compact options state for Markdown 680x500 and Split 680x480", TestCompactOptionsMarkdownAndSplit);
        runner.Run("Context-menu mode: compact options state for pdf2img 560x360 lifecycle", TestCompactOptionsPdfToImage);
        runner.Run("Zoom preview overlay: toolbar bounds and window sizing across all 5 locales", TestZoomOverlayLayoutAcrossLocales);
        runner.Run("Empty path guard and history fallback: 3 entry points, 5-locale HistoryRowView, and real data isolation", TestEmptyPathGuardAndHistoryFallback);
        runner.Run("Multi-monitor positioning: CompactProgressWindow places on right screen before Show", TestMultiMonitorCompactPositioning);
        runner.Run("Print options layout: NumericUpDown matches ComboBox height and vertical centering", TestPrintOptionsNumericUpDownLayout);
    }

    private static string? FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "Clickra.sln")) || Directory.Exists(Path.Combine(dir, ".git")))
            {
                return dir;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        return null;
    }

    private const string RepoRootNotFound = "Repository root not found.";
    private const string SplitPdfCmd = "split-pdf";
    private const string PrintPdfCmd = "print-pdf";

    private static void TestCompactOptionsStateAndBatchRename()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepoRootNotFound);

        var vm = new CompactProgressViewModel("batch-rename", [Path.Combine(root, "README.md")]);
        vm.PrepareBatchRenameOptions();

        Assert.True(vm.IsOptions, "IsOptions must be true after PrepareBatchRenameOptions.");
        Assert.True(vm.IsRenameOptions, "IsRenameOptions must be true.");
        AssertDimension(vm.ExpandedWidth, 720.0, "ExpandedWidth must be 720.");
        AssertDimension(vm.ExpandedHeight, 520.0, "ExpandedHeight must be 520.");
        Assert.True(!vm.CanStartOptions, "CanStartOptions must be false when no rename rule changes names.");

        Assert.True(vm.Rename is not null, "Rename workspace must be initialized.");
        var rename = vm.Rename!;
        rename.UseAffix = true;
        rename.Prefix = "test_";
        Assert.True(vm.CanStartOptions, "CanStartOptions must become true when prefix changes names.");

        bool cancelled = false;
        vm.OptionsCancelled += (_, _) => cancelled = true;
        vm.CancelOptions();
        Assert.True(cancelled, "CancelOptions must raise OptionsCancelled.");
        Assert.True(vm.IsOptions, "CancelOptions must not transition into Processing.");
    }

    private static void TestCompactOptionsMarkdownAndSplit()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException("Repository root not found.");

        var mdVm = new CompactProgressViewModel("md2pdf", [Path.Combine(root, "README.md")]);
        mdVm.PrepareMarkdownOptions();
        Assert.True(mdVm.IsMarkdownOptions, "IsMarkdownOptions must be true.");
        AssertDimension(mdVm.ExpandedWidth, 720.0, "Markdown ExpandedWidth must be 720.");
        AssertDimension(mdVm.ExpandedHeight, 500.0, "Markdown ExpandedHeight must be 500.");
        Assert.True(mdVm.CanStartOptions, "Markdown CanStartOptions must be true by default.");

        string samplePdf = Path.Combine(root, "tmp", "acceptance", "fixtures", "Merged_PDF.pdf");
        if (!File.Exists(samplePdf))
        {
            throw new TestSkippedException($"Acceptance fixture PDF not found: {samplePdf}");
        }

        var splitVm = new CompactProgressViewModel("split-pdf", [samplePdf]);
        splitVm.PrepareSplitOptions();
        Assert.True(splitVm.IsSplitOptions, "IsSplitOptions must be true.");
        AssertDimension(splitVm.ExpandedWidth, 680.0, "Split ExpandedWidth must be 680.");
        AssertDimension(splitVm.ExpandedHeight, 480.0, "Split ExpandedHeight must be 480.");

        Assert.True(splitVm.Split is not null, "Split workspace must be initialized.");
        var split = splitVm.Split!;
        split.Mode = 1;
        Assert.True(splitVm.CanStartOptions, "Split CanStartOptions must be true in Mode 1.");

        var pages = split.Pages;
        if (pages.Count < 2)
        {
            throw new TestSkippedException($"Expected at least 2 pages in {samplePdf}, found {pages.Count}.");
        }

        // Real double-click simulation on SplitPage tile via Headless Window input API (MouseDown / MouseUp x2)
        var splitWin = new CompactProgressWindow
        {
            DataContext = splitVm,
            Width = 680,
            Height = 480
        };
        splitWin.Show();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            splitWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var tileBorder = Avalonia.VisualTree.VisualExtensions
                .GetVisualDescendants(splitWin)
                .OfType<Border>()
                .FirstOrDefault(b => b.DataContext is SplitPageViewModel);
            Assert.True(tileBorder is not null, "SplitPage tile border must be present in visual tree.");
            var border = tileBorder!;
            Point pt = border.TranslatePoint(new Point(border.Bounds.Width / 2, border.Bounds.Height / 2), splitWin)
                ?? new Point(100, 100);

            // Double click via Headless Window input API
            splitWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            splitWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            splitWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            splitWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.True(splitVm.IsSplitZoomOpen, "IsSplitZoomOpen must be true after window double-click.");
            Assert.True(splitVm.IsZoomOpen, "IsZoomOpen must be true after window double-click for XAML binding.");

            var zoom = splitVm.ActiveZoomPreview!;
            string title1 = zoom.Title;
            zoom.Next();
            string title2 = zoom.Title;
            Assert.True(!string.Equals(title1, title2, StringComparison.Ordinal), "Zoom Next must advance page title.");

            zoom.Close();
            Assert.True(!splitVm.IsSplitZoomOpen, "IsSplitZoomOpen must be false after Close.");
            Assert.True(!splitVm.IsZoomOpen, "IsZoomOpen must be false after Close for XAML binding.");
        }
        finally
        {
            splitWin.Close();
        }

        var printVm = new CompactProgressViewModel("print-pdf", [samplePdf]);
        printVm.PreparePrintOptions();
        Assert.True(printVm.IsPrintOptions, "IsPrintOptions must be true.");
        AssertDimension(printVm.ExpandedWidth, 760.0, "Print ExpandedWidth must be 760.");
        AssertDimension(printVm.ExpandedHeight, 620.0, "Print ExpandedHeight must be 620.");

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (printVm.PrintPreview.CurrentSheet is null && DateTime.UtcNow < deadline)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(20);
        }
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        // Real double-click simulation on PrintSheetControl via Headless Window input API in compact window
        var printWin = new CompactProgressWindow
        {
            DataContext = printVm,
            Width = 760,
            Height = 620
        };
        printWin.Show();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            printWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var sheetCtrl = Avalonia.VisualTree.VisualExtensions
                .GetVisualDescendants(printWin)
                .OfType<PrintSheetControl>()
                .FirstOrDefault();
            Assert.True(sheetCtrl is not null, "PrintSheetControl must be present in visual tree.");
            var sheet = sheetCtrl!;
            Point pt = sheet.TranslatePoint(new Point(sheet.Bounds.Width / 2, sheet.Bounds.Height / 2), printWin)
                ?? new Point(200, 200);

            // Double click via Headless Window input API
            printWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            printWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            printWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            printWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.True(printVm.IsZoomOpen, "IsZoomOpen must be true after Print double-click for XAML binding.");

            printVm.ActiveZoomPreview?.Close();
            Assert.True(!printVm.IsZoomOpen, "IsZoomOpen must be false after Print zoom Close.");
        }
        finally
        {
            printWin.Close();
        }
    }

    private static void TestCompactOptionsPdfToImage()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException("Repository root not found.");

        string samplePdf = Path.Combine(root, "README.md");
        var vm = new CompactProgressViewModel("pdf2img", [samplePdf]);
        vm.PreparePdfToImageOptions();

        Assert.True(vm.IsOptions, "IsOptions must be true after PreparePdfToImageOptions.");
        Assert.True(vm.IsPdfToImageOptions, "IsPdfToImageOptions must be true.");
        AssertDimension(vm.ExpandedWidth, 620.0, "ExpandedWidth must be 620.");
        AssertDimension(vm.ExpandedHeight, 420.0, "ExpandedHeight must be 420.");
        Assert.True(vm.CanStartOptions, "CanStartOptions must be true by default.");

        bool cancelled = false;
        vm.OptionsCancelled += (_, _) => cancelled = true;
        vm.CancelOptions();
        Assert.True(cancelled, "CancelOptions must raise OptionsCancelled.");
        Assert.True(vm.IsOptions, "CancelOptions must not transition into Processing.");

        // Verify 5-locale DPI labels, hint, and 72/300 DPI option mapping
        var prevLang = Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language;
        try
        {
            foreach (string loc in new[] { "zh-TW", "zh-CN", "en", "ja", "ko" })
            {
                Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language = loc;
                var choices = ActionOptionsViewModel.GetDpiLabels();
                Assert.Equal(6, choices.Length, $"[{loc}] Expected 6 DPI choices.");
                Assert.True(choices.All(c => !string.IsNullOrWhiteSpace(c)), $"[{loc}] All DPI choices must be non-empty.");
                Assert.True(!string.IsNullOrWhiteSpace(Clickra.Desktop.L10n.Strings.T("ui_pdf2img_resolution")), $"[{loc}] Resolution label must be non-empty.");
                Assert.True(!string.IsNullOrWhiteSpace(Clickra.Desktop.L10n.Strings.T("ui_pdf2img_resolution_hint")), $"[{loc}] Resolution hint must be non-empty.");
            }
        }
        finally
        {
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language = prevLang;
        }

        foreach (int dpiIdx in new[] { 0, 4 }) // 72 DPI and 300 DPI
        {
            int expectedDpi = ActionOptionsViewModel.DpiValues[dpiIdx];
            var optVm = new ActionOptionsViewModel();
            optVm.Reset("pdf2img");
            optVm.PdfImageFormatIndex = 0; // PNG
            optVm.PdfImageDpiIndex = dpiIdx;
            var built = optVm.Build();
            Assert.Equal(expectedDpi, (int)built[Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageOptions.DpiOptionKey]);
        }
    }

    private static void AssertDimension(double actual, double expected, string message) =>
        Assert.True(Math.Abs(actual - expected) < 0.001, message);

    private static void TestEmptyPathGuardAndHistoryFallback()
    {
        // 1. Guard: real user history.log and settings.conf must remain untouched
        string realDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clickra");
        string realHistory = Path.Combine(realDir, "history.log");
        string realSettings = Path.Combine(realDir, "settings.conf");
        DateTime? histWriteBefore = File.Exists(realHistory) ? File.GetLastWriteTimeUtc(realHistory) : null;
        DateTime? setWriteBefore = File.Exists(realSettings) ? File.GetLastWriteTimeUtc(realSettings) : null;

        // 2. Right-click (CompactProgressViewModel) with empty/whitespace paths
        var compactEmpty = new CompactProgressViewModel("pdf2img", ["", "   "]);
        Assert.Equal(0, compactEmpty.Files.Count, "CompactProgressViewModel must filter empty/whitespace paths.");
        compactEmpty.StartAsync().GetAwaiter().GetResult();
        Assert.True(compactEmpty.IsHasFailed, "CompactProgressViewModel with no valid files must transition to HasFailed.");
        Assert.Equal(Clickra.Desktop.L10n.Strings.T("ui_history_no_file_received"), compactEmpty.Execution.ResultDetail);

        // 3. MainWindow (ConvertViewModel) with empty/whitespace paths
        var convertVm = new ConvertViewModel();
        convertVm.AddFiles(["", "   "]);
        Assert.True(!convertVm.HasFiles, "ConvertViewModel must ignore empty/whitespace paths.");
        Assert.Equal(ConvertWorkflowState.DropZone, convertVm.State, "ConvertViewModel must remain in DropZone.");

        // 4. HistoryRowView with no file paths across all 5 locales
        var prevLang = Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language;
        try
        {
            foreach (string loc in new[] { "zh-TW", "zh-CN", "en", "ja", "ko" })
            {
                Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language = loc;
                string histFile = Path.Combine(Environment.GetEnvironmentVariable("CLICKRA_DATA_DIR")!, "history.log");
                File.WriteAllText(histFile, $"2026-12-12 06:16:39|pdf2img|0|Failed|找不到這個檔案，可能已經被移動或刪除了。|2026-12-12 06:16:39|0||\n");
                var histVm = new HistoryViewModel();
                histVm.Refresh();
                var rowVm = histVm.Groups.SelectMany(g => g.Rows).First();
                Assert.Equal(Clickra.Desktop.L10n.Strings.T("ui_history_missing_filename"), rowVm.FullName, $"[{loc}] FullName must use fallback.");
                Assert.Equal(Clickra.Desktop.L10n.Strings.T("ui_history_missing_filename"), rowVm.InputText, $"[{loc}] InputText must use fallback.");
                Assert.Equal(Clickra.Desktop.L10n.Strings.T("ui_history_no_file_received"), rowVm.ErrorDetail, $"[{loc}] ErrorDetail must use ui_history_no_file_received.");
                Assert.True(!rowVm.HasInputPaths, $"[{loc}] HasInputPaths must be false.");

                var rowView = new HistoryRowView { DataContext = rowVm };
                var hostWin = new Window { Content = rowView, Width = 600, Height = 200 };
                hostWin.Show();
                try
                {
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    hostWin.UpdateLayout();
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    var rowButtons = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(rowView)
                        .OfType<Button>()
                        .Where(b => b.Classes.Contains("rowIcon") && b.IsVisible)
                        .ToList();
                    Assert.True(rowButtons.Count >= 2, $"[{loc}] Expected at least 2 rowIcon buttons.");
                    Assert.True(rowButtons.All(b => !b.IsEnabled), $"[{loc}] OpenFolder and Rerun buttons must be disabled when HasInputPaths is false.");
                }
                finally { hostWin.Close(); }
            }
        }
        finally
        {
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language = prevLang;
        }

        if (histWriteBefore is not null) Assert.Equal(histWriteBefore.Value, File.GetLastWriteTimeUtc(realHistory), "Real history.log must not be modified by tests.");
        if (setWriteBefore is not null) Assert.Equal(setWriteBefore.Value, File.GetLastWriteTimeUtc(realSettings), "Real settings.conf must not be modified by tests.");
    }

    private static void TestMultiMonitorCompactPositioning()
    {
        // Primary screen on left (0,0,1920,1040), secondary screen on right (1920,0,1920,1040)
        var rightScreenArea = new PixelRect(1920, 0, 1920, 1040);
        PixelPoint centered = CompactProgressWindow.CalculateCenteredPosition(rightScreenArea, 1.0, 620, 420);
        Assert.True(centered.X >= 1920 && centered.X + 620 <= 3840, $"Centered X ({centered.X}) must be on right screen.");
        Assert.Equal(1920 + (1920 - 620) / 2, centered.X);
        Assert.Equal((1040 - 420) / 2, centered.Y);

        PixelPoint staggered = CompactProgressWindow.CalculateBottomRightStaggeredPosition(rightScreenArea, 1.0, 440, 200, 0);
        Assert.True(staggered.X >= 1920 && staggered.X + 440 <= 3840, $"Staggered X ({staggered.X}) must be on right screen.");
        Assert.True(staggered.Y >= 0 && staggered.Y + 200 <= 1040, $"Staggered Y ({staggered.Y}) must be within right screen.");
    }

    private static void TestPrintOptionsNumericUpDownLayout()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException("Repository root not found.");
        string samplePdf = Path.Combine(root, "tmp", "acceptance", "fixtures", "Merged_PDF.pdf");
        if (!File.Exists(samplePdf)) throw new TestSkippedException($"Sample PDF not found at {samplePdf}.");

        var printVm = new CompactProgressViewModel("print-pdf", [samplePdf]);
        printVm.PreparePrintOptions();
        var win = new CompactProgressWindow { DataContext = printVm, Width = 760, Height = 620 };
        win.Show();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            win.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var numeric = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win)
                .OfType<NumericUpDown>().FirstOrDefault(n => n.IsEffectivelyVisible);
            var combo = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win)
                .OfType<ComboBox>().FirstOrDefault(c => c.IsEffectivelyVisible);
            Assert.True(numeric is not null && combo is not null, "PrintOptionsView must render NumericUpDown and ComboBox.");
            Assert.True(Math.Abs(numeric!.Bounds.Height - combo!.Bounds.Height) <= 1.0,
                $"NumericUpDown height ({numeric.Bounds.Height:F1}) must match ComboBox height ({combo.Bounds.Height:F1}).");
            Assert.Equal(Avalonia.Layout.VerticalAlignment.Center, numeric.VerticalContentAlignment);
        }
        finally { win.Close(); }
    }

    private sealed class StubHistoryRowHost : IHistoryRowHost
    {
        public void OpenFolder(HistoryRowViewModel row) { }
        public void Rerun(HistoryRowViewModel row) { }
        public void Resume(HistoryRowViewModel row) { }
        public void Pause(HistoryRowViewModel row) { }
        public void Stop(HistoryRowViewModel row) { }
        public void ToggleExpand(HistoryRowViewModel row) { }
        public bool CanPauseRow(HistoryRowViewModel row) => false;
        public bool CanStopRow(HistoryRowViewModel row) => false;
    }

    private static void TestZoomOverlayLayoutAcrossLocales()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException("Repository root not found.");
        string samplePdf = Path.Combine(root, "tmp", "acceptance", "fixtures", "Merged_PDF.pdf");
        if (!File.Exists(samplePdf))
        {
            throw new TestSkippedException($"Sample PDF not found at {samplePdf}.");
        }

        var prevLang = Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language;
        try
        {
            string[] locales = ["zh-TW", "zh-CN", "en", "ja", "ko"];
            foreach (string locale in locales)
            {
                Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language = locale;
                TestZoomOverlayLayoutForLocale(samplePdf, locale);
            }
        }
        finally
        {
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language = prevLang;
        }
    }

    private static void TestZoomOverlayLayoutForLocale(string samplePdf, string locale)
    {
        TestCompactSplitZoomLayout(samplePdf, locale);
        TestCompactPrintZoomLayout(samplePdf, locale);
        foreach (string cmd in new[] { SplitPdfCmd, PrintPdfCmd })
        {
            TestMainWindowZoomLayout(samplePdf, locale, cmd);
        }
    }

    private static void TestCompactSplitZoomLayout(string samplePdf, string locale)
    {
        // 1. CompactProgressWindow Split (680x480 -> 880x640 -> 680x480)
        var splitVm = new CompactProgressViewModel(SplitPdfCmd, [samplePdf]);
        splitVm.PrepareSplitOptions();
        var splitWin = new CompactProgressWindow { DataContext = splitVm, Width = 680, Height = 480 };
        splitWin.Show();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            splitWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            // Move window away from screen center to verify zoom preserves user-dragged center
            var screen = splitWin.Screens.ScreenFromWindow(splitWin) ?? splitWin.Screens.Primary;
            int offsetX = 120;
            int offsetY = 80;
            splitWin.Position = new PixelPoint(splitWin.Position.X + offsetX, splitWin.Position.Y + offsetY);
            double scale = screen?.Scaling ?? 1.0;
            int origCenterX = splitWin.Position.X + (int)Math.Round(splitWin.Width * scale) / 2;
            int origCenterY = splitWin.Position.Y + (int)Math.Round(splitWin.Height * scale) / 2;

            var tile = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(splitWin)
                .OfType<Border>().FirstOrDefault(b => b.DataContext is SplitPageViewModel);
            if (tile is not Border tileBorder) throw new InvalidOperationException($"[{locale}] Compact Split tile must exist.");
            Point pt = tileBorder.TranslatePoint(new Point(tileBorder.Bounds.Width / 2, tileBorder.Bounds.Height / 2), splitWin) ?? new Point(100, 100);
            splitWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            splitWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            splitWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            splitWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            splitWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.True(splitVm.IsZoomOpen, $"[{locale}] Compact Split zoom must open.");
            AssertDimension(splitWin.Width, 880.0, $"[{locale}] Compact Split zoom Width must expand to 880.");
            AssertDimension(splitWin.Height, 640.0, $"[{locale}] Compact Split zoom Height must expand to 640.");
            if (screen is not null)
            {
                int zoomCenterX = splitWin.Position.X + (int)Math.Round(splitWin.Width * scale) / 2;
                int zoomCenterY = splitWin.Position.Y + (int)Math.Round(splitWin.Height * scale) / 2;
                Assert.True(Math.Abs(zoomCenterX - origCenterX) <= 2 && Math.Abs(zoomCenterY - origCenterY) <= 2,
                    $"[{locale}] Compact Split zoom must preserve window center ({origCenterX},{origCenterY}), got ({zoomCenterX},{zoomCenterY}).");
            }
            AssertZoomOverlayWithinWindowBounds(splitWin, $"[{locale}] Compact Split");

            splitVm.ActiveZoomPreview?.Close();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AssertDimension(splitWin.Width, 680.0, $"[{locale}] Compact Split Width must restore to 680.");
            AssertDimension(splitWin.Height, 480.0, $"[{locale}] Compact Split Height must restore to 480.");
            if (screen is not null)
            {
                int restoredCenterX = splitWin.Position.X + (int)Math.Round(splitWin.Width * scale) / 2;
                int restoredCenterY = splitWin.Position.Y + (int)Math.Round(splitWin.Height * scale) / 2;
                Assert.True(Math.Abs(restoredCenterX - origCenterX) <= 2 && Math.Abs(restoredCenterY - origCenterY) <= 2,
                    $"[{locale}] Compact Split close must preserve window center ({origCenterX},{origCenterY}), got ({restoredCenterX},{restoredCenterY}).");
            }
        }
        finally { splitWin.Close(); }
    }

    private static void TestCompactPrintZoomLayout(string samplePdf, string locale)
    {
        // 2. CompactProgressWindow Print (760x620 -> 880x640 -> 760x620)
        var printVm = new CompactProgressViewModel(PrintPdfCmd, [samplePdf]);
        printVm.PreparePrintOptions();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (printVm.PrintPreview.CurrentSheet is null && DateTime.UtcNow < deadline)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(20);
        }
        var printWin = new CompactProgressWindow { DataContext = printVm, Width = 760, Height = 620 };
        printWin.Show();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            printWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            var sheet = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(printWin)
                .OfType<PrintSheetControl>().FirstOrDefault();
            if (sheet is not PrintSheetControl sheetCtrl) throw new InvalidOperationException($"[{locale}] Compact Print sheet must exist.");
            Point pt = sheetCtrl.TranslatePoint(new Point(sheetCtrl.Bounds.Width / 2, sheetCtrl.Bounds.Height / 2), printWin) ?? new Point(200, 200);
            printWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            printWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            printWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            printWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            printWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.True(printVm.IsZoomOpen, $"[{locale}] Compact Print zoom must open.");
            AssertDimension(printWin.Width, 880.0, $"[{locale}] Compact Print zoom Width must expand to 880.");
            AssertDimension(printWin.Height, 640.0, $"[{locale}] Compact Print zoom Height must expand to 640.");
            AssertZoomOverlayWithinWindowBounds(printWin, $"[{locale}] Compact Print");

            printVm.ActiveZoomPreview?.Close();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AssertDimension(printWin.Width, 760.0, $"[{locale}] Compact Print Width must restore to 760.");
            AssertDimension(printWin.Height, 620.0, $"[{locale}] Compact Print Height must restore to 620.");
        }
        finally { printWin.Close(); }
    }

    private static void TestMainWindowZoomLayout(string samplePdf, string locale, string cmd)
    {
        // 3. MainWindow Split & Print (960x660)
        var mainVm = new MainWindowViewModel();
        var mainWin = new Views.MainWindow { DataContext = mainVm, Width = 960, Height = 660 };
        mainWin.Show();
        try
        {
            mainVm.CurrentPage = MainPage.Convert;
            mainVm.Convert.AddFiles([samplePdf]);
            var action = mainVm.Convert.AvailableActions.FirstOrDefault(a => a.Command == cmd);
            Assert.True(action is not null, $"[{locale}] {cmd} action must be available.");
            mainVm.Convert.SelectAction(action!);

            var waitDeadline = DateTime.UtcNow.AddSeconds(5);
            while ((cmd == SplitPdfCmd ? mainVm.Convert.Split.Pages.Count < 2 : mainVm.Convert.PrintPreview.CurrentSheet is null)
                   && DateTime.UtcNow < waitDeadline)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                System.Threading.Thread.Sleep(20);
            }
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            mainWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Control? target = cmd == SplitPdfCmd
                ? Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(mainWin).OfType<Border>().FirstOrDefault(b => b.DataContext is SplitPageViewModel)
                : Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(mainWin).OfType<PrintSheetControl>().FirstOrDefault();
            if (target is not Control targetCtrl) throw new InvalidOperationException($"[{locale}] MainWindow {cmd} target must exist.");
            Point pt = targetCtrl.TranslatePoint(new Point(targetCtrl.Bounds.Width / 2, targetCtrl.Bounds.Height / 2), mainWin) ?? new Point(200, 200);
            mainWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            mainWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            mainWin.MouseDown(pt, MouseButton.Left, RawInputModifiers.None);
            mainWin.MouseUp(pt, MouseButton.Left, RawInputModifiers.None);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            mainWin.UpdateLayout();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            Assert.True(mainVm.Convert.IsZoomPreviewOpen, $"[{locale}] MainWindow {cmd} zoom must open.");
            AssertZoomOverlayWithinWindowBounds(mainWin, $"[{locale}] MainWindow {cmd}");

            mainVm.Convert.ActiveZoomPreview?.Close();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.True(!mainVm.Convert.IsZoomPreviewOpen, $"[{locale}] MainWindow {cmd} zoom must close.");
        }
        finally { mainWin.Close(); }
    }

    private static void AssertZoomOverlayWithinWindowBounds(Window win, string context)
    {
        var overlay = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win)
            .OfType<ZoomPreviewOverlay>()
            .FirstOrDefault(o => o.IsEffectivelyVisible);
        if (overlay is not ZoomPreviewOverlay zoomOverlay) throw new InvalidOperationException($"{context}: Visible ZoomPreviewOverlay must exist.");

        Point topLeft = zoomOverlay.TranslatePoint(new Point(0, 0), win) ?? new Point(-1, -1);
        double leftMargin = topLeft.X;
        double rightMargin = win.Bounds.Width - (topLeft.X + zoomOverlay.Bounds.Width);
        Assert.True(leftMargin >= -0.5, $"{context}: Left margin ({leftMargin:F1}) must be >= 0.");
        Assert.True(rightMargin >= -0.5, $"{context}: Right margin ({rightMargin:F1}) must be >= 0.");
        Assert.True(Math.Abs(leftMargin - rightMargin) <= 1.5,
            $"{context}: Left ({leftMargin:F1}) and right ({rightMargin:F1}) margins must be equal.");

        var toolbarGrid = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(overlay)
            .OfType<Grid>().FirstOrDefault(g => g.Name == "ToolbarGrid");
        Assert.True(toolbarGrid is not null, $"{context}: ToolbarGrid must exist.");
        foreach (Control child in toolbarGrid!.Children)
        {
            if (!child.IsEffectivelyVisible || child.Bounds.Width <= 0) continue;
            Point p0 = child.TranslatePoint(new Point(0, 0), win) ?? new Point(-1, -1);
            Point p1 = child.TranslatePoint(new Point(child.Bounds.Width, child.Bounds.Height), win) ?? new Point(-1, -1);
            Assert.True(p0.X >= -0.5 && p0.Y >= -0.5 && p1.X <= win.Bounds.Width + 0.5 && p1.Y <= win.Bounds.Height + 0.5,
                $"{context}: Toolbar control {child.GetType().Name} out of bounds ({p0.X:F1},{p0.Y:F1}..{p1.X:F1},{p1.Y:F1}) vs window ({win.Bounds.Width}x{win.Bounds.Height}).");
        }

        var bottomGrid = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(overlay)
            .OfType<Grid>().LastOrDefault();
        if (bottomGrid is not null && bottomGrid.IsEffectivelyVisible)
        {
            Point bp0 = bottomGrid.TranslatePoint(new Point(0, 0), win) ?? new Point(-1, -1);
            Point bp1 = bottomGrid.TranslatePoint(new Point(bottomGrid.Bounds.Width, bottomGrid.Bounds.Height), win) ?? new Point(-1, -1);
            Assert.True(bp0.X >= -0.5 && bp0.Y >= -0.5 && bp1.X <= win.Bounds.Width + 0.5 && bp1.Y <= win.Bounds.Height + 0.5,
                $"{context}: Bottom hint bar out of bounds ({bp0.X:F1},{bp0.Y:F1}..{bp1.X:F1},{bp1.Y:F1}) vs window ({win.Bounds.Width}x{win.Bounds.Height}).");
        }
    }
}
