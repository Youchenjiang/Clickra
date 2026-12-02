using System;
using Avalonia.Controls;
using Avalonia.Threading;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Views.Controls;

public partial class PrintOptionsView : UserControl
{
    private DateTime _printOpenedUtc;
    private ActionOptionsViewModel? _subscribedOptions;

    public PrintOptionsView()
    {
        InitializeComponent();
        _printOpenedUtc = DateTime.UtcNow;

        AttachedToVisualTree += (_, _) => ResetScrollPosition();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && IsVisible)
            {
                ResetScrollPosition();
            }
        };

        DataContextChanged += OnDataContextChanged;

        PrintOptionsScroller.AddHandler(RequestBringIntoViewEvent, (_, e) =>
        {
            if ((DateTime.UtcNow - _printOpenedUtc).TotalMilliseconds < 800)
            {
                e.Handled = true;
            }
        });
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedOptions is not null)
        {
            _subscribedOptions.PropertyChanged -= OnOptionsPropertyChanged;
            _subscribedOptions = null;
        }
        if (DataContext is IPrintOptionsHost { Options: { } options })
        {
            options.PropertyChanged += OnOptionsPropertyChanged;
            _subscribedOptions = options;
        }
    }

    private void OnOptionsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (IsVisible &&
            (e.PropertyName == nameof(ActionOptionsViewModel.HasPrinters) ||
             e.PropertyName == nameof(ActionOptionsViewModel.IsLoadingPrinters)))
        {
            ResetScrollPosition();
        }
    }

    private void ResetScrollPosition()
    {
        _printOpenedUtc = DateTime.UtcNow;
        PrintOptionsScroller.Offset = default;
        Dispatcher.UIThread.Post(() => PrintOptionsScroller.Offset = default, DispatcherPriority.Background);
    }
}
