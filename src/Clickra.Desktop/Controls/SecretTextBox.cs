using System;
using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Clickra.Desktop.L10n;
using IconPath = Avalonia.Controls.Shapes.Path;

namespace Clickra.Desktop.Controls;

/// <summary>
/// The box for a password or an API key (spec 7, 密碼與金鑰欄位). What is typed starts hidden and an eye button at the
/// right end shows it or hides it again. The input method is off while the caret is in the box, so a Chinese,
/// Japanese or Korean input method cannot turn the keys into other characters; pasting still takes any text.
/// </summary>
public sealed class SecretTextBox : TextBox
{
    // Drawn on the shared 24 x 24 grid, like every line icon (Styles/Controls.axaml, Viewbox.ic).
    private const string EyeIcon = "M2,12 C5,6.5 8.5,5 12,5 C15.5,5 19,6.5 22,12 C19,17.5 15.5,19 12,19 C8.5,19 5,17.5 2,12 Z M12,9 A3,3 0 1 1 11.99,9 Z";
    private const string EyeOffIcon = EyeIcon + " M4,20 L20,4";

    public static readonly StyledProperty<bool> IsTextShownProperty =
        AvaloniaProperty.Register<SecretTextBox, bool>(nameof(IsTextShown));

    public static readonly StyledProperty<ICommand?> SubmitCommandProperty =
        AvaloniaProperty.Register<SecretTextBox, ICommand?>(nameof(SubmitCommand));

    private readonly IconPath _eyeIcon = new() { Data = Geometry.Parse(EyeIcon) };
    private readonly Button _eyeButton;
    private bool _eyeFocusedByPointer;

    static SecretTextBox()
    {
        PasswordCharProperty.OverrideDefaultValue<SecretTextBox>('●');
    }

    public SecretTextBox()
    {
        var grid = new Canvas { Width = 24, Height = 24 };
        grid.Children.Add(_eyeIcon);
        _eyeButton = new Button
        {
            Content = new Viewbox { Width = 18, Height = 18, Child = grid, Classes = { "ic" } },
            Classes = { "eye" },
        };
        _eyeButton.GotFocus += OnEyeGotFocus;
        _eyeButton.Click += OnEyeClick;
        InnerRightContent = _eyeButton;
        UpdateEye();
    }

    /// <summary>Looks and behaves like every other text box; only the parts above are added.</summary>
    protected override Type StyleKeyOverride => typeof(TextBox);

    /// <summary>Whether the text can be read. It stays as the user set it, also when the caret leaves the box.</summary>
    public bool IsTextShown
    {
        get => GetValue(IsTextShownProperty);
        set => SetValue(IsTextShownProperty, value);
    }

    /// <summary>What Enter does: the same as the button this box belongs to. Empty where there is no such button.</summary>
    public ICommand? SubmitCommand
    {
        get => GetValue(SubmitCommandProperty);
        set => SetValue(SubmitCommandProperty, value);
    }

    /// <summary>
    /// macOS keeps its input method: without one, Avalonia types there from the bare key, which loses the
    /// accents made with dead keys.
    /// </summary>
    public static bool TurnsInputMethodOff => !OperatingSystem.IsMacOS();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsTextShownProperty)
        {
            RevealPassword = IsTextShown;
            UpdateEye();
        }
    }

    // Focus and key events of the eye button bubble up to the box. The box must not answer them as its own:
    // TextBox would show a caret, hide the text again or let Backspace on the button delete characters.
    private bool IsFromEye(RoutedEventArgs e) => !ReferenceEquals(e.Source, this);

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        if (IsFromEye(e)) return;
        base.OnGotFocus(e);
        if (TurnsInputMethodOff) Dispatcher.UIThread.Post(TurnInputMethodOff);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        if (IsFromEye(e)) return;
        base.OnLostFocus(e);
        SetCurrentValue(RevealPasswordProperty, IsTextShown); // TextBox hides the text whenever it loses the focus.
        if (TurnsInputMethodOff) Dispatcher.UIThread.Post(AllowInputMethod);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (IsFromEye(e)) return;
        // While an input method is composing, Avalonia reports its Enter as ImeProcessed, not as Enter.
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && SubmitCommand is { } submit)
        {
            e.Handled = true;
            Submit(submit);
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (!IsFromEye(e)) base.OnTextInput(e);
    }

    // Avalonia disconnects the input method from the window only when the focused control changes from "has an
    // input method" to "has none". A window where nothing was typed yet (the right-click window) still has the
    // one Windows gave it, so a box that never allows an input method would leave it connected. That is why the
    // box allows it until it has the focus and turns it off afterwards.
    private void TurnInputMethodOff()
    {
        if (IsFocused) InputMethod.SetIsInputMethodEnabled(this, false);
    }

    private void AllowInputMethod()
    {
        if (!IsFocused) InputMethod.SetIsInputMethodEnabled(this, true);
    }

    private void Submit(ICommand submit)
    {
        if (!submit.CanExecute(null)) return;
        submit.Execute(null);
        if (IsEffectivelyVisible) return;
        // The box is gone while the password is tried. A wrong password, or the next file, brings it back.
        LayoutUpdated -= TakeFocusBack;
        LayoutUpdated += TakeFocusBack;
    }

    private void TakeFocusBack(object? sender, EventArgs e)
    {
        if (!IsEffectivelyVisible) return;
        LayoutUpdated -= TakeFocusBack;
        if (TopLevel.GetTopLevel(this) is Window { IsActive: true } window && window.FocusManager?.GetFocusedElement() is not TextBox) Focus();
    }

    private void OnEyeGotFocus(object? sender, FocusChangedEventArgs e) =>
        _eyeFocusedByPointer = e.NavigationMethod == NavigationMethod.Pointer;

    private void OnEyeClick(object? sender, RoutedEventArgs e)
    {
        SetCurrentValue(IsTextShownProperty, !IsTextShown);
        if (_eyeFocusedByPointer) Focus(); // After a click the user goes on typing; from the keyboard the button keeps the focus.
    }

    private void UpdateEye()
    {
        string name = Strings.T(IsTextShown ? "ui_secret_hide" : "ui_secret_show");
        _eyeIcon.Data = Geometry.Parse(IsTextShown ? EyeOffIcon : EyeIcon);
        ToolTip.SetTip(_eyeButton, name);
        AutomationProperties.SetName(_eyeButton, name);
    }
}
