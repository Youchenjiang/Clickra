using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;
using PdfSharp.Pdf;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string CompressPdfCommand = "compress-pdf";
    private const string PdfSearchPattern = "*.pdf";
    private const string SamplePdfName = "a.pdf";
    private const string SampleUnlockCode = "clickra-unlock-sample";

    public static void RegisterConvertFlowTests(TestRunner runner)
    {
        runner.Run("Convert flow: single compress-pdf stays on detail view and completes", TestSingleCompressPdfFlow);
        runner.Run("Convert flow: corrupted PDF fails cleanly with warning icon", TestCorruptedPdfFailureFlow);
        runner.Run("Convert flow: merge-pdf and split-pdf execute non-Windows Core flows", TestMergeAndSplitPdfFlow);
        runner.Run("Convert flow: starting second job returns to DropZone and keeps queue active", TestSecondJobReturnsHome);
        runner.Run("Convert flow: queued job keeps snapshotted output directory after settings change", TestConvertViewModelOutputDirectorySnapshot);
        runner.Run("Convert flow: password-protected PDF supports skip, wrong-then-right unlock, and stop", TestPasswordProtectedPdfFlow);
        runner.Run("Convert flow: ConversionJobItemViewModel exposes accurate row text and callbacks", TestJobItemPresentationAndActions);
        runner.Run("Convert flow: Stop cancels active ConversionExecutionSession cleanly", TestStopActiveExecutionSession);
    }

    private static void RunOnUiThread(Func<CancellationToken, Task> body, int timeoutMs = 30000)
    {
        using var cts = new CancellationTokenSource();
        Task? task = null;
        Dispatcher.UIThread.Post(() => task = body(cts.Token));

        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (task is null || !task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                cts.Cancel();
                var settleDeadline = DateTime.UtcNow.AddSeconds(2);
                while (task is not null && !task.IsCompleted && DateTime.UtcNow < settleDeadline)
                {
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(10);
                }
                throw new TimeoutException($"Timed out waiting for UI thread operation after {timeoutMs} ms.");
            }
            Thread.Sleep(10);
        }

        task.GetAwaiter().GetResult();
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, CancellationToken ct, int timeoutMs = 30000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!predicate())
        {
            ct.ThrowIfCancellationRequested();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Timed out waiting for condition after {timeoutMs} ms.");
            }
            await Task.Delay(15, ct);
        }
    }

    private static string CreateValidPdf(string path, int pages = 2, string? userPassword = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var doc = new PdfDocument();
        for (int i = 0; i < pages; i++)
        {
            doc.AddPage();
        }
        if (!string.IsNullOrEmpty(userPassword))
        {
            doc.SecuritySettings.UserPassword = userPassword;
            doc.SecuritySettings.OwnerPassword = userPassword + "_owner";
            doc.SecuritySettings.PermitPrint = false;
        }
        doc.Save(path);
        return path;
    }

    private static void SelectCommand(ConvertViewModel vm, string command)
    {
        ActionItemViewModel? action = vm.AvailableActions.FirstOrDefault(a =>
            string.Equals(a.Command, command, StringComparison.OrdinalIgnoreCase));
        Assert.True(action is not null, $"Action '{command}' must exist in AvailableActions.");
        vm.SelectAction(action!);
    }

    private static void TestSingleCompressPdfFlow()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_dt_compress_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string inputPdf = CreateValidPdf(Path.Combine(dir, "sample.pdf"), pages: 2);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new ConvertViewModel();
                Assert.Equal(ConvertWorkflowState.DropZone, vm.State);

                vm.AddFiles([inputPdf]);
                Assert.Equal(ConvertWorkflowState.ActionCatalog, vm.State);
                Assert.Equal(1, vm.SelectedFiles.Count);

                SelectCommand(vm, CompressPdfCommand);
                Assert.Equal(ConvertWorkflowState.ActionPage, vm.State);
                Assert.True(vm.CanStart, "CanStart must be true for compress-pdf with 1 PDF.");

                await vm.StartConversionAsync();
                Assert.Equal(ConvertWorkflowState.Executing, vm.State);
                Assert.Equal(1, vm.QueueItems.Count);

                ConversionJobItemViewModel job = vm.QueueItems[0];
                await WaitUntilAsync(() => job.IsCompleted, ct);

                Assert.Equal(ConvertWorkflowState.Completed, vm.State);
                Assert.True(job.Entry.Succeeded, $"compress-pdf should succeed, got summary='{job.Session.ResultSummary}' detail='{job.Session.ResultDetail}'");
                Assert.True(job.ShowCompletedSuccessIcon, "ShowCompletedSuccessIcon must be true.");
                Assert.True(Directory.GetFiles(outDir, PdfSearchPattern).Length >= 1, "Expected compressed PDF in output directory.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestCorruptedPdfFailureFlow()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_dt_corrupt_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string badPdf = Path.Combine(dir, "broken.pdf");
        File.WriteAllText(badPdf, "not a real pdf");

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new ConvertViewModel();
                vm.AddFiles([badPdf]);
                SelectCommand(vm, CompressPdfCommand);
                await vm.StartConversionAsync();

                ConversionJobItemViewModel job = vm.QueueItems[0];
                await WaitUntilAsync(() => job.IsCompleted, ct);

                Assert.Equal(ConvertWorkflowState.Completed, vm.State);
                Assert.True(!job.Entry.Succeeded, "Corrupted PDF must fail.");
                Assert.True(job.ShowCompletedWarningIcon, "ShowCompletedWarningIcon must be true on failure.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestMergeAndSplitPdfFlow()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_dt_mergesplit_" + Guid.NewGuid().ToString("N"));
        string mergeOut = Path.Combine(dir, "merge_out");
        string splitOut = Path.Combine(dir, "split_out");
        Directory.CreateDirectory(mergeOut);
        Directory.CreateDirectory(splitOut);
        string p1 = CreateValidPdf(Path.Combine(dir, SamplePdfName), pages: 1);
        string p2 = CreateValidPdf(Path.Combine(dir, "b.pdf"), pages: 2);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, mergeOut);
            RunOnUiThread(async ct =>
            {
                var mergeVm = new ConvertViewModel();
                mergeVm.AddFiles([p1, p2]);
                SelectCommand(mergeVm, "merge-pdf");
                await mergeVm.StartConversionAsync();
                await WaitUntilAsync(() => mergeVm.QueueItems[0].IsCompleted, ct);
                Assert.True(mergeVm.QueueItems[0].Entry.Succeeded, "merge-pdf must succeed.");
                Assert.True(Directory.GetFiles(mergeOut, PdfSearchPattern).Length >= 1, "Merged PDF output must be created.");

                SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, splitOut);
                var splitVm = new ConvertViewModel();
                splitVm.AddFiles([p2]);
                SelectCommand(splitVm, "split-pdf");
                splitVm.Split.Mode = 1;
                await splitVm.StartConversionAsync();
                await WaitUntilAsync(() => splitVm.QueueItems[0].IsCompleted, ct);
                Assert.True(splitVm.QueueItems[0].Entry.Succeeded, "split-pdf must succeed.");
                Assert.True(Directory.GetFiles(splitOut, PdfSearchPattern).Length >= 1, "Split PDF output must be created.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestSecondJobReturnsHome()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_dt_home_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string locked = CreateValidPdf(Path.Combine(dir, "one_locked.pdf"), pages: 1, userPassword: SampleUnlockCode);
        string p2 = CreateValidPdf(Path.Combine(dir, "two.pdf"), pages: 2);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var vm = new ConvertViewModel();
                vm.AddFiles([locked]);
                SelectCommand(vm, CompressPdfCommand);
                await vm.StartConversionAsync();
                Assert.Equal(ConvertWorkflowState.Executing, vm.State);

                // Job 1 waits on password input so it is guaranteed active when Job 2 starts.
                FileItemViewModel step1 = vm.SelectedFiles[0];
                await WaitUntilAsync(() => step1.NeedsPassword, ct);

                vm.ReturnToHomeFromDetail();
                Assert.Equal(ConvertWorkflowState.DropZone, vm.State);

                vm.AddFiles([p2]);
                SelectCommand(vm, CompressPdfCommand);
                await vm.StartConversionAsync();
                Assert.Equal(ConvertWorkflowState.DropZone, vm.State);
                Assert.True(vm.HasActiveQueueJobs, "HasActiveQueueJobs must remain true while jobs are active.");

                step1.SkipPassword();
                await WaitUntilAsync(() => vm.QueueItems.Count == 2 && vm.QueueItems.All(q => q.IsCompleted), ct);
                Assert.Equal(2, vm.QueueItems.Count);
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestConvertViewModelOutputDirectorySnapshot()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_dt_snap_" + Guid.NewGuid().ToString("N"));
        string dirA = Path.Combine(dir, "outA");
        string dirB = Path.Combine(dir, "outB");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        string pdf = CreateValidPdf(Path.Combine(dir, "snap.pdf"), pages: 1);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            RunOnUiThread(async ct =>
            {
                SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, dirA);
                var vm = new ConvertViewModel();
                vm.AddFiles([pdf]);
                SelectCommand(vm, CompressPdfCommand);

                await vm.StartConversionAsync();
                SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, dirB);

                await WaitUntilAsync(() => vm.QueueItems[0].IsCompleted, ct);
                Assert.True(vm.QueueItems[0].Entry.Succeeded, "compress-pdf must succeed.");
                Assert.True(Directory.GetFiles(dirA, PdfSearchPattern).Length >= 1, "Output must be written to snapshotted dirA.");
                Assert.Equal(0, Directory.GetFiles(dirB, PdfSearchPattern).Length);
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestPasswordProtectedPdfFlow()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_dt_pwd_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string locked1 = CreateValidPdf(Path.Combine(dir, "locked1.pdf"), pages: 1, userPassword: SampleUnlockCode);
        string locked2 = CreateValidPdf(Path.Combine(dir, "locked2.pdf"), pages: 1, userPassword: SampleUnlockCode);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                // Case A: SkipPassword must be prompted first and produce a skipped result
                var skipVm = new ConvertViewModel();
                skipVm.AddFiles([locked1]);
                await WaitUntilAsync(() => skipVm.HasProtectedPdf && skipVm.ProtectedNeedsPassword, ct);
                Assert.True(skipVm.HasProtectedPdf, "HasProtectedPdf must be true.");
                Assert.True(skipVm.ProtectedNeedsPassword, "ProtectedNeedsPassword must be true.");
                SelectCommand(skipVm, CompressPdfCommand);
                await skipVm.StartConversionAsync();

                FileItemViewModel stepSkip = skipVm.SelectedFiles[0];
                await WaitUntilAsync(() => stepSkip.NeedsPassword, ct);
                stepSkip.SkipPassword();
                await WaitUntilAsync(() => skipVm.QueueItems[0].IsCompleted, ct);
                Assert.True(skipVm.QueueItems[0].Session.ResultItems.Any(r => r.IsSkipped), "Skipped password file must record IsSkipped.");

                // Case B: Wrong password -> HasPasswordError, then correct password -> succeeds
                var unlockVm = new ConvertViewModel();
                unlockVm.AddFiles([locked2]);
                SelectCommand(unlockVm, CompressPdfCommand);
                await unlockVm.StartConversionAsync();

                FileItemViewModel stepUnlock = unlockVm.SelectedFiles[0];
                await WaitUntilAsync(() => stepUnlock.NeedsPassword, ct);
                stepUnlock.PasswordInput = "wrong";
                stepUnlock.SubmitPassword();

                await WaitUntilAsync(() => stepUnlock.NeedsPassword && stepUnlock.HasPasswordError, ct);
                Assert.True(stepUnlock.HasPasswordError, "Wrong password must set HasPasswordError.");
                stepUnlock.PasswordInput = SampleUnlockCode;
                stepUnlock.SubmitPassword();

                await WaitUntilAsync(() => unlockVm.QueueItems[0].IsCompleted, ct);
                Assert.True(unlockVm.QueueItems[0].Entry.Succeeded, "Correct password must allow job to succeed.");

                // Case C: CancelAll stops the job rather than succeeding
                var cancelVm = new ConvertViewModel();
                cancelVm.AddFiles([locked1]);
                SelectCommand(cancelVm, CompressPdfCommand);
                await cancelVm.StartConversionAsync();
                FileItemViewModel stepCancel = cancelVm.SelectedFiles[0];
                await WaitUntilAsync(() => stepCancel.NeedsPassword, ct);
                stepCancel.CancelAll();
                await WaitUntilAsync(() => cancelVm.QueueItems[0].IsCompleted, ct);
                Assert.True(!cancelVm.QueueItems[0].Entry.Succeeded, "CancelAll must not report Succeeded.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestJobItemPresentationAndActions()
    {
        var queue = new ConversionJobQueue();
        var e1 = queue.Enqueue(new ConversionJobSpec(CompressPdfCommand, SamplePdfName, [SamplePdfName, "b.pdf"], new Dictionary<string, object>(), null, Clickra.Shared.ConversionToolKind.PdfAndImage, null));
        var e2 = queue.Enqueue(new ConversionJobSpec(CompressPdfCommand, "c.pdf", ["c.pdf"], new Dictionary<string, object>(), null, Clickra.Shared.ConversionToolKind.PdfAndImage, null));
        var e3 = queue.Enqueue(new ConversionJobSpec(CompressPdfCommand, "d.pdf", ["d.pdf"], new Dictionary<string, object>(), null, Clickra.Shared.ConversionToolKind.PdfAndImage, null));

        bool inspected = false;
        bool stopped = false;
        bool openedFolder = false;
        bool prioritized = false;
        bool removed = false;
        var action = new ActionItemViewModel(CompressPdfCommand, "Compress PDF", "Compress", "Compress PDF", "PDF", "#475569", "");
        var callbacks = new ConversionJobItemCallbacks(
            _ => inspected = true,
            _ => stopped = true,
            _ => openedFolder = true,
            _ => prioritized = true,
            _ => removed = true);

        var runningItem = new ConversionJobItemViewModel(
            e1,
            new ConversionExecutionSession(),
            new ConversionJobItemPresentation(action, [], "2 files", "", "#475569"),
            callbacks);
        var queuedItem = new ConversionJobItemViewModel(
            e3,
            new ConversionExecutionSession(),
            new ConversionJobItemPresentation(action, [], "1 file", "", "#475569"),
            callbacks);

        Assert.True(runningItem.IsRunning, "e1 must report IsRunning.");
        Assert.True(!runningItem.CanPrioritize, "Running item cannot be prioritized.");
        Assert.True(queuedItem.IsQueued, "e3 must report IsQueued.");
        Assert.True(queuedItem.CanPrioritize, "Queued item must allow Prioritize.");
        Assert.True(queuedItem.CanRemove, "Queued item must allow Remove.");
        Assert.Equal(Strings.T("ui_queue_waiting_concurrency"), queuedItem.WaitStatusText);
        Assert.Equal(Strings.F("ui_queue_files_summary", ("name", SamplePdfName), ("count", 2)), runningItem.FilesSummary);
        Assert.Equal(Strings.F("ui_queue_file_progress", ("current", 1), ("total", 2)), runningItem.ProgressText);

        runningItem.Inspect();
        runningItem.Stop();
        runningItem.OpenOutputFolder();
        queuedItem.Prioritize();
        queuedItem.Remove();
        Assert.True(inspected && stopped && openedFolder && prioritized && removed, "All five row callbacks must be invoked.");
        _ = e2;
    }

    private static void TestStopActiveExecutionSession()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_dt_stop_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string p1 = CreateValidPdf(Path.Combine(dir, "s1.pdf"), pages: 1, userPassword: SampleUnlockCode);
        string p2 = CreateValidPdf(Path.Combine(dir, "s2.pdf"), pages: 1);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var session = new ConversionExecutionSession();
                var promptEntered = new TaskCompletionSource<bool>();
                var runTask = session.RunAsync(
                    CompressPdfCommand,
                    [p1, p2],
                    new Dictionary<string, object>(),
                    (_, _, _, promptCt) =>
                    {
                        promptEntered.TrySetResult(true);
                        var waitTcs = new TaskCompletionSource<PasswordPromptResult>();
                        promptCt.Register(() => waitTcs.TrySetCanceled(promptCt));
                        return waitTcs.Task;
                    },
                    new ConversionRunOptions(
                        HadOpenPassword: f => string.Equals(f, p1, StringComparison.OrdinalIgnoreCase),
                        OutputOverride: outDir));

                await WaitUntilAsync(() => promptEntered.Task.IsCompleted && session.IsRunning, ct);
                session.Stop();

                ConversionExecutionOutcome outcome = await runTask;
                Assert.Equal(ConversionExecutionOutcome.Stopped, outcome);
                Assert.True(!session.IsRunning, "Session must no longer be running after Stop.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup.
        }
    }
}
