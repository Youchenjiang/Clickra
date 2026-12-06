using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.HistoryTasks.Presentation;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterBatch3HistoryTests(TestRunner runner)
    {
        runner.Run("Batch 3 history: HistoryViewModel groups, filters, expands, reruns, and clears", TestHistoryViewModelFilterGroupingAndClear);
        runner.Run("Batch 3 history: HistoryViewModel parked resume respects IsBusy and Stop cancels", TestHistoryViewModelParkedResumeAndStop);
    }

    private static void TestHistoryViewModelFilterGroupingAndClear()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b3_hist_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string validPdf = CreateValidPdf(Path.Combine(dir, "good.pdf"), pages: 1);
        string brokenPdf = Path.Combine(dir, "bad.pdf");
        File.WriteAllText(brokenPdf, "corrupted");

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                // Run 1 succeeded job and 1 failed job so HistoryFeed has both outcomes
                var convertVm = new ConvertViewModel();
                convertVm.AddFiles([validPdf]);
                SelectCommand(convertVm, CompressPdfCommand);
                await convertVm.StartConversionAsync();
                await WaitUntilAsync(() => !convertVm.HasActiveQueueJobs, ct);

                convertVm.ResetToStart();
                convertVm.AddFiles([brokenPdf]);
                SelectCommand(convertVm, CompressPdfCommand);
                await convertVm.StartConversionAsync();
                await WaitUntilAsync(() => !convertVm.HasActiveQueueJobs, ct);

                var history = new HistoryViewModel();
                history.Refresh();

                Assert.True(history.HasCompleted && history.HasGroups, "History must show completed day groups.");
                Assert.True(history.SuccessCount >= 1 && history.FailedCount >= 1,
                    "History must count both succeeded and failed tasks.");

                // Filter: Success (1), Failed (2), All (0)
                history.FilterIndex = 1;
                Assert.True(history.Groups.SelectMany(group => group.Rows).All(row => row.IsSuccess),
                    "Success filter must show only succeeded rows.");

                history.FilterIndex = 2;
                Assert.True(history.Groups.SelectMany(group => group.Rows).All(row => row.IsFailed),
                    "Failed filter must show only failed rows.");

                history.FilterIndex = 0;
                HistoryRowViewModel firstRow = history.Groups[0].Rows[0];
                history.ToggleExpand(firstRow);
                Assert.True(firstRow.IsExpanded, "ToggleExpand must expand row.");
                history.ToggleExpand(firstRow);
                Assert.True(!firstRow.IsExpanded, "Second ToggleExpand must collapse row.");

                RerunRequestEventArgs? rerunArgs = null;
                history.RerunRequested += (_, args) => rerunArgs = args;
                history.Rerun(firstRow);
                Assert.True(rerunArgs is not null && rerunArgs.Files.Count > 0, "Rerun must raise RerunRequested.");

                // ClearHistory: declined confirmation keeps items; accepted clears completed items
                history.Confirm = (_, _, _, _) => Task.FromResult(false);
                await history.ClearHistory();
                Assert.True(history.HasCompleted, "Declined ClearHistory must preserve completed items.");

                history.Confirm = (_, _, _, _) => Task.FromResult(true);
                await history.ClearHistory();
                Assert.True(!history.HasCompleted && !history.HasGroups, "Accepted ClearHistory must clear completed items.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestHistoryViewModelParkedResumeAndStop()
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_b3_parked_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string file1 = CreateValidPdf(Path.Combine(dir, "p1.pdf"), pages: 3);
        string file2 = CreateValidPdf(Path.Combine(dir, "p2.pdf"), pages: 3);
        string file3 = CreateValidPdf(Path.Combine(dir, "p3.pdf"), pages: 3);

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var session = new ConversionExecutionSession();
                ConversionExecutionOutcome outcome = await session.RunAsync(
                    CompressPdfCommand,
                    [file1, file2, file3],
                    options: null,
                    (_, _, _, _) => System.Threading.Tasks.Task.FromResult(PasswordPromptResult.Cancel),
                    new ConversionRunOptions(OnFileStarting: index =>
                    {
                        if (index == 0) session.RequestPause();
                    }));

                Assert.Equal(ConversionExecutionOutcome.Parked, outcome);

                var history = new HistoryViewModel();
                history.Refresh();
                Assert.True(history.HasParked, "Parked session must appear in HistoryViewModel.ParkedRows.");

                HistoryRowViewModel parkedRow = history.ParkedRows[0];

                // Busy guard blocks resume and shows notice without claiming
                history.IsBusy = () => true;
                history.Resume(parkedRow);
                Assert.True(parkedRow.HasNotice, "Resume while busy must show notice on parked row.");
                Assert.True(history.HasParked, "Busy guard must not remove parked task.");

                // Declined Stop preserves parked task
                history.Confirm = (_, _, _, _) => System.Threading.Tasks.Task.FromResult(false);
                history.Stop(parkedRow);
                await System.Threading.Tasks.Task.Delay(30, ct);
                Assert.True(history.HasParked, "Declined Stop must keep parked task.");

                // Accepted Stop cancels parked task
                history.Confirm = (_, _, _, _) => System.Threading.Tasks.Task.FromResult(true);
                history.Stop(parkedRow);
                await WaitUntilAsync(() => !history.HasParked, ct);
                Assert.True(!history.HasParked, "Accepted Stop must cancel parked task.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }
}
