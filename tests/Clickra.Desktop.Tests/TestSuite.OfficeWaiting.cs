using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string PowerPointToPdfCommand = "ppt2pdf";
    private const string PowerPointName = "PowerPoint";
    private const string SlidesName = "a.pptx";

    public static void RegisterOfficeWaitingTests(TestRunner runner)
    {
        runner.Run("Small window: without an Office tool it says so and converts nothing", TestSmallWindowWithoutOfficeTool);
        runner.Run("Small window: the one Office program that a file needs is enough", TestSmallWindowNeedsOnlyTheMatchingProgram);
        runner.Run("Small window: it waits while PowerPoint is busy, then goes on and finishes", TestSmallWindowWaitsForBusyPowerPoint);
        runner.Run("Small window: Stop works while it waits for PowerPoint", TestSmallWindowStopsWhileWaiting);
        runner.Run("Small window: Stop while it checks for an Office tool converts nothing", TestSmallWindowStopsWhileChecking);
    }

    private static void TestSmallWindowWithoutOfficeTool() => RunOnUiThread(async _ =>
    {
        var backend = new BusyEngineBackend();
        CompactProgressViewModel window = OpenSmallWindow(new FakeEngines(false), backend, PowerPointToPdfCommand, SlidesName, "b.pptx");

        await window.StartAsync();

        Assert.Equal(CompactWindowState.MissingOfficeTool, window.State);
        Assert.Equal(Strings.F("ui_compact_missing_office_files", ("name", SlidesName), ("count", 2)), window.MissingOfficeFilesText);
        Assert.True(!backend.Started.Task.IsCompleted, "Nothing may be converted without an Office tool.");
    });

    private static void TestSmallWindowNeedsOnlyTheMatchingProgram() => RunOnUiThread(async _ =>
    {
        foreach ((string command, string program) in new[] { ("word2pdf", "Word"), ("excel2pdf", "Excel"), (PowerPointToPdfCommand, PowerPointName) })
        {
            var backend = new BusyEngineBackend();
            backend.FreeEngine.SetResult();
            backend.Finish.SetResult();
            CompactProgressViewModel window = OpenSmallWindow(new FakeEngines(false, program), backend, command, "a.file");
            await window.StartAsync();
            Assert.Equal(CompactWindowState.Succeeded, window.State, $"{command} must run on a computer that has only {program}.");

            var others = new[] { "Word", "Excel", PowerPointName }.Where(name => name != program).ToArray();
            window = OpenSmallWindow(new FakeEngines(false, others), new BusyEngineBackend(), command, "a.file");
            await window.StartAsync();
            Assert.Equal(CompactWindowState.MissingOfficeTool, window.State, $"{command} must not run without {program}.");
        }
    });

    private static void TestSmallWindowWaitsForBusyPowerPoint() => RunOnUiThread(async ct =>
    {
        var backend = new BusyEngineBackend();
        CompactProgressViewModel window = OpenSmallWindow(new FakeEngines(true), backend, PowerPointToPdfCommand, SlidesName, "b.pptx");
        bool closesItself = false;
        window.SucceededAutoCloseRequested += (_, _) => closesItself = true;

        Task run = window.StartAsync();
        await WaitUntilAsync(() => window.IsWaitingForEngine, ct);

        Assert.Equal(Strings.F("ui_compact_waiting_engine_detail_with_count",
            ("engine", PowerPointName), ("current", 1), ("total", 2)), window.WaitingDetailText);
        Assert.True(window.WaitingMessage.Contains(PowerPointName, StringComparison.Ordinal),
            $"The waiting text must name the busy program, got '{window.WaitingMessage}'.");

        backend.FreeEngine.SetResult();
        await WaitUntilAsync(() => window.IsProcessing, ct);
        backend.Finish.SetResult();
        await run;

        Assert.Equal(CompactWindowState.Succeeded, window.State);
        Assert.True(closesItself, "A finished run without notices must close its window.");
    });

    private static void TestSmallWindowStopsWhileWaiting() => RunOnUiThread(async ct =>
    {
        CompactProgressViewModel window = OpenSmallWindow(new FakeEngines(true), new BusyEngineBackend(), PowerPointToPdfCommand, SlidesName);

        Task run = window.StartAsync();
        await WaitUntilAsync(() => window.IsWaitingForEngine, ct);
        Assert.Equal(Strings.F("ui_compact_waiting_engine_detail", ("engine", PowerPointName)), window.WaitingDetailText);

        window.Stop();
        await run;

        Assert.Equal(CompactWindowState.HasFailed, window.State);
        Assert.True(window.IsStoppedOutcome, "Stopping must read as stopped, not as failed.");
    });

    private static void TestSmallWindowStopsWhileChecking() => RunOnUiThread(async ct =>
    {
        using var answer = new ManualResetEventSlim();
        var engines = new FakeEngines(true) { Answer = answer };
        var backend = new BusyEngineBackend();
        CompactProgressViewModel window = OpenSmallWindow(engines, backend, PowerPointToPdfCommand, SlidesName);

        Task run = window.StartAsync();
        await WaitUntilAsync(() => engines.Asked, ct);
        window.Stop();
        answer.Set();
        await run;

        Assert.True(window.IsStoppedOutcome, "Stopping during the check must read as stopped.");
        Assert.True(!backend.Started.Task.IsCompleted, "Nothing may be converted after Stop.");
    });

    private static CompactProgressViewModel OpenSmallWindow(
        FakeEngines engines, BusyEngineBackend backend, string command, params string[] names) =>
        new(command,
            Array.ConvertAll(names, name => Path.Combine(Path.GetTempPath(), name)),
            new DesktopServices { OfficeEngines = engines },
            new ConversionExecutionSession(() => backend));

    /// <summary>A computer with exactly the Office tools that a test names; it can answer late.</summary>
    private sealed class FakeEngines(bool libreOffice, params string[] microsoftApps) : IOfficeEngineSource
    {
        private volatile bool _asked;

        public bool Asked => _asked;
        public ManualResetEventSlim? Answer { get; init; }

        public bool IsMicrosoftOfficeReady(string appType) => microsoftApps.Contains(appType);

        public bool IsLibreOfficeReady(bool removalPending, string configuredPath)
        {
            _asked = true;
            Answer?.Wait(TimeSpan.FromSeconds(10));
            return libreOffice;
        }
    }

    /// <summary>Reports PowerPoint as busy until the test frees it, then finishes when the test says so.</summary>
    private sealed class BusyEngineBackend : IConversionExecutionBackend
    {
        private string[] _files = [];

        public TaskCompletionSource Started { get; } = NewSignal();
        public TaskCompletionSource FreeEngine { get; } = NewSignal();
        public TaskCompletionSource Finish { get; } = NewSignal();

        public IReadOnlyList<string> Prepare(string command, string[] files, IReadOnlyDictionary<string, object>? options,
            string? existingTaskId, int resumeStartIndex, string? outputOverride)
        {
            _files = files;
            return OutputsOf(files);
        }

        public async Task<ConversionExecutionPresentationResult> ExecutePreparedAsync(
            ConversionExecutionCallbacks callbacks, IProgress<TaskProgressReport> progress, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            callbacks.FileStarting?.Invoke(0);
            progress.Report(new TaskProgressReport(0, _files.Length, $"Waiting for {PowerPointName}", true, PowerPointName));
            await FreeEngine.Task.WaitAsync(cancellationToken);
            progress.Report(new TaskProgressReport(0, _files.Length, "Converting"));
            await Finish.Task.WaitAsync(cancellationToken);
            return new ConversionExecutionPresentationResult(
                ConversionExecutionPresentationStatus.Succeeded, null, "task", OutputsOf(_files));
        }

        private static string[] OutputsOf(string[] files) => Array.ConvertAll(files, file => Path.ChangeExtension(file, ".pdf"));

        private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
