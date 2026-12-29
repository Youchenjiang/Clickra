using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Threading;

namespace Clickra.Desktop.Controls;

/// <summary>
/// The box for a password or an API key (spec 7, 密碼與金鑰欄位). The input method is off while the caret is in the
/// box, so a Chinese, Japanese or Korean input method cannot turn the keys into other characters; pasting still
/// takes any text.
/// </summary>
public sealed class SecretTextBox : TextBox
{
    static SecretTextBox()
    {
        PasswordCharProperty.OverrideDefaultValue<SecretTextBox>('●');
    }

    /// <summary>Looks and behaves like every other text box.</summary>
    protected override Type StyleKeyOverride => typeof(TextBox);

    /// <summary>
    /// macOS keeps its input method: without one, Avalonia types there from the bare key, which loses the
    /// accents made with dead keys.
    /// </summary>
    public static bool TurnsInputMethodOff => !OperatingSystem.IsMacOS();

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (TurnsInputMethodOff) Dispatcher.UIThread.Post(TurnInputMethodOff);
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        if (TurnsInputMethodOff) Dispatcher.UIThread.Post(AllowInputMethod);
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
}
