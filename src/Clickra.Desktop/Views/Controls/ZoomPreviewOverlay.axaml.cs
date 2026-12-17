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
        ToolbarGrid.SizeChanged += (_, _) => UpdateToolbarLayout();
        SplitPreviewScroll.SizeChanged += (_, _) => UpdateViewport();
        SplitPreviewScroll.AddHandler(PointerWheelChangedEvent, OnPreviewWheel, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => { UpdateViewport(); UpdateToolbarLayout(); };
        AttachedToVisualTree += OnAttachedToVisualTree;
        DetachedFromVisualTree += OnDetachedFromVisualTree;
        PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty && IsVisible)
            {
                UpdateViewport();
                UpdateToolbarLayout();
            }
        };
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2325", Justification = "Accesses XAML controls")]
    private void UpdateToolbarLayout()
    {
        double width = ToolbarGrid.Bounds.Width;
        if (width <= 0) return;

        var inf = new Size(double.PositiveInfinity, double.PositiveInfinity);
        BackButton.Measure(inf);
        PageNavPanel.Measure(inf);
        ZoomPanel.Measure(inf);
        double needed = BackButton.DesiredSize.Width + PageNavPanel.DesiredSize.Width + ZoomPanel.DesiredSize.Width + 48;
        if (CustomActionPanel.IsVisible)
        {
            CustomActionPanel.Measure(inf);
            needed += CustomActionPanel.DesiredSize.Width + 12;
        }

        bool singleRow = width >= needed;
        if (singleRow)
        {
            Grid.SetRow(PageNavPanel, 0);
            Grid.SetColumn(PageNavPanel, 2);
            Grid.SetColumnSpan(PageNavPanel, 1);
            PageNavPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;

            Grid.SetRow(ZoomPanel, 0);
            Grid.SetColumn(ZoomPanel, 4);
            Grid.SetColumnSpan(ZoomPanel, 1);
            ZoomPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;

            Grid.SetRow(CustomActionPanel, 0);
            Grid.SetColumn(CustomActionPanel, 5);
            Grid.SetColumnSpan(CustomActionPanel, 1);
            CustomActionPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        }
        else
        {
            Grid.SetRow(PageNavPanel, 0);
            Grid.SetColumn(PageNavPanel, 2);
            Grid.SetColumnSpan(PageNavPanel, 4);
            PageNavPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;

            Grid.SetRow(ZoomPanel, 1);
            Grid.SetColumn(ZoomPanel, 0);
            Grid.SetColumnSpan(ZoomPanel, 3);
            ZoomPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;

            Grid.SetRow(CustomActionPanel, 1);
            Grid.SetColumn(CustomActionPanel, 3);
            Grid.SetColumnSpan(CustomActionPanel, 3);
            CustomActionPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
        }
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
