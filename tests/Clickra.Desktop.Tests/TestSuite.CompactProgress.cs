using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.HistoryTasks.Presentation;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.ViewModels;
using SkiaSharp;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterCompactProgressTests(TestRunner runner)
    {
        runner.Run("Batch 2 compact: pdf2img succeeds, emits valid PNG, and requests auto-close", TestCompactProgressPdfToImageAndAutoClose);
        runner.Run("Batch 2 compact: corrupted PDF transitions to HasFailed without auto-close", TestCompactProgressFailureAndNoAutoClose);
        runner.Run("Batch 2 compact: password-protected PDFs support wrong-then-right unlock and skip", TestCompactProgressPasswordSkipAndRetry);
        runner.Run("Batch 2 compact: print options 760x620, split confirm execution, and cancel history", TestCompactProgressOptionsConfirmAndCancel);
        runner.Run("Batch 2 compact: pdf2img options lifecycle, format selection, and output content validation", TestCompactProgressPdfToImageOptionsAndFormats);
        runner.Run("Compact progress: Stop button text is horizontally centered across all 5 locales in Processing and Waiting states", TestCompactStopButtonCenteredAllLocales);
        runner.Run("Compact progress: terminated wording covers 3 cases across all 5 locales without overlap", TestCompactTerminatedWordingAndBoundsAllLocales);
    }

    private static void TestCompactProgressPdfToImageAndAutoClose()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b2_cpdf2img_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, "slides.pdf"), pages: 1);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new CompactProgressViewModel(PdfToImageCommand, [pdfPath]);
                bool autoCloseRequested = false;
                vm.SucceededAutoCloseRequested += (_, _) => autoCloseRequested = true;

                Assert.True(vm.IsProcessing, "Initial compact state must be Processing.");
                await vm.StartAsync();

                Assert.Equal(CompactWindowState.Succeeded, vm.State);
                Assert.True(vm.IsSucceeded && vm.HasSucceededOutputs && vm.SucceededCount == 1,
                    "Succeeded compact run must report Succeeded state and 1 output.");
                Assert.True(autoCloseRequested, "Succeeded compact run without notices must request auto-close.");
                Assert.True(vm.ShowAutoCloseHint, "ShowAutoCloseHint must be true when pointer is not hovered.");

                vm.IsPointerHovered = true;
                Assert.True(!vm.ShowAutoCloseHint, "ShowAutoCloseHint must pause while pointer is hovered.");
                vm.IsPointerHovered = false;
                Assert.True(vm.ShowAutoCloseHint, "ShowAutoCloseHint must resume after pointer leaves.");

                string[] pngs = Directory.GetFiles(outDir, "*.png", SearchOption.AllDirectories);
                Assert.Equal(1, pngs.Length);
                AssertValidDecodedImage(pngs[0], SKEncodedImageFormat.Png);
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestCompactProgressFailureAndNoAutoClose()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b2_cfail_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string badPdf = Path.Combine(dir, "broken.pdf");
        File.WriteAllText(badPdf, "not a pdf");

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new CompactProgressViewModel(CompressPdfCommand, [badPdf]);
                bool autoCloseRequested = false;
                vm.SucceededAutoCloseRequested += (_, _) => autoCloseRequested = true;

                await vm.StartAsync();

                Assert.Equal(CompactWindowState.HasFailed, vm.State);
                Assert.True(vm.IsHasFailed && vm.IsFailedOutcome && !vm.IsStoppedOutcome,
                    "Corrupted PDF must end in HasFailed outcome.");
                Assert.True(vm.HasHighlightFile && vm.HighlightReason.Length > 0,
                    "HasFailed must surface highlight filename and failure reason.");
                Assert.True(!autoCloseRequested, "Failed compact run must not request auto-close.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestCompactProgressPasswordSkipAndRetry()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b2_cpwd_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string locked1 = CreateValidPdf(Path.Combine(dir, "locked1.pdf"), pages: 1, userPassword: SampleUnlockCode);
        string locked2 = CreateValidPdf(Path.Combine(dir, "locked2.pdf"), pages: 1, userPassword: SampleUnlockCode + "-2");

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new CompactProgressViewModel(CompressPdfCommand, [locked1, locked2]);
                int promptCount = 0;
                vm.PasswordPromptOpened += (_, _) => promptCount++;

                System.Threading.Tasks.Task runTask = vm.StartAsync();

                // Prompt 1: wrong password -> error, then right password -> unlocks
                await WaitUntilAsync(() => promptCount >= 1 && vm.IsNeedsPassword, ct);
                Assert.True(vm.CanSkipPassword, "CanSkipPassword must be true when 2+ protected files exist.");
                vm.PasswordInput = "wrong-password";
                vm.SubmitPassword();

                await WaitUntilAsync(() => promptCount >= 2 && vm.HasPasswordError, ct);
                vm.PasswordInput = SampleUnlockCode;
                vm.SubmitPassword();

                // Prompt 2: skip second file
                await WaitUntilAsync(() => promptCount >= 3 && vm.IsNeedsPassword, ct);
                vm.SkipPassword();

                await runTask;

                Assert.Equal(CompactWindowState.HasSkipped, vm.State);
                Assert.True(vm.IsHasSkipped, "Skipping a password-protected file must end in HasSkipped.");
                IReadOnlyList<string> skipped = vm.GetSkippedFiles();
                Assert.Equal(1, skipped.Count);
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestCompactProgressOptionsConfirmAndCancel()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b2_copts_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, "book.pdf"), pages: 2);
        string mdPath = Path.Combine(dir, "note.md");
        File.WriteAllText(mdPath, "# Hello");

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                int initialHistoryCount = HistoryFeed.Load(SettingsController.Language, completedLimit: 100).Items.Count;

                // 1. Print options (760x620) + CancelOptions
                var printVm = new CompactProgressViewModel("print-pdf", [pdfPath]);
                printVm.PreparePrintOptions();
                Assert.True(printVm.IsOptions && printVm.IsPrintOptions, "Print options must open in Options state.");
                AssertDimension(printVm.ExpandedWidth, 760.0, "Print ExpandedWidth must be 760.");
                AssertDimension(printVm.ExpandedHeight, 620.0, "Print ExpandedHeight must be 620.");
                await WaitUntilAsync(() => printVm.Options is { IsLoadingPrinters: false }, ct);
                AssertCancelLeavesNoSideEffects(printVm, outDir, initialHistoryCount);

                // 2. Batch-rename options (720x520) + CancelOptions
                var renameVm = new CompactProgressViewModel("batch-rename", [mdPath]);
                renameVm.PrepareBatchRenameOptions();
                AssertDimension(renameVm.ExpandedWidth, 720.0, "Rename ExpandedWidth must be 720.");
                AssertDimension(renameVm.ExpandedHeight, 520.0, "Rename ExpandedHeight must be 520.");
                renameVm.Rename!.UseAffix = true;
                renameVm.Rename.Prefix = "cancelled_";
                AssertCancelLeavesNoSideEffects(renameVm, outDir, initialHistoryCount);
                Assert.True(File.Exists(mdPath), "Cancelled batch-rename must leave original file untouched.");

                // 3. Markdown options (720x500) + CancelOptions
                var mdVm = new CompactProgressViewModel("md2pdf", [mdPath]);
                mdVm.PrepareMarkdownOptions();
                AssertDimension(mdVm.ExpandedWidth, 720.0, "Markdown ExpandedWidth must be 720.");
                AssertDimension(mdVm.ExpandedHeight, 500.0, "Markdown ExpandedHeight must be 500.");
                AssertCancelLeavesNoSideEffects(mdVm, outDir, initialHistoryCount);

                // 4. Split options (680x480) + CancelOptions, then ConfirmOptions executes and produces 2 PDFs
                var cancelSplitVm = new CompactProgressViewModel("split-pdf", [pdfPath]);
                cancelSplitVm.PrepareSplitOptions();
                await WaitUntilAsync(() => cancelSplitVm.Split is { TotalPages: 2 }, ct);
                AssertDimension(cancelSplitVm.ExpandedWidth, 680.0, "Split ExpandedWidth must be 680.");
                AssertDimension(cancelSplitVm.ExpandedHeight, 480.0, "Split ExpandedHeight must be 480.");
                try
                {
                    AssertCancelLeavesNoSideEffects(cancelSplitVm, outDir, initialHistoryCount);
                }
                finally
                {
                    cancelSplitVm.Split?.DisposeThumbnails();
                }

                var splitVm = new CompactProgressViewModel("split-pdf", [pdfPath]);
                splitVm.PrepareSplitOptions();
                await WaitUntilAsync(() => splitVm.Split is { TotalPages: 2 }, ct);
                splitVm.Split!.Mode = 2;
                splitVm.Split.PagesPerPart = 1;
                Assert.True(splitVm.CanStartOptions, "Split with 1 page/part must be ready.");

                bool confirmed = false;
                splitVm.OptionsConfirmed += (_, _) => confirmed = true;
                splitVm.ConfirmOptions();
                Assert.True(confirmed, "ConfirmOptions must raise OptionsConfirmed.");

                await WaitUntilAsync(() => splitVm.IsSucceeded, ct);
                Assert.True(Directory.GetFiles(outDir, PdfSearchPattern, SearchOption.AllDirectories).Length >= 2,
                    "Confirmed split-pdf must produce 2 split PDFs.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void AssertCancelLeavesNoSideEffects(CompactProgressViewModel vm, string outDir, int initialHistoryCount)
    {
        bool cancelled = false;
        vm.OptionsCancelled += (_, _) => cancelled = true;
        vm.CancelOptions();
        Assert.True(cancelled && vm.IsOptions, "CancelOptions must raise OptionsCancelled without leaving Options state.");
        Assert.Equal(0, Directory.GetFiles(outDir).Length);
        Assert.Equal(initialHistoryCount, HistoryFeed.Load(SettingsController.Language, completedLimit: 100).Items.Count);
    }

    private static void TestCompactProgressPdfToImageOptionsAndFormats()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_cpdf2img_opts_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, "document.pdf"), pages: 2);

        var prevOut = SettingsController.OutputDirectory;
        string prevFmt = SettingsController.PdfToImageFormat;
        int prevDpi = SettingsController.PdfToImageDpi;
        bool prevStitch = SettingsController.PdfToImageStitch;

        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);

            // 1. Verify ConvertCommandMetadata & QuietContextMenuRunner entry points
            Assert.True(ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(PdfToImageCommand),
                "pdf2img must require options before context menu execution.");
            var startup = new StartupArguments(true, PdfToImageCommand, true, [pdfPath]);
            Assert.True(!QuietContextMenuRunner.ShouldRunHeadless(startup, quietSetting: true),
                "pdf2img must never run headless in context-menu mode.");

            RunOnUiThread(async ct =>
            {
                // 2. PreparePdfToImageOptions sets 560x360 and initializes from saved settings
                SettingsController.PdfToImageFormat = "png";
                SettingsController.PdfToImageDpi = 150;
                SettingsController.PdfToImageStitch = false;

                var vm = new CompactProgressViewModel(PdfToImageCommand, [pdfPath]);
                vm.PreparePdfToImageOptions();

                Assert.True(vm.IsOptions, "Must enter Options state.");
                Assert.True(vm.IsPdfToImageOptions, "Must report IsPdfToImageOptions == true.");
                AssertDimension(vm.ExpandedWidth, 620.0, "ExpandedWidth must be 620.");
                AssertDimension(vm.ExpandedHeight, 420.0, "ExpandedHeight must be 420.");
                Assert.True(vm.Options is not null, "ActionOptionsViewModel must be initialized.");
                Assert.True(vm.CanStartOptions, "CanStartOptions must be true.");
                Assert.Equal(0, vm.Options!.PdfImageFormatIndex); // 0 is PNG

                // 3. Select JPG, ConfirmOptions, verify execution and output
                vm.Options.PdfImageFormatIndex = 1; // JPG
                vm.ConfirmOptions();

                await WaitUntilAsync(() => vm.IsSucceeded, ct);
                Assert.Equal("jpg", SettingsController.PdfToImageFormat);

                string[] jpgs = Directory.GetFiles(outDir, "*.jpg", SearchOption.AllDirectories);
                Assert.Equal(2, jpgs.Length);
                foreach (string jpg in jpgs)
                {
                    byte[] bytes = File.ReadAllBytes(jpg);
                    Assert.True(bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
                        $"File {jpg} must have JPEG SOI magic bytes.");
                    AssertValidDecodedImage(jpg, SKEncodedImageFormat.Jpeg);
                }

                // 4. Run second time: default is now saved JPG, switch to WebP
                string outDir2 = Path.Combine(dir, "out2");
                Directory.CreateDirectory(outDir2);
                SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir2);

                var vm2 = new CompactProgressViewModel(PdfToImageCommand, [pdfPath]);
                vm2.PreparePdfToImageOptions();
                Assert.Equal(1, vm2.Options!.PdfImageFormatIndex); // Verified saved default is JPG!

                vm2.Options.PdfImageFormatIndex = 2; // WebP
                vm2.ConfirmOptions();

                await WaitUntilAsync(() => vm2.IsSucceeded, ct);
                Assert.Equal("webp", SettingsController.PdfToImageFormat);

                string[] webps = Directory.GetFiles(outDir2, "*.webp", SearchOption.AllDirectories);
                Assert.Equal(2, webps.Length);
                foreach (string webp in webps)
                {
                    byte[] bytes = File.ReadAllBytes(webp);
                    Assert.True(bytes.Length >= 12 &&
                        bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F' &&
                        bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P',
                        $"File {webp} must have WebP RIFF/WEBP magic bytes.");
                    AssertValidDecodedImage(webp, SKEncodedImageFormat.Webp);
                }
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            SettingsController.PdfToImageFormat = prevFmt;
            SettingsController.PdfToImageDpi = prevDpi;
            SettingsController.PdfToImageStitch = prevStitch;
            TryDeleteDir(dir);
        }
    }

    private static void TestCompactStopButtonCenteredAllLocales()
    {
        string[] locales = ["zh-TW", "zh-CN", "en", "ja", "ko"];
        var prevLang = SettingsController.Language;
        try
        {
            RunOnUiThread(async _ =>
            {
                foreach (string locale in locales)
                {
                    SettingsController.Language = locale;

                    var vm = new CompactProgressViewModel(CompressPdfCommand, ["sample.pdf"]);
                    var win = new Clickra.Desktop.Views.CompactProgressWindow { DataContext = vm };
                    try
                    {
                        win.Show();
                        win.UpdateLayout();

                        string expectedStop = Clickra.Desktop.L10n.Strings.T("ui_common_stop");
                        var stopButtons = new List<Avalonia.Controls.Button>();
                        foreach (var node in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win))
                        {
                            if (node is Avalonia.Controls.Button b && b.Content as string == expectedStop)
                            {
                                stopButtons.Add(b);
                            }
                        }

                        // CompactProgressWindow has two Stop buttons: Processing and WaitingForEngine.
                        Assert.Equal(2, stopButtons.Count);

                        for (int i = 0; i < stopButtons.Count; i++)
                        {
                            var stopBtn = stopButtons[i];
                            // Make sure the containing state panel is visible so layout measures/arranges it.
                            Avalonia.Controls.Control? cur = stopBtn;
                            while (cur != null && cur != win)
                            {
                                if (!cur.IsVisible) cur.IsVisible = true;
                                cur = cur.Parent as Avalonia.Controls.Control;
                            }
                            win.UpdateLayout();

                            Avalonia.Controls.Presenters.ContentPresenter? presenter = null;
                            foreach (var d in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(stopBtn))
                            {
                                if (d is Avalonia.Controls.Presenters.ContentPresenter cp && cp.Name == "PART_ContentPresenter")
                                {
                                    presenter = cp;
                                    break;
                                }
                            }
                            Assert.True(presenter != null, $"ContentPresenter not found for locale {locale}, button #{i}.");
                            Assert.Equal(Avalonia.Layout.HorizontalAlignment.Center, stopBtn.HorizontalContentAlignment);

                            double btnCenter = stopBtn.Bounds.Width / 2.0;
                            Avalonia.Point? origin = presenter!.TranslatePoint(new Avalonia.Point(0, 0), stopBtn);
                            Assert.True(origin.HasValue, $"TranslatePoint returned null for locale {locale}, button #{i}.");
                            double contentCenter = origin!.Value.X + presenter!.Bounds.Width / 2.0;
                            double diff = Math.Abs(btnCenter - contentCenter);
                            Assert.True(diff <= 1.0,
                                $"Stop button text not centered for locale {locale}, button #{i}: btnCenter={btnCenter:F2}, contentCenter={contentCenter:F2}, diff={diff:F2}");
                        }
                    }
                    finally
                    {
                        win.Close();
                    }
                }
                await System.Threading.Tasks.Task.CompletedTask;
            });
        }
        finally
        {
            SettingsController.Language = prevLang;
        }
    }

    private static void TestCompactTerminatedWordingAndBoundsAllLocales()
    {
        string[] locales = ["zh-TW", "zh-CN", "en", "ja", "ko"];
        var prevLang = SettingsController.Language;
        try
        {
            RunOnUiThread(async _ =>
            {
                foreach (string locale in locales)
                {
                    SettingsController.Language = locale;
                    string btn = Clickra.Desktop.L10n.Strings.T("ui_common_stop");
                    string title = Clickra.Desktop.L10n.Strings.T("ui_run_stopped");
                    string hist = Clickra.Desktop.L10n.Strings.T("ui_history_row_stopped");
                    string single = Clickra.Desktop.L10n.Strings.T("ui_run_stopped_summary_single");
                    string partial2 = Clickra.Desktop.L10n.Strings.F("ui_run_stopped_summary", ("done", 12), ("left", 34));
                    string partial3 = Clickra.Desktop.L10n.Strings.F("ui_run_stopped_summary", ("done", 123), ("left", 456));
                    string none2 = Clickra.Desktop.L10n.Strings.F("ui_run_stopped_summary_none", ("left", 34));
                    string none3 = Clickra.Desktop.L10n.Strings.F("ui_run_stopped_summary_none", ("left", 456));

                    Assert.True(!string.IsNullOrWhiteSpace(btn), $"[{locale}] ui_common_stop must be non-empty.");
                    Assert.True(!string.IsNullOrWhiteSpace(title), $"[{locale}] ui_run_stopped must be non-empty.");
                    Assert.Equal(title, hist, $"[{locale}] History status must match run stopped title.");
                    Assert.True(!string.IsNullOrWhiteSpace(single), $"[{locale}] single summary must be non-empty.");
                    Assert.True(partial2.Contains("12") && partial2.Contains("34"), $"[{locale}] partial2 must include counts.");
                    Assert.True(partial3.Contains("123") && partial3.Contains("456"), $"[{locale}] partial3 must include counts.");
                    Assert.True(none2.Contains("34") && none3.Contains("456"), $"[{locale}] none summaries must include left counts.");
                    Assert.True(single != none2 && single != partial2 && partial2 != none2, $"[{locale}] All 3 summaries must be distinct.");

                    var vm = new CompactProgressViewModel(CompressPdfCommand, ["sample.pdf"]);
                    var win = new Clickra.Desktop.Views.CompactProgressWindow { DataContext = vm, Width = 440, Height = 200 };
                    try
                    {
                        win.Show();
                        foreach (string detail in new[] { single, partial2, partial3, none2, none3 })
                        {
                            vm.Execution.ResultSummary = title;
                            vm.Execution.ResultDetail = detail;
                            win.UpdateLayout();

                            // Verify text blocks inside the 440x200 compact window do not exceed window bounds.
                            foreach (var node in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(win))
                            {
                                if (node is Avalonia.Controls.TextBlock tb && tb.IsEffectivelyVisible &&
                                    (tb.Text == title || tb.Text == detail))
                                {
                                    Avalonia.Point? origin = tb.TranslatePoint(new Avalonia.Point(0, 0), win);
                                    Assert.True(origin.HasValue, $"[{locale}] TextBlock origin null.");
                                    double bottom = origin!.Value.Y + tb.Bounds.Height;
                                    Assert.True(origin.Value.X >= 0 && origin.Value.X + tb.Bounds.Width <= win.Bounds.Width + 1.0,
                                        $"[{locale}] TextBlock overflows horizontally in 440x200: x={origin.Value.X:F1}, w={tb.Bounds.Width:F1}, winW={win.Bounds.Width:F1}");
                                    Assert.True(origin.Value.Y >= 0 && bottom <= win.Bounds.Height + 1.0,
                                        $"[{locale}] TextBlock overflows vertically in 440x200: bottom={bottom:F1}, winH={win.Bounds.Height:F1}");
                                }
                            }
                        }
                    }
                    finally
                    {
                        win.Close();
                    }
                }
                await System.Threading.Tasks.Task.CompletedTask;
            });
        }
        finally
        {
            SettingsController.Language = prevLang;
        }
    }
}
