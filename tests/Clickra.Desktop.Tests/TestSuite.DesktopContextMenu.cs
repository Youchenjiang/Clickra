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

    private static void TestCompactOptionsStateAndBatchRename()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException("Repository root not found.");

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
        AssertDimension(vm.ExpandedWidth, 560.0, "ExpandedWidth must be 560.");
        AssertDimension(vm.ExpandedHeight, 360.0, "ExpandedHeight must be 360.");
        Assert.True(vm.CanStartOptions, "CanStartOptions must be true by default.");

        bool cancelled = false;
        vm.OptionsCancelled += (_, _) => cancelled = true;
        vm.CancelOptions();
        Assert.True(cancelled, "CancelOptions must raise OptionsCancelled.");
        Assert.True(vm.IsOptions, "CancelOptions must not transition into Processing.");
    }

    private static void AssertDimension(double actual, double expected, string message) =>
        Assert.True(Math.Abs(actual - expected) < 0.001, message);
}
