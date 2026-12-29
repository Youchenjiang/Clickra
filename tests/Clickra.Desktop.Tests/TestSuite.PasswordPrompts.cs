using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.Controls;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;
using Clickra.Desktop.Views.Pages;

namespace Clickra.Desktop.Tests;

/// <summary>Typing a PDF password in the real windows, with the keyboard only.</summary>
static partial class TestSuite
{
    private const string DecryptPdfCommand = "decrypt-pdf";

    public static void RegisterPasswordPromptTests(TestRunner runner)
    {
        runner.Run("Password by Enter: the right-click window retries and goes on to the next file", TestCompactWindowEnter);
        runner.Run("Password by Enter: the file row in the main window unlocks that file", TestMainWindowRowEnter);
        runner.Run("Password by Enter: the Unlock PDF card starts, and only with a password", TestDecryptCardEnter);
    }

    private static void TestCompactWindowEnter() => WithLockedPdfs(2, async (files, ct) =>
    {
        var vm = new CompactProgressViewModel(CompressPdfCommand, files);
        int prompts = 0;
        vm.PasswordPromptOpened += (_, _) => prompts++;
        var window = new CompactProgressWindow { DataContext = vm };
        try
        {
            window.Show();
            window.Activate();
            window.MouseMove(new Avalonia.Point(60, 100)); // Keeps the finished window from closing itself later.
            Task run = vm.StartAsync();
            await WaitUntilAsync(() => prompts == 1, ct);
            SecretTextBox box = VisibleSecretBox(window);
            box.Focus();
            PressEnter(window);
            Assert.True(vm.IsNeedsPassword && prompts == 1, "Enter in an empty box must do nothing.");

            TypeAndSend(window, "wrong-password");
            await WaitUntilAsync(() => prompts == 2 && box.IsFocused, ct);
            Assert.True(vm.HasPasswordError, "The wrong password must be reported.");
            TypeAndSend(window, SampleUnlockCode + "-1");
            await WaitUntilAsync(() => prompts == 3 && box.IsFocused, ct);
            Assert.True(!vm.HasPasswordError, "The next file must ask without an error.");
            TypeAndSend(window, SampleUnlockCode + "-2");
            await run;
            Assert.Equal(CompactWindowState.Succeeded, vm.State);
        }
        finally
        {
            if (vm.IsNeedsPassword) vm.Stop();
            window.CloseForHandoff();
        }
    });

    private static void TestMainWindowRowEnter() => WithLockedPdfs(1, (files, ct) => WithConvertPageAsync(async (vm, window) =>
    {
        vm.AddFiles(files);
        SelectCommand(vm, CompressPdfCommand);
        await vm.StartConversionAsync();
        await WaitUntilAsync(() => vm.SelectedFiles.Any(f => f.NeedsPassword), ct);
        window.UpdateLayout();
        VisibleSecretBox(window).Focus();
        TypeAndSend(window, SampleUnlockCode + "-1");
        ConversionJobItemViewModel job = vm.QueueItems[0];
        await WaitUntilAsync(() => job.IsCompleted, ct);
        Assert.True(job.Entry.Succeeded, "The password typed on the row must unlock the file.");
    }));

    private static void TestDecryptCardEnter() => WithLockedPdfs(1, (files, ct) => WithConvertPageAsync(async (vm, window) =>
    {
        vm.AddFiles(files);
        await WaitUntilAsync(() => vm.ProtectedNeedsPassword && vm.AvailableActions.Any(a => a.Command == DecryptPdfCommand), ct);
        SelectCommand(vm, DecryptPdfCommand);
        await WaitUntilAsync(() => vm.Options.DecryptNeedsPassword, ct);
        window.UpdateLayout();
        VisibleSecretBox(window).Focus();
        PressEnter(window);
        Assert.Equal(ConvertWorkflowState.ActionPage, vm.State);

        TypeAndSend(window, SampleUnlockCode + "-1");
        await WaitUntilAsync(() => vm.QueueItems.Count == 1 && vm.QueueItems[0].IsCompleted, ct);
        Assert.True(vm.QueueItems[0].Entry.Succeeded, "Enter must start the job with the typed password.");
    }));

    private static void WithLockedPdfs(int count, Func<string[], CancellationToken, Task> body)
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_pwd_enter_" + Guid.NewGuid().ToString("N"));
        string outDir = Path.Combine(dir, "out");
        Directory.CreateDirectory(outDir);
        string[] files = Enumerable.Range(1, count)
            .Select(i => CreateValidPdf(Path.Combine(dir, $"locked{i}.pdf"), pages: 1, userPassword: $"{SampleUnlockCode}-{i}"))
            .ToArray();
        var previous = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, outDir);
            RunOnUiThread(ct => body(files, ct));
        }
        finally
        {
            SettingsController.OutputDirectory = previous;
            TryDeleteDir(dir);
        }
    }

    private static async Task WithConvertPageAsync(Func<ConvertViewModel, Window, Task> body)
    {
        var vm = new ConvertViewModel();
        var window = new Window { Width = 960, Height = 660, Content = new ConvertPage { DataContext = vm } };
        try
        {
            window.Show();
            window.Activate();
            await body(vm, window);
        }
        finally
        {
            window.Close();
        }
    }

    private static SecretTextBox VisibleSecretBox(Window window) =>
        window.GetVisualDescendants().OfType<SecretTextBox>().Single(b => b.IsEffectivelyVisible);

    private static void TypeAndSend(Window window, string text)
    {
        window.KeyTextInput(text);
        PressEnter(window);
    }

    private static void PressEnter(Window window)
    {
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
    }
}
