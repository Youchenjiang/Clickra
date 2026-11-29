using System;
using System.IO;
using Clickra.Core;
using Clickra.Core.Application;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterDesktopContextMenuTests(TestRunner runner)
    {
        runner.RunGuard("Context-menu mode: compact window and quiet runner do not reference MainWindow pages", GuardContextMenuIsolation);
        runner.Run("Context-menu mode: startup argument parsing and flag-based window routing", TestStartupArgumentsAndWindowRouting);
        runner.Run("Context-menu mode: quiet mode executes without Avalonia windows and skips passwords", TestQuietModeNoWindowsAndPasswordSkip);
        runner.Run("Context-menu mode: password skip summary formatting uses agreed localization keys", TestPasswordSkipSummaryFormatting);
        runner.Run("Context-menu mode: compact window stagger calculation offsets by 28 px and clamps", TestCompactWindowStaggerCalculation);
    }

    private static void GuardContextMenuIsolation()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string[] isolatedFiles =
        [
            Path.Combine(root, "src", "Clickra.Desktop", "StartupArguments.cs"),
            Path.Combine(root, "src", "Clickra.Desktop", "QuietContextMenuRunner.cs"),
            Path.Combine(root, "src", "Clickra.Desktop", "ViewModels", "CompactProgressViewModel.cs"),
            Path.Combine(root, "src", "Clickra.Desktop", "Views", "CompactProgressWindow.axaml"),
            Path.Combine(root, "src", "Clickra.Desktop", "Views", "CompactProgressWindow.axaml.cs"),
        ];

        string[] forbiddenMainSymbols =
        [
            "MainWindow",
            "MainWindowViewModel",
            "ConvertPage",
            "HistoryPage",
            "SettingsPage",
            "ConvertViewModel",
            "HistoryViewModel",
            "SettingsViewModel",
        ];

        foreach (string file in isolatedFiles)
        {
            Assert.True(File.Exists(file), $"Expected context-menu file to exist: {file}");
            string content = File.ReadAllText(file);
            foreach (string symbol in forbiddenMainSymbols)
            {
                Assert.False(content.Contains(symbol, StringComparison.Ordinal),
                    $"{Path.GetFileName(file)} must not reference {symbol} so context-menu mode stays isolated from MainWindow.");
            }
        }
    }

    private static void TestStartupArgumentsAndWindowRouting()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string startupPath = Path.Combine(root, "src", "Clickra.Desktop", "StartupArguments.cs");
        string appPath = Path.Combine(root, "src", "Clickra.Desktop", "App.axaml.cs");
        string startupSource = File.ReadAllText(startupPath);
        string appSource = File.ReadAllText(appPath);

        Assert.True(startupSource.Contains("ConvertCommandRegistry.IsKnownCommand", StringComparison.Ordinal),
            "StartupArguments must check ConvertCommandRegistry.IsKnownCommand.");
        Assert.True(startupSource.Contains("ConvertCommandRegistry.RequiresOptionsBeforeContextMenu", StringComparison.Ordinal),
            "StartupArguments must recognize option-required commands like batch-rename.");
        Assert.True(startupSource.Contains("\"--quiet\"", StringComparison.Ordinal),
            "StartupArguments must parse --quiet.");
        Assert.True(startupSource.Contains("\"--open-action\"", StringComparison.Ordinal),
            "StartupArguments must parse --open-action for notification handoff.");

        Assert.True(appSource.Contains("RequiresOptionsBeforeContextMenu(command)", StringComparison.Ordinal),
            "App.axaml.cs must route option-required commands directly to MainWindow.");
        Assert.True(appSource.Contains("startup.OpenFullWindow", StringComparison.Ordinal),
            "App.axaml.cs must route --open-action directly to MainWindow.");
    }

    private static void TestQuietModeNoWindowsAndPasswordSkip()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string programSource = File.ReadAllText(Path.Combine(root, "src", "Clickra.Desktop", "Program.cs"));
        string quietSource = File.ReadAllText(Path.Combine(root, "src", "Clickra.Desktop", "QuietContextMenuRunner.cs"));

        int quietIdx = programSource.IndexOf("QuietContextMenuRunner.ShouldRunHeadless", StringComparison.Ordinal);
        int buildIdx = programSource.IndexOf("BuildAvaloniaApp(", StringComparison.Ordinal);
        Assert.True(quietIdx > 0 && buildIdx > quietIdx,
            "Program.cs must execute QuietContextMenuRunner before BuildAvaloniaApp so no window objects are created in quiet mode.");

        Assert.True(quietSource.Contains("!ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(command)", StringComparison.Ordinal),
            "Quiet mode must not run headlessly for commands that require user options.");
        Assert.True(quietSource.Contains("PasswordPromptResult.Skip", StringComparison.Ordinal),
            "Quiet mode must skip password-protected files.");
        Assert.True(quietSource.Contains("ui_compact_password_summary_none_done", StringComparison.Ordinal),
            "Quiet mode notification must report the count of files needing a password.");
    }

    private static void TestPasswordSkipSummaryFormatting()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string sessionSource = File.ReadAllText(Path.Combine(root, "src", "Clickra.Desktop", "ViewModels", "ConversionExecutionSession.cs"));
        Assert.True(sessionSource.Contains("ui_result_summary_done_and_skipped", StringComparison.Ordinal) &&
                    sessionSource.Contains("core_pdf_all_files_need_password", StringComparison.Ordinal),
            "ConversionExecutionSession must format partial and all-skipped password summaries.");

        string tw = Localization.Format("ui_result_summary_done_and_skipped", "zh-TW", ("done", 4), ("skipped", 1));
        Assert.Equal("完成 4 個，1 個略過", tw);
    }

    private static void TestCompactWindowStaggerCalculation()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string winSource = File.ReadAllText(Path.Combine(root, "src", "Clickra.Desktop", "Views", "CompactProgressWindow.axaml.cs"));
        Assert.True(winSource.Contains("StaggerStepPx = 28", StringComparison.Ordinal),
            "CompactProgressWindow must stagger by 28 px.");
        Assert.True(winSource.Contains("_activeCountAtLaunch % 5", StringComparison.Ordinal) &&
                    winSource.Contains("Math.Clamp(", StringComparison.Ordinal),
            "CompactProgressWindow must wrap stagger offset and clamp within the screen working area.");
    }
}
