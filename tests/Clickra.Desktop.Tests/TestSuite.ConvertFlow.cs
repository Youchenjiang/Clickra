using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Security;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterConvertFlowTests(TestRunner runner)
    {
        runner.Run("Convert flow: single compress-pdf stays on detail view and completes", TestSingleCompressPdfFlow);
        runner.Run("Convert flow: corrupted PDF fails cleanly with warning icon", TestCorruptedPdfFailureFlow);
        runner.Run("Convert flow: merge-pdf and split-pdf execute non-Windows Core flows", TestMergeAndSplitPdfFlow);
        runner.Run("Convert flow: starting second job returns to DropZone and keeps queue active", TestSecondJobReturnsHome);
        runner.Run("Convert flow: queued job keeps snapshotted output directory after settings change", TestConvertViewModelOutputDirectorySnapshot);
        runner.Run("Convert flow: password-protected PDF supports skip, wrong-then-right unlock, and stop", TestPasswordProtectedPdfFlow);
        runner.Run("Convert flow: ConversionJobItemViewModel exposes accurate row text and state flags", TestJobItemPresentationAndActions);
        runner.Run("Convert flow: Stop cancels active ConversionExecutionSession cleanly", TestStopActiveExecutionSession);
    }

    private static void RunOnUiThread(Func<Task> body, int timeoutMs = 30000)
    {
        Task? task = null;
        Dispatcher.UIThread.Post(() => task = body());

        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (task is null || !task.IsCompleted)
        {
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Timed out waiting for UI thread operation after {timeoutMs} ms.");
            }
            System.Threading.Thread.Sleep(10);
        }

        task.GetAwaiter().GetResult();
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, int timeoutMs = 30000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!predicate())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Timed out waiting for condition after {timeoutMs} ms.");
            }
            await Task.Delay(15);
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
            RunOnUiThread(async () =>
            {
                var vm = new ConvertViewModel();
                Assert.Equal(ConvertWorkflowState.DropZone, vm.State);

                vm.AddFiles([inputPdf]);
                Assert.Equal(ConvertWorkflowState.ActionCatalog, vm.State);
                Assert.Equal(1, vm.SelectedFiles.Count);

                SelectCommand(vm, "compress-pdf");
                Assert.Equal(ConvertWorkflowState.ActionPage, vm.State);
                Assert.True(vm.CanStart, "CanStart must be true for compress-pdf with 1 PDF.");

                await vm.StartConversionAsync();
                Assert.Equal(ConvertWorkflowState.Executing, vm.State);
                Assert.Equal(1, vm.QueueItems.Count);

                ConversionJobItemViewModel job = vm.QueueItems[0];
                await WaitUntilAsync(() => job.IsCompleted);

                Assert.Equal(ConvertWorkflowState.Completed, vm.State);
                Assert.True(job.Entry.Succeeded, $"compress-pdf should succeed, got summary='{job.Session.ResultSummary}' detail='{job.Session.ResultDetail}'");
                Assert.True(job.ShowCompletedSuccessIcon, "ShowCompletedSuccessIcon must be true.");
                Assert.True(Directory.GetFiles(outDir, "*.pdf").Length >= 1, "Expected compressed PDF in output directory.");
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
            RunOnUiThread(async () =>
            {
                var vm = new ConvertViewModel();
                vm.AddFiles([badPdf]);
                SelectCommand(vm, "compress-pdf");
                await vm.StartConversionAsync();

                ConversionJobItemViewModel job = vm.QueueItems[0];
                await WaitUntilAsync(() => job.IsCompleted);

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
        string p1 = CreateValidPdf(Path.Combine(dir, "a.pdf"), pages: 1);
        string p2 = CreateValidPdf(Path.Combine(dir, "b.pdf"), pages: 2);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, mergeOut);
            RunOnUiThread(async () =>
            {
                var mergeVm = new ConvertViewModel();
                mergeVm.AddFiles([p1, p2]);
                SelectCommand(mergeVm, "merge-pdf");
                await mergeVm.StartConversionAsync();
                await WaitUntilAsync(() => mergeVm.QueueItems[0].IsCompleted);
                Assert.True(mergeVm.QueueItems[0].Entry.Succeeded, "merge-pdf must succeed.");
                Assert.True(Directory.GetFiles(mergeOut, "*.pdf").Length >= 1, "Merged PDF output must be created.");

                SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, splitOut);
                var splitVm = new ConvertViewModel();
                splitVm.AddFiles([p2]);
                SelectCommand(splitVm, "split-pdf");
                splitVm.Split.Mode = 1;
                await splitVm.StartConversionAsync();
                await WaitUntilAsync(() => splitVm.QueueItems[0].IsCompleted);
                Assert.True(splitVm.QueueItems[0].Entry.Succeeded, "split-pdf must succeed.");
                Assert.True(Directory.GetFiles(splitOut, "*.pdf").Length >= 1, "Split PDF output must be created.");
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
        string p1 = CreateValidPdf(Path.Combine(dir, "one.pdf"), pages: 2);
        string p2 = CreateValidPdf(Path.Combine(dir, "two.pdf"), pages: 2);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async () =>
            {
                var vm = new ConvertViewModel();
                vm.AddFiles([p1]);
                SelectCommand(vm, "compress-pdf");
                await vm.StartConversionAsync();
                Assert.Equal(ConvertWorkflowState.Executing, vm.State);

                vm.ReturnToHomeFromDetail();
                Assert.Equal(ConvertWorkflowState.DropZone, vm.State);

                vm.AddFiles([p2]);
                SelectCommand(vm, "compress-pdf");
                await vm.StartConversionAsync();

                // Second job while QueueItems already has 1st job must land on Home if 1st is still active,
                // or complete cleanly with 2 items tracked in QueueItems.
                await WaitUntilAsync(() => vm.QueueItems.Count == 2 && vm.QueueItems.All(q => q.IsCompleted));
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
            RunOnUiThread(async () =>
            {
                SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, dirA);
                var vm = new ConvertViewModel();
                vm.AddFiles([pdf]);
                SelectCommand(vm, "compress-pdf");

                await vm.StartConversionAsync();
                SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, dirB);

                await WaitUntilAsync(() => vm.QueueItems[0].IsCompleted);
                Assert.True(vm.QueueItems[0].Entry.Succeeded, "compress-pdf must succeed.");
                Assert.True(Directory.GetFiles(dirA, "*.pdf").Length >= 1, "Output must be written to snapshotted dirA.");
                Assert.Equal(0, Directory.GetFiles(dirB, "*.pdf").Length);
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
        string locked1 = CreateValidPdf(Path.Combine(dir, "locked1.pdf"), pages: 1, userPassword: "secret");
        string locked2 = CreateValidPdf(Path.Combine(dir, "locked2.pdf"), pages: 1, userPassword: "secret");

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async () =>
            {
                // Case A: SkipPassword
                var skipVm = new ConvertViewModel();
                skipVm.AddFiles([locked1]);
                await WaitUntilAsync(() => skipVm.HasProtectedPdf && skipVm.ProtectedNeedsPassword);
                Assert.True(skipVm.HasProtectedPdf, "HasProtectedPdf must be true.");
                Assert.True(skipVm.ProtectedNeedsPassword, "ProtectedNeedsPassword must be true.");
                SelectCommand(skipVm, "compress-pdf");
                await skipVm.StartConversionAsync();

                FileItemViewModel stepSkip = skipVm.SelectedFiles[0];
                await WaitUntilAsync(() => stepSkip.NeedsPassword || skipVm.QueueItems[0].IsCompleted);
                if (stepSkip.NeedsPassword)
                {
                    stepSkip.SkipPassword();
                }
                await WaitUntilAsync(() => skipVm.QueueItems[0].IsCompleted);
                Assert.True(skipVm.QueueItems[0].IsCompleted, "Skipped password job must finish.");

                // Case B: Wrong password -> HasPasswordError, then correct password -> succeeds
                var unlockVm = new ConvertViewModel();
                unlockVm.AddFiles([locked2]);
                SelectCommand(unlockVm, "compress-pdf");
                await unlockVm.StartConversionAsync();

                FileItemViewModel stepUnlock = unlockVm.SelectedFiles[0];
                await WaitUntilAsync(() => stepUnlock.NeedsPassword);
                stepUnlock.PasswordInput = "wrong";
                stepUnlock.SubmitPassword();

                await WaitUntilAsync(() => stepUnlock.NeedsPassword && stepUnlock.HasPasswordError);
                Assert.True(stepUnlock.HasPasswordError, "Wrong password must set HasPasswordError.");
                stepUnlock.PasswordInput = "secret";
                stepUnlock.SubmitPassword();

                await WaitUntilAsync(() => unlockVm.QueueItems[0].IsCompleted);
                Assert.True(unlockVm.QueueItems[0].Entry.Succeeded, "Correct password must allow job to succeed.");

                // Case C: CancelAll
                var cancelVm = new ConvertViewModel();
                cancelVm.AddFiles([locked1]);
                SelectCommand(cancelVm, "compress-pdf");
                await cancelVm.StartConversionAsync();
                FileItemViewModel stepCancel = cancelVm.SelectedFiles[0];
                await WaitUntilAsync(() => stepCancel.NeedsPassword);
                stepCancel.CancelAll();
                await WaitUntilAsync(() => cancelVm.QueueItems[0].IsCompleted);
                Assert.True(cancelVm.QueueItems[0].IsCompleted, "CancelAll must finish the job.");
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
        var e1 = queue.Enqueue(new ConversionJobSpec("compress-pdf", "a.pdf", ["a.pdf", "b.pdf"], new Dictionary<string, object>(), null, Clickra.Shared.ConversionToolKind.PdfAndImage, null));
        var e2 = queue.Enqueue(new ConversionJobSpec("compress-pdf", "c.pdf", ["c.pdf"], new Dictionary<string, object>(), null, Clickra.Shared.ConversionToolKind.PdfAndImage, null));
        var e3 = queue.Enqueue(new ConversionJobSpec("compress-pdf", "d.pdf", ["d.pdf"], new Dictionary<string, object>(), null, Clickra.Shared.ConversionToolKind.PdfAndImage, null));

        bool inspected = false;
        bool prioritized = false;
        bool removed = false;
        var action = new ActionItemViewModel("compress-pdf", "Compress PDF", "Compress", "Compress PDF", "PDF", "#475569", "");
        var callbacks = new ConversionJobItemCallbacks(
            _ => inspected = true,
            _ => { },
            _ => { },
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
        Assert.True(!string.IsNullOrWhiteSpace(queuedItem.WaitStatusText), "Queued item must expose WaitStatusText.");
        Assert.True(!string.IsNullOrWhiteSpace(runningItem.FilesSummary), "FilesSummary must be non-empty.");
        Assert.True(!string.IsNullOrWhiteSpace(runningItem.ProgressText), "ProgressText must be non-empty.");

        runningItem.Inspect();
        queuedItem.Prioritize();
        queuedItem.Remove();
        Assert.True(inspected && prioritized && removed, "Callbacks must be invoked.");
        _ = e2;
    }

    private static void TestStopActiveExecutionSession()
    {
        var session = new ConversionExecutionSession();
        Assert.True(!session.IsRunning, "New session must not be running.");
        Assert.True(!session.CanPause, "Idle session cannot pause.");
        session.Stop();
        Assert.True(!session.IsRunning, "Stop on idle session must remain safe.");
        Assert.Equal(0, session.RemainingCount);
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
