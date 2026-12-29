using System;
using System.Threading.Tasks;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

/// <summary>What the user picked in 「還在處理，要關閉嗎？」; null when the dialog was closed with ✕ or Esc.</summary>
public sealed record CloseChoice(CloseWhileRunning Action, bool Remember);

/// <summary>What <see cref="RunningCloseFlow"/> needs from the window that is being closed.</summary>
public interface IRunningCloseWindow
{
    /// <summary>Asks whether to go on in the background or to stop; null keeps the window open.</summary>
    Task<CloseChoice?> AskAsync(int remainingFiles, int unfinishedJobs);

    /// <summary>Hides the window behind a tray icon whose menu can stop the work.</summary>
    void HideToTray(string progressText, Action stop);

    void ShowTrayProgress(string progressText);

    /// <summary>Removes the tray icon, if there is one, and closes the window.</summary>
    void CloseWindow();
}

/// <summary>
/// Closing a window while an <see cref="IConversionSession"/> is running (spec 4.5): asks what to do, then either
/// goes on in the system tray or stops and closes once Core finishes recording the task.
/// </summary>
public sealed class RunningCloseFlow(IRunningCloseWindow window)
{
    private bool _isAsking;
    private bool _isInBackground;

    public bool IsCloseConfirmed { get; private set; }

    /// <summary>Closes the window without asking.</summary>
    public void ConfirmClose()
    {
        _isInBackground = false;
        IsCloseConfirmed = true;
        window.CloseWindow();
    }

    /// <summary>The user opened the window again from the tray, so it no longer closes when the work is done.</summary>
    public void LeaveBackground() => _isInBackground = false;

    /// <summary>Whether the window has to stay open until <see cref="DecideAsync"/> is done.</summary>
    public bool MustStayOpen(IConversionSession session, bool isSystemShutdown) =>
        !IsCloseConfirmed && !isSystemShutdown && session.IsRunning;

    /// <summary>Finds out what to do with the running work, then does it. A second request while asking is ignored.</summary>
    public async Task DecideAsync(IConversionSession session, Action? onPreferenceSaved = null)
    {
        if (_isAsking) return;

        CloseWhileRunning action = CloseWhileRunningSetting.Value;
        if (action == CloseWhileRunning.Ask)
        {
            CloseChoice? choice = await AskOnceAsync(session);
            if (choice is null) return;
            if (choice.Remember)
            {
                CloseWhileRunningSetting.Value = choice.Action;
                onPreferenceSaved?.Invoke();
            }
            action = choice.Action;
        }

        if (!session.IsRunning)
        {
            ConfirmClose();
            return;
        }

        if (action == CloseWhileRunning.Background) ContinueInBackground(session);
        else StopThenClose(session);
    }

    private async Task<CloseChoice?> AskOnceAsync(IConversionSession session)
    {
        _isAsking = true;
        try
        {
            return await window.AskAsync(session.RemainingCount, session.ActiveJobCount);
        }
        finally
        {
            _isAsking = false;
        }
    }

    private void StopThenClose(IConversionSession session)
    {
        void OnFinished(object? sender, EventArgs e)
        {
            session.Finished -= OnFinished;
            ConfirmClose();
        }
        session.Finished += OnFinished;
        session.Stop();
    }

    private void ContinueInBackground(IConversionSession session)
    {
        void OnChanged(object? sender, EventArgs e)
        {
            if (_isInBackground) window.ShowTrayProgress(GetProgressText(session));
        }
        void OnFinished(object? sender, EventArgs e)
        {
            session.Changed -= OnChanged;
            session.Finished -= OnFinished;
            if (_isInBackground) ConfirmClose();
        }
        session.Changed += OnChanged;
        session.Finished += OnFinished;
        _isInBackground = true;
        window.HideToTray(GetProgressText(session), session.Stop);
    }

    private static string GetProgressText(IConversionSession session)
    {
        string percent = session.Percent.ToString("0", Strings.Culture);
        return session.FileCount > 1
            ? Strings.F("ui_tray_processing_n_of_total", ("percent", percent),
                ("current", Math.Min(session.FileIndex + 1, session.FileCount)), ("total", session.FileCount))
            : Strings.F("ui_tray_processing", ("percent", percent));
    }
}
