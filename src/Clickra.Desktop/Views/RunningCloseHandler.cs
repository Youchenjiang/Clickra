using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Views;

/// <summary>
/// Shared handler for closing a window while an <see cref="IConversionSession"/> is running. It owns the dialog
/// and the tray icon; <see cref="RunningCloseFlow"/> decides what happens.
/// </summary>
public sealed class RunningCloseHandler : IRunningCloseWindow
{
    private readonly Window _window;
    private readonly RunningCloseFlow _flow;
    private TrayIcon? _tray;
    private NativeMenuItem? _trayProgress;

    public RunningCloseHandler(Window window)
    {
        _window = window;
        _flow = new RunningCloseFlow(this);
    }

    public bool IsCloseConfirmed => _flow.IsCloseConfirmed;

    public void ConfirmClose() => _flow.ConfirmClose();

    public async Task HandleClosingAsync(WindowClosingEventArgs e, IConversionSession session, Action? onPreferenceSaved = null)
    {
        if (!_flow.MustStayOpen(session, e.CloseReason == WindowCloseReason.OSShutdown)) return;

        // Before the first await: Avalonia reads it as soon as this method returns.
        e.Cancel = true;
        await _flow.DecideAsync(session, onPreferenceSaved);
    }

    Task<CloseChoice?> IRunningCloseWindow.AskAsync(int remainingFiles, int unfinishedJobs) =>
        Dialogs.AskCloseAsync(_window, remainingFiles, unfinishedJobs);

    void IRunningCloseWindow.CloseWindow()
    {
        RemoveTray();
        _window.Close();
    }

    void IRunningCloseWindow.HideToTray(string progressText, Action stop)
    {
        _trayProgress = new NativeMenuItem { IsEnabled = false };
        var show = new NativeMenuItem(Strings.T("ui_tray_show_window"));
        show.Click += (_, _) => RestoreFromTray();
        var stopItem = new NativeMenuItem(Strings.T("ui_common_stop"));
        stopItem.Click += (_, _) => stop();
        _tray = new TrayIcon
        {
            Icon = _window.Icon,
            Menu = new NativeMenu { _trayProgress, new NativeMenuItemSeparator(), show, stopItem },
        };
        _tray.Clicked += (_, _) => RestoreFromTray();
        if (Application.Current is { } app) TrayIcon.SetIcons(app, new TrayIcons { _tray });

        SetTrayText(progressText);
        _window.Hide();
    }

    void IRunningCloseWindow.ShowTrayProgress(string progressText) => SetTrayText(progressText);

    private void SetTrayText(string text)
    {
        if (_tray is null || _trayProgress is null) return;
        _trayProgress.Header = text;
        _tray.ToolTipText = Strings.F("ui_tray_tooltip", ("text", text));
    }

    private void RestoreFromTray()
    {
        _flow.LeaveBackground();
        RemoveTray();
        _window.Show();
        _window.Activate();
    }

    private void RemoveTray()
    {
        if (_tray is null) return;
        if (Application.Current is { } app) TrayIcon.SetIcons(app, new TrayIcons());
        _tray.Dispose();
        _tray = null;
        _trayProgress = null;
    }
}
