using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    public static void RegisterClosingWhileWorkingTests(TestRunner runner)
    {
        runner.Run("Closing while working: the window only stays open for unfinished work", TestWindowStaysOpenForWork);
        runner.Run("Closing while working: closing the question keeps the window and the work", TestClosedQuestionKeepsWorking);
        runner.Run("Closing while working: a second close does not ask twice", TestSecondCloseDoesNotAskTwice);
        runner.Run("Closing while working: Stop waits for the task to be recorded before it closes", TestStopThenClose);
        runner.Run("Closing while working: Background shows progress and closes at the end", TestBackgroundClosesAtTheEnd);
        runner.Run("Closing while working: a window opened again from the tray stays open", TestReopenedWindowStaysOpen);
        runner.Run("Closing while working: work that ends during the question just closes", TestWorkEndsDuringQuestion);
        runner.Run("Closing while working: a remembered answer is used without asking", TestRememberedAnswerIsUsed);
    }

    private static void TestWindowStaysOpenForWork() => WithCloseSetting(CloseWhileRunning.Ask, () =>
    {
        var window = new FakeClosingWindow();
        var flow = new RunningCloseFlow(window);

        Assert.True(!flow.MustStayOpen(new FakeWork { IsRunning = false }, isSystemShutdown: false), "An idle window must close.");
        Assert.True(flow.MustStayOpen(new FakeWork(), isSystemShutdown: false), "A working window must ask first.");
        Assert.True(!flow.MustStayOpen(new FakeWork(), isSystemShutdown: true), "Shutting down must never be held up.");
        flow.ConfirmClose();
        Assert.True(!flow.MustStayOpen(new FakeWork(), isSystemShutdown: false), "A confirmed close must go through.");
        Assert.Equal(1, window.Closed);
    });

    private static void TestClosedQuestionKeepsWorking() => WithCloseSetting(CloseWhileRunning.Ask, () =>
    {
        var window = new FakeClosingWindow();
        var work = new FakeWork { RemainingCount = 3 };

        Task decision = new RunningCloseFlow(window).DecideAsync(work);
        window.Answer(null);
        decision.GetAwaiter().GetResult();

        Assert.Equal((3, 1), window.Questions[0]);
        Assert.True(work.IsRunning && window.Closed == 0 && window.HiddenText is null, "Nothing may change when the question is closed.");
        Assert.Equal(CloseWhileRunning.Ask, CloseWhileRunningSetting.Value);
    });

    private static void TestSecondCloseDoesNotAskTwice() => WithCloseSetting(CloseWhileRunning.Ask, () =>
    {
        var window = new FakeClosingWindow();
        var flow = new RunningCloseFlow(window);
        var work = new FakeWork();

        Task first = flow.DecideAsync(work);
        flow.DecideAsync(work).GetAwaiter().GetResult();
        Assert.Equal(1, window.Questions.Count);

        window.Answer(null);
        first.GetAwaiter().GetResult();
        Task again = flow.DecideAsync(work);
        Assert.Equal(2, window.Questions.Count, "After an answer the next close must ask again.");
        window.Answer(null);
        again.GetAwaiter().GetResult();
    });

    private static void TestStopThenClose() => WithCloseSetting(CloseWhileRunning.Ask, () =>
    {
        var window = new FakeClosingWindow();
        var flow = new RunningCloseFlow(window);
        var work = new FakeWork();

        Task decision = flow.DecideAsync(work);
        window.Answer(new CloseChoice(CloseWhileRunning.Stop, Remember: false));
        decision.GetAwaiter().GetResult();

        Assert.Equal(1, work.StopRequests);
        Assert.Equal(0, window.Closed, "The window must wait until the task is recorded.");
        work.End();
        Assert.Equal(1, window.Closed);
        Assert.True(flow.IsCloseConfirmed, "The close after stopping must not ask again.");
        Assert.Equal(CloseWhileRunning.Ask, CloseWhileRunningSetting.Value);
    });

    private static void TestBackgroundClosesAtTheEnd() => WithCloseSetting(CloseWhileRunning.Background, () =>
    {
        var window = new FakeClosingWindow();
        var work = new FakeWork { FileCount = 4, FileIndex = 1, Percent = 25 };

        new RunningCloseFlow(window).DecideAsync(work).GetAwaiter().GetResult();
        Assert.Equal(ProgressText(25, 2, 4), window.HiddenText);

        work.MoveTo(fileIndex: 3, percent: 75);
        Assert.Equal(ProgressText(75, 4, 4), window.TrayText);
        window.StopFromTray!();
        Assert.Equal(1, work.StopRequests);
        work.End();
        Assert.Equal(1, window.Closed);

        var single = new FakeClosingWindow();
        new RunningCloseFlow(single).DecideAsync(new FakeWork { Percent = 40 }).GetAwaiter().GetResult();
        Assert.Equal(Strings.F("ui_tray_processing", ("percent", "40")), single.HiddenText);
    });

    private static void TestReopenedWindowStaysOpen() => WithCloseSetting(CloseWhileRunning.Background, () =>
    {
        var window = new FakeClosingWindow();
        var flow = new RunningCloseFlow(window);
        var work = new FakeWork();

        flow.DecideAsync(work).GetAwaiter().GetResult();
        flow.LeaveBackground();
        work.MoveTo(fileIndex: 0, percent: 90);
        work.End();

        Assert.True(window.TrayText is null, "A window on screen has no tray text to update.");
        Assert.Equal(0, window.Closed, "A window that is on screen again must not close by itself.");
    });

    private static void TestWorkEndsDuringQuestion() => WithCloseSetting(CloseWhileRunning.Ask, () =>
    {
        var window = new FakeClosingWindow();
        var work = new FakeWork();

        Task decision = new RunningCloseFlow(window).DecideAsync(work);
        work.End();
        window.Answer(new CloseChoice(CloseWhileRunning.Background, Remember: false));
        decision.GetAwaiter().GetResult();

        Assert.Equal(1, window.Closed);
        Assert.True(window.HiddenText is null, "Finished work needs no tray icon.");
    });

    private static void TestRememberedAnswerIsUsed() => WithCloseSetting(CloseWhileRunning.Ask, () =>
    {
        var window = new FakeClosingWindow();
        int saved = 0;

        Task decision = new RunningCloseFlow(window).DecideAsync(new FakeWork(), () => saved++);
        window.Answer(new CloseChoice(CloseWhileRunning.Stop, Remember: true));
        decision.GetAwaiter().GetResult();
        Assert.Equal(CloseWhileRunning.Stop, CloseWhileRunningSetting.Value);
        Assert.Equal(1, saved);

        var next = new FakeClosingWindow();
        var work = new FakeWork();
        new RunningCloseFlow(next).DecideAsync(work).GetAwaiter().GetResult();
        Assert.Equal(0, next.Questions.Count);
        Assert.Equal(1, work.StopRequests);
    });

    private static string ProgressText(int percent, int current, int total) => Strings.F("ui_tray_processing_n_of_total",
        ("percent", percent.ToString(Strings.Culture)), ("current", current), ("total", total));

    private static void WithCloseSetting(CloseWhileRunning setting, Action test)
    {
        CloseWhileRunning previous = CloseWhileRunningSetting.Value;
        try
        {
            CloseWhileRunningSetting.Value = setting;
            test();
        }
        finally
        {
            CloseWhileRunningSetting.Value = previous;
        }
    }

    /// <summary>Records what the close flow does to its window; the test answers the question.</summary>
    private sealed class FakeClosingWindow : IRunningCloseWindow
    {
        private TaskCompletionSource<CloseChoice?>? _question;

        public List<(int RemainingFiles, int UnfinishedJobs)> Questions { get; } = [];
        public string? HiddenText { get; private set; }
        public string? TrayText { get; private set; }
        public Action? StopFromTray { get; private set; }
        public int Closed { get; private set; }

        public Task<CloseChoice?> AskAsync(int remainingFiles, int unfinishedJobs)
        {
            Questions.Add((remainingFiles, unfinishedJobs));
            _question = new TaskCompletionSource<CloseChoice?>();
            return _question.Task;
        }

        public void Answer(CloseChoice? choice) => _question!.SetResult(choice);

        public void HideToTray(string progressText, Action stop)
        {
            HiddenText = progressText;
            StopFromTray = stop;
        }

        public void ShowTrayProgress(string progressText) => TrayText = progressText;
        public void CloseWindow() => Closed++;
    }

    /// <summary>One running task that moves and ends when the test says so.</summary>
    private sealed class FakeWork : IConversionSession
    {
        public bool IsRunning { get; set; } = true;
        public string? TaskId => null;
        public int FileIndex { get; set; }
        public int FileCount { get; init; } = 1;
        public double Percent { get; set; }
        public int RemainingCount { get; init; } = 1;
        public bool CanPause => false;
        public int StopRequests { get; private set; }

        public event EventHandler? Changed;
        public event EventHandler? Finished;

        public void RequestPause() => throw new NotSupportedException("Closing never pauses.");
        public void Stop() => StopRequests++;

        public void MoveTo(int fileIndex, double percent)
        {
            FileIndex = fileIndex;
            Percent = percent;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void End()
        {
            IsRunning = false;
            Finished?.Invoke(this, EventArgs.Empty);
        }
    }
}
