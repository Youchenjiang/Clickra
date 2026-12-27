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
        if (DataContext is CompactProgressViewModel { IsOptions: true })
        {
            Activate();
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is CompactProgressViewModel vm)
        {
            if (vm.IsOptions)
            {
                Width = vm.ExpandedWidth;
                Height = vm.ExpandedHeight;
                ShowActivated = true;
                PositionCenteredOnCursorScreen();
            }
            else
            {
                PositionBottomRightStaggered();
            }
            AttachViewModelHandlers(vm);
        }
    }

    private void AttachViewModelHandlers(CompactProgressViewModel vm)
    {
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CompactProgressViewModel.IsZoomOpen))
            {
                if (vm.IsZoomOpen)
                {
                    ResizeKeepingCenter(Math.Max(vm.ExpandedWidth, 880), Math.Max(vm.ExpandedHeight, 640));
                }
                else if (vm.IsOptions)
                {
                    ResizeKeepingCenter(vm.ExpandedWidth, vm.ExpandedHeight);
                }
            }
        };
            vm.OptionsConfirmed += (_, _) =>
            {
                OptionsContentHost.Children.Clear();
                Width = 440;
                Height = 200;
                ShowActivated = false;
            };
            vm.OptionsCancelled += (_, _) =>
            {
                CloseHandler.ConfirmClose();
                Close();
            };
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

        if (vm.IsOptions)
        {
            return;
        }

        if (vm.IsNeedsPassword)
        {
            e.Cancel = true;
            int remaining = vm.CanSkipPassword ? Math.Max(2, vm.RemainingCount) : 1;
            bool cancelRest = await Dialogs.AskPasswordCloseAsync(this, remaining);
            if (!cancelRest) return;
            _closeAfterPasswordSkip = true;
            vm.Stop();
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
        (int w, int h) = ClampToWorkingArea(area, scale);
        Position = CalculateBottomRightStaggeredPosition(area, scale, w / scale, h / scale, _activeCountAtLaunch);
    }

    public static PixelPoint CalculateBottomRightStaggeredPosition(PixelRect area, double scale, double width, double height, int activeCount)
    {
        int w = (int)Math.Round(width * scale);
        int h = (int)Math.Round(height * scale);
        int margin = (int)(ScreenMarginPx * scale);
        int step = (int)(StaggerStepPx * scale);

        int baseX = area.Right - w - margin;
        int baseY = area.Bottom - h - margin;

        // Stagger down-right by 28 px per active task; wrap back to start if exceeding working area.
        int offsetIndex = activeCount % 5;
        int x = baseX - (4 - offsetIndex) * step;
        int y = baseY - (4 - offsetIndex) * step;

        x = Math.Clamp(x, area.X + margin, Math.Max(area.X, area.Right - w - margin));
        y = Math.Clamp(y, area.Y + margin, Math.Max(area.Y, area.Bottom - h - margin));
        return new PixelPoint(x, y);
    }

    private void ResizeKeepingCenter(double targetWidth, double targetHeight)
    {
        double oldWidth = Width > 0 ? Width : targetWidth;
        double oldHeight = Height > 0 ? Height : targetHeight;

        Screen? screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            Width = targetWidth;
            Height = targetHeight;
            return;
        }

        double scale = screen.Scaling;
        PixelRect area = screen.WorkingArea;
        int oldW = (int)Math.Round(oldWidth * scale);
        int oldH = (int)Math.Round(oldHeight * scale);
        int centerX = Position.X + oldW / 2;
        int centerY = Position.Y + oldH / 2;

        Width = targetWidth;
        Height = targetHeight;
        (int newW, int newH) = ClampToWorkingArea(area, scale);

        int x = Math.Clamp(centerX - newW / 2, area.X, Math.Max(area.X, area.Right - newW));
        int y = Math.Clamp(centerY - newH / 2, area.Y, Math.Max(area.Y, area.Bottom - newH));
        Position = new PixelPoint(x, y);
    }

    private void PositionCenteredOnCursorScreen()
    {
        Screen? screen = null;
        if (OperatingSystem.IsWindows() && GetCursorPos(out NativePoint pt))
        {
            screen = Screens.ScreenFromPoint(new PixelPoint(pt.X, pt.Y));
        }
        screen ??= Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null) return;

        double scale = screen.Scaling;
        PixelRect area = screen.WorkingArea;
        (int w, int h) = ClampToWorkingArea(area, scale);
        Position = CalculateCenteredPosition(area, scale, w / scale, h / scale);
    }

    public static PixelPoint CalculateCenteredPosition(PixelRect area, double scale, double width, double height)
    {
        int w = (int)Math.Round(width * scale);
        int h = (int)Math.Round(height * scale);
        int x = area.X + (area.Width - w) / 2;
        int y = area.Y + (area.Height - h) / 2;

        x = Math.Clamp(x, area.X, Math.Max(area.X, area.Right - w));
        y = Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - h));
        return new PixelPoint(x, y);
    }

    private (int WidthPx, int HeightPx) ClampToWorkingArea(PixelRect area, double scale)
    {
        double maxLogicalW = Math.Max(440, area.Width / scale);
        double maxLogicalH = Math.Max(200, area.Height / scale);
        if (Width > maxLogicalW) Width = maxLogicalW;
        if (Height > maxLogicalH) Height = maxLogicalH;
        return ((int)(Width * scale), (int)(Height * scale));
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint
    {
        public readonly int X;
        public readonly int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint lpPoint);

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
