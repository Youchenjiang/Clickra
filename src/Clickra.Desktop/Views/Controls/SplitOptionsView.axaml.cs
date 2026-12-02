using Avalonia.Controls;
using Avalonia.Input;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Views.Controls;

public partial class SplitOptionsView : UserControl
{
    public SplitOptionsView()
    {
        InitializeComponent();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S2325:Methods and properties that don't access instance data should be static", Justification = "XAML event handler")]
    private void OnSplitPageDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SplitPageViewModel page) page.OpenPreview();
    }
}
