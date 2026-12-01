using System;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Clickra.Core.Storage;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Views;

public partial class CompactProgressWindow : Window
{
    private const int StaggerStepPx = 28;
    private const int ScreenMarginPx = 16;
    private DispatcherTimer? _autoCloseTimer;
    private readonly int _activeCountAtLaunch;
    private RunningCloseHandler? _closeHandler;
    private bool _closeAfterPasswordSkip;

    private RunningCloseHandler CloseHandler => _closeHandler ??= new RunningCloseHandler(this);

    public CompactProgressWindow()
    {
        InitializeComponent();
        FontFamily = FontFamily.Parse(Strings.FontFamily);

        if (!OperatingSystem.IsLinux())
        {
            WindowDecorations = WindowDecorations.Full;
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaTitleBarHeightHint = 36;
        }

        try { _activeCountAtLaunch = ClickraStorage.GetActiveTasks().Count; }
        catch { _activeCountAtLaunch = 0; }

        PointerEntered += (_, _) =>
        {
            if (DataContext is CompactProgressViewModel vm) vm.IsPointerHovered = true;
            StopAutoCloseTimer();
        };
        PointerExited += (_, _) =>
        {
            if (DataContext is CompactProgressViewModel vm)
            {
                vm.IsPointerHovered = false;
                if (vm.IsSucceeded && !vm.HasFallbackNotice) StartAutoCloseTimer();
            }
        };
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        PositionBottomRightStaggered();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is CompactProgressViewModel vm)
        {
            vm.PasswordPromptOpened += (_, _) => FlashTaskbar();
            vm.SucceededAutoCloseRequested += (_, _) =>
            {
                if (!IsPointerOver) StartAutoCloseTimer();
            };
            vm.Finished += (_, _) =>
            {
                if (_closeAfterPasswordSkip)
                {
                    CloseHandler.ConfirmClose();
                }
            };
        }
    }

    public void CloseForHandoff()
    {
        CloseHandler.ConfirmClose();
        Close();
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (CloseHandler.IsCloseConfirmed || e.CloseReason == WindowCloseReason.OSShutdown) return;
        if (DataContext is not CompactProgressViewModel vm) return;

        if (vm.IsNeedsPassword)
        {
            e.Cancel = true;
            _closeAfterPasswordSkip = true;
            vm.SkipPassword();
            return;
        }

        await CloseHandler.HandleClosingAsync(e, vm);
    }

    private void PositionBottomRightStaggered()
    {
        Screen? screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;

        double scale = screen.Scaling;
        PixelRect area = screen.WorkingArea;
        int w = (int)(Width * scale);
        int h = (int)(Height * scale);
        int margin = (int)(ScreenMarginPx * scale);
        int step = (int)(StaggerStepPx * scale);

        int baseX = area.Right - w - margin;
        int baseY = area.Bottom - h - margin;

        // Stagger down-right by 28 px per active task; wrap back to start if exceeding working area.
        int offsetIndex = _activeCountAtLaunch % 5;
        int x = baseX - (4 - offsetIndex) * step;
        int y = baseY - (4 - offsetIndex) * step;

        x = Math.Clamp(x, area.X + margin, Math.Max(area.X, area.Right - w - margin));
        y = Math.Clamp(y, area.Y + margin, Math.Max(area.Y, area.Bottom - h - margin));
        Position = new PixelPoint(x, y);
    }

    private void StartAutoCloseTimer()
    {
        _autoCloseTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _autoCloseTimer.Tick -= OnAutoCloseTick;
        _autoCloseTimer.Tick += OnAutoCloseTick;
        _autoCloseTimer.Start();
    }

    private void StopAutoCloseTimer()
    {
        _autoCloseTimer?.Stop();
    }

    private void OnAutoCloseTick(object? sender, EventArgs e)
    {
        _autoCloseTimer?.Stop();
        if (!IsPointerOver) Close();
    }

    private void FlashTaskbar()
    {
        if (!OperatingSystem.IsWindows()) return;
        IntPtr? hwnd = TryGetPlatformHandle()?.Handle;
        if (hwnd is null || hwnd.Value == IntPtr.Zero) return;

        var fwi = new FlashWindowInfo(
            (uint)Marshal.SizeOf<FlashWindowInfo>(),
            hwnd.Value,
            3 | 12, // FLASHW_ALL | FLASHW_TIMERNOFG
            3,
            0);
        FlashWindowEx(ref fwi);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct FlashWindowInfo(uint cbSize, IntPtr hwnd, uint dwFlags, uint uCount, uint dwTimeout)
    {
        private readonly uint _cbSize = cbSize;
        private readonly IntPtr _hwnd = hwnd;
        private readonly uint _dwFlags = dwFlags;
        private readonly uint _uCount = uCount;
        private readonly uint _dwTimeout = dwTimeout;
    }

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashWindowInfo pwfi);
}
