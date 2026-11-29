using System;
using Avalonia.Controls;
using Avalonia.Media;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.Views;

public partial class CompactProgressWindow : Window
{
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
    }
}
