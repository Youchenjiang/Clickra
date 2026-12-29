using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.HistoryTasks.Presentation;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Storage;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterBatch3HistoryTests(TestRunner runner)
    {
        runner.Run("Batch 3 history: HistoryViewModel groups, filters, expands, reruns, and clears", TestHistoryViewModelFilterGroupingAndClear);
        runner.Run("Batch 3 history: HistoryViewModel parked resume respects IsBusy and Stop cancels", TestHistoryViewModelParkedResumeAndStop);
        runner.Run("Renamed output: the result list and the History row name the new file", TestRenamedOutputIsShownInResultsAndHistory);
        runner.Run("Renamed output: the quiet notification carries the notice and escapes every quote", TestQuietNotificationCarriesNotices);
    }

    private static void TestRenamedOutputIsShownInResultsAndHistory()
    {
        const string renamedName = "renamed_compressed (2).pdf";
        string dir = Path.Combine(Path.GetTempPath(), "clickra_renamed_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string inputPdf = CreateValidPdf(Path.Combine(dir, "renamed.pdf"), pages: 1);
        string existing = Path.Combine(outDir, "renamed_compressed.pdf");
        File.WriteAllText(existing, "existing");

        var prevOut = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(async ct =>
            {
                var convertVm = new ConvertViewModel();
                convertVm.AddFiles([inputPdf]);
                SelectCommand(convertVm, CompressPdfCommand);
                await convertVm.StartConversionAsync();
                ConversionJobItemViewModel job = convertVm.QueueItems[0];
                await WaitUntilAsync(() => !convertVm.HasActiveQueueJobs, ct);

                ExecutionResultItemViewModel item = job.Session.ResultItems.Single();
                Assert.True(item.Succeeded && item.HasNotice, "A renamed output must show a notice on its result.");
                Assert.True(item.DetailText.Contains(renamedName, StringComparison.Ordinal), $"Result must name the new file, got '{item.DetailText}'.");
                Assert.True(File.ReadAllText(existing) == "existing", "The file that was already there must stay as it was.");

                var history = new HistoryViewModel();
                history.Refresh();
                HistoryRowViewModel row = history.Groups.SelectMany(group => group.Rows)
                    .First(r => r.OutputPath.EndsWith(renamedName, StringComparison.Ordinal));
                Assert.True(File.Exists(row.OutputPath), "History must point to the file that was written.");
                Assert.True(row.HasSuccessNote && row.HasReasonDetail, "The History row must show why the file was renamed.");
                Assert.True(row.SuccessNote.Contains(renamedName, StringComparison.Ordinal), $"History must name the new file, got '{row.SuccessNote}'.");
            });
        }
        finally
        {
            SettingsController.OutputDirectory = prevOut;
            TryDeleteDir(dir);
        }
    }

    private static void TestQuietNotificationCarriesNotices()
    {
        const string trickyName = "a\u2019; b \u2018\u201Cc\u201D & 'd'.pdf";
        string notices = ConversionExecutionSession.SummarizeNotices([trickyName, "second", trickyName, "third"]);
        Assert.Equal(trickyName + "\nsecond\n…", notices);

        const string launchArgs = "--open-action compress-pdf \"C:\\R&D <1>\\it's.pdf\"";
        System.Xml.Linq.XElement toast = System.Xml.Linq.XDocument.Parse(
            QuietContextMenuRunner.BuildToastXml("Clickra", "done", launchArgs, notices)).Root!;
        Assert.Equal(launchArgs, toast.Attribute("launch")?.Value ?? "");
        string[] texts = toast.Descendants("text").Select(node => node.Value).ToArray();
        Assert.Equal(3, texts.Length);
        Assert.Equal(notices, texts[2]);

        string plain = QuietContextMenuRunner.BuildToastXml("Clickra", "done", null, "");
        Assert.Equal(2, System.Xml.Linq.XDocument.Parse(plain).Descendants("text").Count());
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
                Assert.True(history.Groups[0].Title.Length > 0 && history.Groups[0].Rows.Count >= 2,
                    "Today's group must contain both completed jobs under a non-empty date header.");

                // Filter: Success (1), Failed (2), All (0)
                history.FilterIndex = 1;
                var successRows = history.Groups.SelectMany(group => group.Rows).ToList();
                Assert.True(successRows.Count >= 1 && successRows.All(row => row.IsSuccess),
                    "Success filter must return at least one row and only succeeded rows.");

                history.FilterIndex = 2;
                var failedRows = history.Groups.SelectMany(group => group.Rows).ToList();
                Assert.True(failedRows.Count >= 1 && failedRows.All(row => row.IsFailed),
                    "Failed filter must return at least one row and only failed rows.");

                history.FilterIndex = 0;
                HistoryRowViewModel firstRow = history.Groups[0].Rows[0];
                history.ToggleExpand(firstRow);
                Assert.True(firstRow.IsExpanded, "ToggleExpand must expand row.");
                history.ToggleExpand(firstRow);
                Assert.True(!firstRow.IsExpanded, "Second ToggleExpand must collapse row.");

                RerunRequestEventArgs? rerunArgs = null;
                history.RerunRequested += (_, args) => rerunArgs = args;
                history.Rerun(firstRow);
                Assert.True(rerunArgs is not null, "Rerun must raise RerunRequested.");
                Assert.Equal(CompressPdfCommand, rerunArgs!.Command);
                Assert.True(rerunArgs.Files.Count == 1 &&
                            (string.Equals(rerunArgs.Files[0], validPdf, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(rerunArgs.Files[0], brokenPdf, StringComparison.OrdinalIgnoreCase)),
                    "RerunRequested must carry the selected row's exact input file.");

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
        Directory.CreateDirectory(dir);
        string file1 = CreateValidPdf(Path.Combine(dir, "p1.pdf"), pages: 1);
        string file2 = CreateValidPdf(Path.Combine(dir, "p2.pdf"), pages: 1);

        string? taskId = null;
        try
        {
            RunOnUiThread(async ct =>
            {
                taskId = ClickraStorage.StartTask(CompressPdfCommand, 2, $"{file1};{file2}");
                ClickraStorage.SetTaskInProgress(taskId);
                ClickraStorage.ParkTask(taskId, "Paused in test", 1);

                var history = new HistoryViewModel();
                history.Refresh();
                Assert.True(history.HasParked, "Parked task must appear in HistoryViewModel.ParkedRows.");

                HistoryRowViewModel parkedRow = history.ParkedRows.First(row => row.Id == taskId);

                // Busy guard blocks resume and shows notice without claiming
                history.IsBusy = () => true;
                history.Resume(parkedRow);
                Assert.True(parkedRow.HasNotice, "Resume while busy must show notice on parked row.");
                Assert.True(history.HasParked, "Busy guard must not remove parked task.");

                // Declined Stop preserves parked task
                history.Confirm = (_, _, _, _) => Task.FromResult(false);
                history.Stop(parkedRow);
                await Task.Delay(30, ct);
                Assert.True(history.HasParked, "Declined Stop must keep parked task.");

                // Accepted Stop cancels parked task
                history.Confirm = (_, _, _, _) => Task.FromResult(true);
                history.Stop(parkedRow);
                await WaitUntilAsync(() => history.ParkedRows.All(row => row.Id != taskId), ct);
                Assert.True(history.ParkedRows.All(row => row.Id != taskId), "Accepted Stop must cancel parked task.");
            });
        }
        finally
        {
            if (taskId is not null) ClickraStorage.DeleteTask(taskId);
            TryDeleteDir(dir);
        }
    }
}
