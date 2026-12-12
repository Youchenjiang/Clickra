using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Views.Controls;

public partial class ZoomPreviewOverlay : UserControl
{
    private TopLevel? _hookedTopLevel;

    public ZoomPreviewOverlay()
    {
        InitializeComponent();
        SplitPreviewScroll.SizeChanged += (_, _) => UpdateViewport();
        SplitPreviewScroll.AddHandler(PointerWheelChangedEvent, OnPreviewWheel, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => UpdateViewport();
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty && IsVisible)
            {
                UpdateViewport();
            }
        };
    }

    private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } top && !ReferenceEquals(top, _hookedTopLevel))
        {
            if (_hookedTopLevel is not null) _hookedTopLevel.RemoveHandler(KeyDownEvent, OnPreviewKeyDown);
            top.AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
            _hookedTopLevel = top;
        }
        UpdateViewport();
    }

    private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_hookedTopLevel is not null)
        {
            _hookedTopLevel.RemoveHandler(KeyDownEvent, OnPreviewKeyDown);
            _hookedTopLevel = null;
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ZoomPreviewViewModel { IsOpen: true } zoom) return;
        if (e.Key == Key.Left) zoom.Previous();
        else if (e.Key == Key.Right) zoom.Next();
        else if (e.Key == Key.Escape) zoom.Close();
        else if (e.Key is Key.OemPlus or Key.Add && HasZoomModifier(e.KeyModifiers)) zoom.ZoomIn();
        else if (e.Key is Key.OemMinus or Key.Subtract && HasZoomModifier(e.KeyModifiers)) zoom.ZoomOut();
        else return;
        e.Handled = true;
    }

    private void OnPreviewWheel(object? sender, PointerWheelEventArgs e)
    {
        if (!HasZoomModifier(e.KeyModifiers) || DataContext is not ZoomPreviewViewModel { IsOpen: true } zoom) return;
        if (e.Delta.Y > 0) zoom.ZoomIn();
        else if (e.Delta.Y < 0) zoom.ZoomOut();
        e.Handled = true;
    }

    private static bool HasZoomModifier(KeyModifiers modifiers) =>
        modifiers.HasFlag(KeyModifiers.Control) ||
        (OperatingSystem.IsMacOS() && modifiers.HasFlag(KeyModifiers.Meta));

    private void UpdateViewport()
    {
        if (DataContext is not ZoomPreviewViewModel zoom) return;
        Size size = SplitPreviewScroll.Bounds.Size;
        if (size.Width <= 32 || size.Height <= 32)
        {
            size = Bounds.Size;
        }
        if (size.Width > 32 && size.Height > 32)
        {
            zoom.SetViewport(size.Width - 32, size.Height - 32, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        }
    }
}
