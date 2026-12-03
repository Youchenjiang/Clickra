using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Views;

/// <summary>
/// Shared handler for closing a window while an <see cref="IConversionSession"/> is running:
/// asks via <see cref="Dialogs.AskCloseAsync"/>, then either continues in the system tray
/// or stops and closes once Core finishes recording the task.
/// </summary>
public sealed class RunningCloseHandler
{
    private readonly Window _window;
    private bool _closeConfirmed;
    private bool _askingClose;
    private TrayIcon? _tray;
    private NativeMenuItem? _trayProgress;

    public RunningCloseHandler(Window window)
    {
        _window = window;
    }

    public bool IsCloseConfirmed => _closeConfirmed;

    public void ConfirmClose()
    {
        RemoveTray();
        _closeConfirmed = true;
        _window.Close();
    }

    public async Task HandleClosingAsync(WindowClosingEventArgs e, IConversionSession session, Action? onPreferenceSaved = null)
    {
        if (_closeConfirmed || e.CloseReason == WindowCloseReason.OSShutdown) return;
        if (!session.IsRunning) return;

        e.Cancel = true;
        if (_askingClose) return;

        CloseWhileRunning action = CloseWhileRunningSetting.Value;
        if (action == CloseWhileRunning.Ask)
        {
            _askingClose = true;
            CloseChoice? choice;
            try { choice = await Dialogs.AskCloseAsync(_window, session.RemainingCount, session.ActiveJobCount); }
            finally { _askingClose = false; }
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
        _trayProgress = new NativeMenuItem { IsEnabled = false };
        var show = new NativeMenuItem(Strings.T("ui_tray_show_window"));
        show.Click += (_, _) => RestoreFromTray();
        var stop = new NativeMenuItem(Strings.T("ui_common_stop"));
        stop.Click += (_, _) => session.Stop();
        _tray = new TrayIcon
        {
            Icon = _window.Icon,
            Menu = new NativeMenu { _trayProgress, new NativeMenuItemSeparator(), show, stop },
        };
        _tray.Clicked += (_, _) => RestoreFromTray();
        if (Application.Current is { } app) TrayIcon.SetIcons(app, new TrayIcons { _tray });

        void OnChanged(object? sender, EventArgs e) => UpdateTray(session);
        void OnFinished(object? sender, EventArgs e)
        {
            session.Changed -= OnChanged;
            session.Finished -= OnFinished;
            if (_tray is null) return;
            ConfirmClose();
        }
        session.Changed += OnChanged;
        session.Finished += OnFinished;
        UpdateTray(session);
        _window.Hide();
    }

    private void UpdateTray(IConversionSession session)
    {
        if (_tray is null || _trayProgress is null) return;
        string percent = session.Percent.ToString("0", Strings.Culture);
        string text = session.FileCount > 1
            ? Strings.F("ui_tray_processing_n_of_total", ("percent", percent),
                ("current", Math.Min(session.FileIndex + 1, session.FileCount)), ("total", session.FileCount))
            : Strings.F("ui_tray_processing", ("percent", percent));
        _trayProgress.Header = text;
        _tray.ToolTipText = Strings.F("ui_tray_tooltip", ("text", text));
    }

    private void RestoreFromTray()
    {
        RemoveTray();
        _window.Show();
        _window.Activate();
    }

    public void RemoveTray()
    {
        if (_tray is null) return;
        if (Application.Current is { } app) TrayIcon.SetIcons(app, new TrayIcons());
        _tray.Dispose();
        _tray = null;
        _trayProgress = null;
    }
}
