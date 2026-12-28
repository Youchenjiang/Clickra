using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.Views;

/// <summary>What the user picked in 「還在處理，要關閉嗎？」; null when the dialog was closed with ✕ or Esc.</summary>
public sealed record CloseChoice(CloseWhileRunning Action, bool Remember);

/// <summary>Small modal dialogs built in code. Buttons: primary at the right, cancel to its left (spec 7).</summary>
public static class Dialogs
{
    /// <summary>Style class shared by secondary buttons and secondary text (Styles/Controls.axaml).</summary>
    private const string SecondaryClass = "secondary";

    public static async Task<bool> ConfirmAsync(Window owner, string title, string body, string confirmText, bool danger)
    {
        Window dialog = CreateWindow(owner, 400);
        var cancel = new Button { Content = Strings.T("ui_common_cancel"), MinHeight = 36, Padding = new Thickness(18, 0) };
        cancel.Classes.Add(SecondaryClass);
        var confirm = new Button { Content = confirmText, MinHeight = 36, Padding = new Thickness(18, 0), FontSize = 14 };
        confirm.Classes.Add(danger ? "danger" : "primary");
        cancel.Click += (_, _) => dialog.Close(false);
        confirm.Click += (_, _) => dialog.Close(true);

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 20, 24, 20),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                Secondary(body),
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Margin = new Thickness(0, 16, 0, 0),
                    Children = { cancel, confirm },
                },
            },
        };
        bool? result = await dialog.ShowDialog<bool?>(owner);
        return result == true;
    }

    /// <summary>
    /// Spec 4.5: closing the window while files are being processed. Two large choices; ✕ or Esc keeps the
    /// window open. 「下次不再詢問」 saves the choice to Settings › 行為.
    /// </summary>
    public static Task<CloseChoice?> AskCloseAsync(Window owner, int remaining, int unfinishedJobs = 0)
    {
        Window dialog = CreateWindow(owner, 420);
        var remember = new CheckBox { Content = Strings.T("ui_close_dont_ask_again"), FontSize = 13 };
        ToolTip.SetTip(remember, Strings.T("ui_close_you_can_change_this_later"));

        Button background = ChoiceButton(Strings.T("ui_close_continue_in_background"),
            "M3,5 H21 V16 H3 Z M8,20 H16 M12,16 V20", accent: true);
        Button stop = ChoiceButton(remaining > 0 ? Strings.F("ui_close_stop_remaining", ("count", remaining)) : Strings.T("ui_close_cancel_task"),
            "M12,3 A9,9 0 1 1 11.99,3 Z M9,9 H15 V15 H9 Z", accent: false);
        background.Click += (_, _) => dialog.Close(new CloseChoice(CloseWhileRunning.Background, remember.IsChecked == true));
        stop.Click += (_, _) => dialog.Close(new CloseChoice(CloseWhileRunning.Stop, remember.IsChecked == true));

        string title = unfinishedJobs > 0
            ? Strings.F("ui_close_unfinished_jobs_count", ("count", unfinishedJobs))
            : Strings.T("ui_close_still_processing_close_anyway");

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 20, 24, 20),
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 6) },
                background,
                stop,
                remember,
            },
        };
        return dialog.ShowDialog<CloseChoice?>(owner);
    }

    public static Task<bool> AskPasswordCloseAsync(Window owner, int remaining)
    {
        Window dialog = CreateWindow(owner, 420);
        string title = remaining > 1
            ? Strings.F("ui_compact_password_close_title_multi", ("count", remaining))
            : Strings.T("ui_compact_password_close_title_single");

        var cancelRest = new Button { Content = Strings.T("ui_common_cancel_rest"), Classes = { "primary" }, MinHeight = 36, Padding = new Thickness(16, 0) };
        var goBack = new Button { Content = Strings.T("ui_compact_password_close_back"), Classes = { SecondaryClass }, MinHeight = 36, Padding = new Thickness(16, 0) };
        cancelRest.Click += (_, _) => dialog.Close(true);
        goBack.Click += (_, _) => dialog.Close(false);

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 20, 24, 20),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { goBack, cancelRest },
                },
            },
        };
        return dialog.ShowDialog<bool>(owner);
    }

    private static Button ChoiceButton(string text, string icon, bool accent)
    {
        // Same 24 × 24 grid and stroke as every other line icon (Styles/Controls.axaml, Viewbox.ic).
        var path = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(icon) };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, path.GetResourceObservable(accent ? "Clk.Accent" : "Clk.Text"));
        var glyph = new Viewbox
        {
            Width = 20,
            Height = 20,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Canvas { Width = 24, Height = 24, Children = { path } },
        };
        glyph.Classes.Add("ic");
        var button = new Button
        {
            MinHeight = 56,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(18, 0),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(accent ? 2 : 1),
            FontSize = 15,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                Children = { glyph, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        button.Classes.Add(SecondaryClass);
        if (accent) button.Bind(Button.BorderBrushProperty, button.GetResourceObservable("Clk.Accent"));
        return button;
    }

    private static TextBlock Secondary(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 14, TextWrapping = TextWrapping.Wrap };
        block.Classes.Add(SecondaryClass);
        return block;
    }

    private static Window CreateWindow(Window owner, double width)
    {
        var dialog = new Window
        {
            Title = "Clickra",
            Width = width,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            FontFamily = owner.FontFamily,
            FontSize = 14,
            Icon = owner.Icon,
        };
        dialog.Bind(Window.BackgroundProperty, dialog.GetResourceObservable("Clk.Bg"));
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) dialog.Close(null);
        };
        if (OperatingSystem.IsWindows())
        {
            dialog.Opened += (_, _) =>
            {
                IntPtr? hwnd = dialog.TryGetPlatformHandle()?.Handle;
                if (hwnd is not null && hwnd.Value != IntPtr.Zero)
                {
                    const int gwlStyle = -16;
                    const int wsMaximizeBox = 0x00010000;
                    const int wsMinimizeBox = 0x00020000;
                    int style = GetWindowLong(hwnd.Value, gwlStyle);
                    _ = SetWindowLong(hwnd.Value, gwlStyle, style & ~wsMaximizeBox & ~wsMinimizeBox);
                }
            };
        }
        return dialog;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
