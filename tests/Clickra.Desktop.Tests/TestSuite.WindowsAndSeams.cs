using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Clickra.Core.Application;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Core.Storage;
using Clickra.Desktop.ViewModels;
using SkiaSharp;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string PdfToImageCommand = "pdf2img";
    private const string ImgToJpgCommand = "img-to-jpg";
    private const string ImgToHeicCommand = "img-to-heic";

    public static void RegisterWindowsAndSeamTests(TestRunner runner)
    {
        runner.RunGuard("Windows target: Clickra.Desktop and Clickra.Core resolve to Windows SDK target", TestWindowsTargetResolved);
        runner.Run("Windows target: SplitWorkspaceViewModel renders real PDF page thumbnails", TestSplitWorkspaceRendersRealPdfThumbnails);
        runner.Run("Windows target: pdf2img executes through ConvertViewModel and produces PNG outputs", TestPdfToImageThroughConvertViewModel);
        runner.Run("Windows target: PrintPreviewViewModel plans sheets and renders real PDF thumbnails", TestPrintPreviewRendersRealPdfThumbnails);
        runner.Run("Windows target: WIC image conversion (img-to-jpg and img-to-heic) executes through ConvertViewModel", TestWicImageConversionThroughConvertViewModel);
        runner.Run("Seam: completion banner auto-dismisses after injected 10-second timer fires", TestCompletionBannerAutoDismissSeam);
        runner.Run("Seam: ConvertViewModel prioritize yields running job and resumes after priority job finishes", TestConvertViewModelPrioritizeWithGatedBackend);
    }

    private static void TestWindowsTargetResolved()
    {
        string corePlatform = typeof(ClickraLog).Assembly
            .GetCustomAttribute<TargetPlatformAttribute>()?.PlatformName ?? "";
        string desktopPlatform = typeof(ConvertViewModel).Assembly
            .GetCustomAttribute<TargetPlatformAttribute>()?.PlatformName ?? "";

        Assert.True(corePlatform.StartsWith("Windows", StringComparison.OrdinalIgnoreCase),
            $"Clickra.Core must resolve to Windows target, got '{corePlatform}'.");
        Assert.True(desktopPlatform.StartsWith("Windows", StringComparison.OrdinalIgnoreCase),
            $"Clickra.Desktop must resolve to Windows target, got '{desktopPlatform}'.");
    }

    private static void TestSplitWorkspaceRendersRealPdfThumbnails()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_wt_split_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, SamplePdfName), pages: 2);

        try
        {
            RunOnUiThread(async ct =>
            {
                var split = new SplitWorkspaceViewModel();
                split.SetFiles([pdfPath]);

                Assert.Equal(2, split.TotalPages);
                Assert.Equal(2, split.Pages.Count);

                await WaitUntilAsync(() => split.Pages.All(p => p.HasThumbnail), ct);

                foreach (SplitPageViewModel page in split.Pages)
                {
                    Assert.True(page.Thumbnail is not null, $"Page {page.Number} must have a rendered thumbnail.");
                    Assert.True(page.Thumbnail!.Size.Width > 0 && page.Thumbnail.Size.Height > 0,
                        $"Page {page.Number} thumbnail dimensions must be positive.");
                    Assert.True(page.TileWidth >= 60 && page.TileWidth <= 192,
                        $"Page {page.Number} TileWidth must stay within [60, 192], got {page.TileWidth}.");
                }
            });
        }
        finally
        {
            TryDeleteDir(dir);
        }
    }

    private static void TestPdfToImageThroughConvertViewModel()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_wt_pdf2img_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, "slides.pdf"), pages: 2);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new ConvertViewModel();
                vm.AddFiles([pdfPath]);
                SelectCommand(vm, PdfToImageCommand);
                Assert.True(vm.CanStart, "ConvertViewModel must allow starting pdf2img.");

                await vm.StartConversionAsync();
                await WaitUntilAsync(() => vm.State == ConvertWorkflowState.Completed && !vm.HasActiveQueueJobs, ct);

                string[] pngs = Directory.GetFiles(outDir, "*.png", SearchOption.AllDirectories);
                Assert.Equal(2, pngs.Length);
                foreach (string png in pngs)
                {
                    Assert.True(new FileInfo(png).Length > 0, $"Rendered PNG must be non-empty: {png}");
                }
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestPrintPreviewRendersRealPdfThumbnails()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_wt_print_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, "handout.pdf"), pages: 2);

        try
        {
            RunOnUiThread(async ct =>
            {
                var options = new ActionOptionsViewModel();
                var preview = new PrintPreviewViewModel();
                preview.Update([pdfPath], options);

                await WaitUntilAsync(() => preview.SheetCount == 2 && preview.CurrentSheet is not null, ct);
                Assert.Equal(2, preview.SheetCount);

                await WaitUntilAsync(() =>
                    preview.CurrentSheet?.Cells.Count > 0 &&
                    preview.CurrentSheet.Cells[0].Thumbnail is not null, ct);

                Avalonia.Media.IImage thumb = preview.CurrentSheet!.Cells[0].Thumbnail!;
                Assert.True(thumb.Size.Width > 0 && thumb.Size.Height > 0,
                    "Print preview cell thumbnail must have positive rendered dimensions.");
            });
        }
        finally
        {
            TryDeleteDir(dir);
        }
    }

    private static void TestWicImageConversionThroughConvertViewModel()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_wt_wic_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string pngPath = CreateSamplePng(Path.Combine(dir, "photo.png"));

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new ConvertViewModel();
                vm.AddFiles([pngPath]);
                SelectCommand(vm, "img-to-png");
                vm.Options.SetImageFormatFromCommand(ImgToJpgCommand);
                await vm.StartConversionAsync();

                await WaitUntilAsync(() => vm.State == ConvertWorkflowState.Completed && !vm.HasActiveQueueJobs, ct);
                string[] jpgs = Directory.GetFiles(outDir, "*.jpg", SearchOption.AllDirectories);
                Assert.True(jpgs.Length == 1 && new FileInfo(jpgs[0]).Length > 0,
                    "WIC img-to-jpg must produce one non-empty JPEG output.");

                // Exercise img-to-heic WIC path: succeeds if HEIF/HEVC extension is installed, or fails cleanly without crashing.
                var heicVm = new ConvertViewModel();
                heicVm.AddFiles([pngPath]);
                SelectCommand(heicVm, "img-to-png");
                heicVm.Options.SetImageFormatFromCommand(ImgToHeicCommand);
                await heicVm.StartConversionAsync();

                await WaitUntilAsync(() => heicVm.State == ConvertWorkflowState.Completed && !heicVm.HasActiveQueueJobs, ct);
                Assert.True(heicVm.Execution.ResultItems.Count == 1,
                    "img-to-heic must record exactly one result item (success or clean codec error).");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestCompletionBannerAutoDismissSeam()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_seam_dismiss_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string pdfPath = CreateValidPdf(Path.Combine(dir, SamplePdfName), pages: 1);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                TimeSpan? capturedDelay = null;
                Action? fireAutoDismiss = null;

                var vm = new ConvertViewModel(
                    sharedExecution: null,
                    scheduleAutoDismiss: (delay, callback) =>
                    {
                        capturedDelay = delay;
                        fireAutoDismiss = callback;
                    });

                vm.AddFiles([pdfPath]);
                SelectCommand(vm, CompressPdfCommand);
                await vm.StartConversionAsync();

                await WaitUntilAsync(() => fireAutoDismiss is not null && !vm.HasActiveQueueJobs, ct);

                Assert.Equal(TimeSpan.FromSeconds(10), capturedDelay!.Value);
                Assert.Equal(1, vm.QueueItems.Count);
                Assert.True(vm.QueueItems[0].IsCompleted, "Banner item must be completed before auto-dismiss fires.");

                fireAutoDismiss!();
                Assert.Equal(0, vm.QueueItems.Count);
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestConvertViewModelPrioritizeWithGatedBackend()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_seam_prio_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string f1a = CreateValidPdf(Path.Combine(dir, "j1a.pdf"), pages: 1);
        string f1b = CreateValidPdf(Path.Combine(dir, "j1b.pdf"), pages: 1);
        string f2a = CreateValidPdf(Path.Combine(dir, "j2a.pdf"), pages: 1);
        string f2b = CreateValidPdf(Path.Combine(dir, "j2b.pdf"), pages: 1);
        string f3a = CreateValidPdf(Path.Combine(dir, "j3a.pdf"), pages: 1);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var gates = new List<GatedFakeBackend>();
                var vm = new ConvertViewModel(
                    sharedExecution: null,
                    scheduleAutoDismiss: (_, _) => { },
                    createExecutionBackend: () =>
                    {
                        var backend = new GatedFakeBackend();
                        lock (gates) gates.Add(backend);
                        return backend;
                    });

                // Start Job 1 (2 files) and Job 2 (2 files) — both run concurrently (cap = 2)
                vm.AddFiles([f1a, f1b]);
                SelectCommand(vm, CompressPdfCommand);
                await vm.StartConversionAsync();
                vm.ResetToStart();

                vm.AddFiles([f2a, f2b]);
                SelectCommand(vm, CompressPdfCommand);
                await vm.StartConversionAsync();
                vm.ResetToStart();

                // Queue Job 3 (1 file) — waits in queue
                vm.AddFiles([f3a]);
                SelectCommand(vm, CompressPdfCommand);
                await vm.StartConversionAsync();

                await WaitUntilAsync(() =>
                    vm.QueueItems.Count == 3 &&
                    gates.Count(g => g.IsWaitingAtGate) == 2 &&
                    vm.QueueItems[0].Session.CanPause &&
                    vm.QueueItems[1].Session.CanPause, ct);

                ConversionJobItemViewModel row1 = vm.QueueItems[0];
                ConversionJobItemViewModel row2 = vm.QueueItems[1];
                ConversionJobItemViewModel row3 = vm.QueueItems[2];

                Assert.True(row1.IsRunning && row2.IsRunning, "First two jobs must be running.");
                Assert.True(row3.IsQueued && row3.CanPrioritize, "Third job must be queued and prioritizable.");

                // Click "先做這個" on row3 while row1 & row2 are blocked on file 0
                row3.Prioritize();

                // Release file 0 on the two running backends so whichever was asked to yield parks before file 1
                foreach (GatedFakeBackend g in gates.Where(g => g.IsWaitingAtGate).ToList())
                {
                    g.ReleaseCurrentFile();
                }

                // row3 should now start running, while one of the earlier jobs yielded (Parked)
                using (var yieldCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    yieldCts.CancelAfter(TimeSpan.FromSeconds(5));
                    try
                    {
                        await WaitUntilAsync(() => row3.IsRunning && vm.QueueItems.Any(r => r.Entry.State == ConversionJobState.PausedYielded), yieldCts.Token);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        string states = string.Join(", ", vm.QueueItems.Select(q => $"{q.Entry.State}(pausedReq={q.Entry.PauseForYieldRequested})"));
                        throw new TimeoutException($"Timed out waiting for yield/prioritize. States=[{states}], gates={gates.Count}, waiting={gates.Count(g => g.IsWaitingAtGate)}");
                    }
                }
                Assert.True(row3.IsRunning, "Prioritized job 3 must start running after running job yields.");

                // Release job 3 and remaining files until all 3 jobs complete
                var drainDeadline = DateTime.UtcNow.AddSeconds(5);
                while (vm.HasActiveQueueJobs)
                {
                    if (DateTime.UtcNow > drainDeadline)
                    {
                        string states = string.Join(", ", vm.QueueItems.Select(q => $"{q.Entry.State}(idx={q.Entry.NextFileIndex})"));
                        throw new TimeoutException($"Timed out draining queue. States=[{states}], gates={gates.Count}, waiting={gates.Count(g => g.IsWaitingAtGate)}");
                    }
                    List<GatedFakeBackend> active;
                    lock (gates) active = gates.Where(g => g.IsWaitingAtGate).ToList();
                    foreach (GatedFakeBackend g in active)
                    {
                        g.ReleaseCurrentFile();
                    }
                    await Task.Delay(15, ct);
                }

                Assert.True(row1.IsCompleted && row2.IsCompleted && row3.IsCompleted,
                    "All three jobs (including the yielded-and-resumed job) must complete.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static string CreateSamplePng(string path)
    {
        using var surface = SKSurface.Create(new SKImageInfo(32, 24));
        surface.Canvas.Clear(SKColors.SteelBlue);
        using SKImage img = surface.Snapshot();
        using SKData data = img.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private sealed class GatedFakeBackend : IConversionExecutionBackend
    {
        private string _command = "";
        private string[] _files = [];
        private int _startIndex;
        private readonly object _gateLock = new();
        private TaskCompletionSource<bool>? _currentFileGate;

        public bool IsWaitingAtGate
        {
            get
            {
                lock (_gateLock)
                {
                    return _currentFileGate is { Task.IsCompleted: false };
                }
            }
        }

        public IReadOnlyList<string> Prepare(
            string command,
            string[] files,
            IReadOnlyDictionary<string, object>? options,
            string? existingTaskId,
            int resumeStartIndex,
            string? outputOverride)
        {
            _command = command;
            _files = files;
            _startIndex = resumeStartIndex;
            return files.Select(f => f + ".out").ToArray();
        }

        public async Task<ConversionExecutionPresentationResult> ExecutePreparedAsync(
            ConversionExecutionCallbacks callbacks,
            IProgress<TaskProgressReport> progress,
            CancellationToken cancellationToken)
        {
            string taskId = Guid.NewGuid().ToString("N");
            callbacks.TaskStarted?.Invoke(taskId);

            try
            {
                for (int i = _startIndex; i < _files.Length; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    callbacks.FileStarting?.Invoke(i);

                    TaskCompletionSource<bool> tcs;
                    lock (_gateLock)
                    {
                        tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        _currentFileGate = tcs;
                    }

                    using var reg = cancellationToken.Register(() => tcs.TrySetCanceled(cancellationToken));
                    await tcs.Task.ConfigureAwait(false);
                    progress.Report(new TaskProgressReport(i + 1, _files.Length, $"Done {i + 1}/{_files.Length}"));
                }

                return new ConversionExecutionPresentationResult(
                    ConversionExecutionPresentationStatus.Succeeded,
                    null,
                    taskId,
                    _files.Select(f => f + ".out").ToArray());
            }
            catch (ConversionParkedException ex)
            {
                return new ConversionExecutionPresentationResult(
                    ConversionExecutionPresentationStatus.Parked,
                    ex.Message,
                    taskId,
                    _files.Take(ex.NextFileIndex).Select(f => f + ".out").ToArray());
            }
        }

        public void ReleaseCurrentFile()
        {
            lock (_gateLock)
            {
                _currentFileGate?.TrySetResult(true);
            }
        }
    }
}
