using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Clickra.Desktop.Controls;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.Tests;

/// <summary>The box for passwords and API keys: no input method, a button that shows the text, Enter.</summary>
static partial class TestSuite
{
    private const string TypedSecret = "ab1";

    public static void RegisterSecretTextBoxTests(TestRunner runner)
    {
        runner.Run("Secret box: the input method is off only while the caret is in the box", () => WithSecretBox(CheckInputMethod));
        runner.Run("Secret box: a click on the eye shows and hides the text and typing goes on", () => WithSecretBox(CheckEyeByMouse));
        runner.Run("Secret box: the eye works from the keyboard and its keys leave the text alone", () => WithSecretBox(CheckEyeByKeyboard));
        runner.Run("Secret box: Enter sends once, never while an input method is composing", () => WithSecretBox(CheckEnter));
        runner.Run("Secret box: the caret comes back when the box is asked again after Enter", () => WithSecretBox(CheckFocusComesBack));
        runner.RunGuard("Secret box: every hidden field in the views is a SecretTextBox", GuardHiddenFieldsUseSecretBox);
    }

    private sealed class CountingCommand(Action run) : System.Windows.Input.ICommand
    {
        private bool _isEnabled = true;

        public event EventHandler? CanExecuteChanged;

        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                _isEnabled = value;
                CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool CanExecute(object? parameter) => _isEnabled;

        public void Execute(object? parameter) => run();
    }

    private sealed class SecretBoxScene
    {
        public SecretBoxScene()
        {
            Box = new SecretTextBox();
            Row = new StackPanel { Children = { Box } };
            Plain = new TextBox();
            Window = new Window { Width = 440, Height = 200, Content = new StackPanel { Children = { Row, Plain } } };
        }

        public SecretTextBox Box { get; }
        public StackPanel Row { get; }
        public TextBox Plain { get; }
        public Window Window { get; }
        public Button Eye => Box.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("eye"));

        public void Focus(Control control)
        {
            control.Focus();
            Settle();
        }

        public void Press(PhysicalKey key)
        {
            Window.KeyPressQwerty(key, RawInputModifiers.None);
            Window.KeyReleaseQwerty(key, RawInputModifiers.None);
            Settle();
        }

        public void ClickEye()
        {
            var center = new Point(Eye.Bounds.Width / 2, Eye.Bounds.Height / 2);
            Point at = Eye.TranslatePoint(center, Window) ?? throw new InvalidOperationException("The eye must be on screen.");
            Window.MouseMove(at);
            Window.MouseDown(at, MouseButton.Left);
            Window.MouseUp(at, MouseButton.Left);
            Settle();
        }

        public void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            Window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static void WithSecretBox(Action<SecretBoxScene> check) => RunOnUiThread(_ =>
    {
        var scene = new SecretBoxScene();
        try
        {
            scene.Window.Show();
            scene.Window.Activate();
            scene.Settle();
            check(scene);
        }
        finally
        {
            scene.Window.Close();
        }

        return Task.CompletedTask;
    });

    private static void CheckInputMethod(SecretBoxScene scene)
    {
        // Allowed before the first focus on purpose: Avalonia only disconnects the input method from the window
        // on a change, and a window where nothing was typed yet still has the one Windows gave it.
        Assert.True(InputMethod.GetIsInputMethodEnabled(scene.Box), "The box must start with the input method allowed.");
        scene.Focus(scene.Box);
        Assert.Equal(!SecretTextBox.TurnsInputMethodOff, InputMethod.GetIsInputMethodEnabled(scene.Box));
        scene.Focus(scene.Plain);
        Assert.True(InputMethod.GetIsInputMethodEnabled(scene.Box) && InputMethod.GetIsInputMethodEnabled(scene.Plain),
            "Leaving the box must give the input method back.");
        scene.Box.Focus();
        scene.Plain.Focus();
        scene.Focus(scene.Box);
        Assert.Equal(!SecretTextBox.TurnsInputMethodOff, InputMethod.GetIsInputMethodEnabled(scene.Box));
    }

    private static void CheckEyeByMouse(SecretBoxScene scene)
    {
        SecretTextBox box = scene.Box;
        scene.Focus(box);
        scene.Window.KeyTextInput(TypedSecret);
        Assert.True(box.PasswordChar == '●' && !box.RevealPassword, "The text must start hidden.");
        AssertEyeSays(scene, "ui_secret_show");

        scene.ClickEye();
        Assert.True(box.RevealPassword && box.IsFocused, "The first click must show the text and leave the caret in the box.");
        AssertEyeSays(scene, "ui_secret_hide");
        scene.Window.KeyTextInput("c");
        Assert.Equal(TypedSecret + "c", box.Text);

        scene.Focus(scene.Plain);
        Assert.True(box.RevealPassword, "The text must stay shown when the caret leaves the box.");
        scene.ClickEye();
        Assert.True(!box.RevealPassword, "The second click must hide the text.");
        AssertEyeSays(scene, "ui_secret_show");
    }

    private static void AssertEyeSays(SecretBoxScene scene, string key)
    {
        Assert.Equal(Strings.T(key), ToolTip.GetTip(scene.Eye) as string);
        Assert.Equal(Strings.T(key), AutomationProperties.GetName(scene.Eye));
    }

    private static void CheckEyeByKeyboard(SecretBoxScene scene)
    {
        SecretTextBox box = scene.Box;
        scene.Focus(box);
        scene.Window.KeyTextInput(TypedSecret);
        scene.Press(PhysicalKey.Tab);
        Assert.True(scene.Eye.IsFocused, "Tab must go from the box to the eye.");
        scene.Press(PhysicalKey.Space);
        Assert.True(box.RevealPassword && scene.Eye.IsFocused, "Space must show the text and stay on the eye.");
        scene.Press(PhysicalKey.Backspace);
        scene.Window.KeyTextInput("z");
        Assert.Equal(TypedSecret, box.Text);
        scene.Press(PhysicalKey.Space);
        Assert.True(!box.RevealPassword, "Space again must hide the text.");
    }

    private static void CheckEnter(SecretBoxScene scene)
    {
        int sent = 0;
        var send = new CountingCommand(() => sent++) { IsEnabled = false };
        scene.Box.SubmitCommand = send;
        scene.Focus(scene.Box);
        scene.Press(PhysicalKey.Enter);
        Assert.True(sent == 0 && scene.Box.IsFocused, "Enter must do nothing while the button it stands for is off.");
        send.IsEnabled = true;
        // The Enter that picks a word in an input method arrives as ImeProcessed.
        scene.Window.KeyPress(Key.ImeProcessed, RawInputModifiers.None, PhysicalKey.Enter, null);
        Assert.Equal(0, sent);
        scene.Press(PhysicalKey.Enter);
        Assert.Equal(1, sent);
        scene.Focus(scene.Eye);
        scene.Press(PhysicalKey.Enter);
        Assert.True(sent == 1 && scene.Box.RevealPassword, "Enter on the eye must press the eye, not send the password.");
    }

    private static void CheckFocusComesBack(SecretBoxScene scene)
    {
        scene.Box.SubmitCommand = new CountingCommand(() => scene.Row.IsVisible = false);
        scene.Focus(scene.Box);
        scene.Press(PhysicalKey.Enter);
        scene.Row.IsVisible = true;
        scene.Settle();
        Assert.True(scene.Box.IsFocused, "After a wrong password the caret must be back in the box.");

        scene.Press(PhysicalKey.Enter);
        scene.Focus(scene.Plain);
        scene.Row.IsVisible = true;
        scene.Settle();
        Assert.True(scene.Plain.IsFocused, "The box must not take the caret from another box.");
    }

    private static void GuardHiddenFieldsUseSecretBox()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepoRootNotFound);

        var boxes = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "src", "Clickra.Desktop", "Views"), "*.axaml", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            Assert.True(!text.Contains("PasswordChar", StringComparison.Ordinal),
                $"{Path.GetFileName(file)}: use controls:SecretTextBox for a hidden field, so it types without an input method and can be shown.");
            boxes.AddRange(Regex.Matches(text, "<[a-z]+:SecretTextBox[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(1)).Select(m => m.Value));
        }

        string[] passwords = boxes.Where(b => b.Contains("Password", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, passwords.Length);
        Assert.True(passwords.All(b => b.Contains("SubmitCommand", StringComparison.Ordinal)), "Enter must work in every password box.");
    }
}
