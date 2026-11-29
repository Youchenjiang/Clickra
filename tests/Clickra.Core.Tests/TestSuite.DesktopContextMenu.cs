using System;
using System.IO;
using Clickra.Core;
using Clickra.Core.Application;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string DesktopDirName = "Clickra.Desktop";

    public static void RegisterDesktopContextMenuTests(TestRunner runner)
    {
        runner.RunGuard("Context-menu mode: compact window and quiet runner do not reference MainWindow pages", GuardContextMenuIsolation);
        runner.Run("Context-menu mode: startup argument parsing and flag-based window routing", TestStartupArgumentsAndWindowRouting);
        runner.Run("Context-menu mode: quiet mode executes without Avalonia windows and skips passwords", TestQuietModeNoWindowsAndPasswordSkip);
        runner.Run("Context-menu mode: password skip summary formatting uses agreed localization keys", TestPasswordSkipSummaryFormatting);
        runner.Run("Context-menu mode: compact window stagger calculation offsets by 28 px and clamps", TestCompactWindowStaggerCalculation);
        runner.Run("Context-menu mode: ClickraLauncher routes to Clickra.Desktop.exe when present and falls back to Clickra.exe when absent", TestLauncherContextMenuFallback);
    }

    private static void GuardContextMenuIsolation()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string[] isolatedFiles =
        [
            Path.Combine(root, "src", DesktopDirName, "StartupArguments.cs"),
            Path.Combine(root, "src", DesktopDirName, "QuietContextMenuRunner.cs"),
            Path.Combine(root, "src", DesktopDirName, "ViewModels", "CompactProgressViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, "Views", "CompactProgressWindow.axaml"),
            Path.Combine(root, "src", DesktopDirName, "Views", "CompactProgressWindow.axaml.cs"),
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

        string startupPath = Path.Combine(root, "src", DesktopDirName, "StartupArguments.cs");
        string appPath = Path.Combine(root, "src", DesktopDirName, "App.axaml.cs");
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

        string programSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, "Program.cs"));
        string quietSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, "QuietContextMenuRunner.cs"));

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

        string sessionSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, "ViewModels", "ConversionExecutionSession.cs"));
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

        string winSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, "Views", "CompactProgressWindow.axaml.cs"));
        Assert.True(winSource.Contains("StaggerStepPx = 28", StringComparison.Ordinal),
            "CompactProgressWindow must stagger by 28 px.");
        Assert.True(winSource.Contains("_activeCountAtLaunch % 5", StringComparison.Ordinal) &&
                    winSource.Contains("Math.Clamp(", StringComparison.Ordinal),
            "CompactProgressWindow must wrap stagger offset and clamp within the screen working area.");
    }

    private static void TestLauncherContextMenuFallback()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string launcherPath = Path.Combine(root, "src", "ClickraLauncher", "Program.cs");
        string source = File.ReadAllText(launcherPath);

        var globalUsings = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            "global using System;\nglobal using System.Collections.Generic;\nglobal using System.IO;\nglobal using System.Threading;");
        var tree = Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source);
        var references = new List<Microsoft.CodeAnalysis.MetadataReference>();
        foreach (var loadedAsm in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!loadedAsm.IsDynamic && !string.IsNullOrEmpty(loadedAsm.Location))
                references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(loadedAsm.Location));
        }
        // Ensure System.Diagnostics.Process is loaded for ProcessStartInfo
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(System.Diagnostics.Process).Assembly.Location));

        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(
            "ClickraLauncherTestAsm",
            new[] { globalUsings, tree },
            references.DistinctBy(r => r.Display),
            new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(
                Microsoft.CodeAnalysis.OutputKind.ConsoleApplication,
                allowUnsafe: true));

        using var ms = new MemoryStream();
        var emitResult = compilation.Emit(ms);
        Assert.True(emitResult.Success,
            "ClickraLauncher/Program.cs must compile cleanly for routing verification: " +
            string.Join(" | ", emitResult.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));

        ms.Position = 0;
        var asm = System.Reflection.Assembly.Load(ms.ToArray());
        var programType = asm.GetType("Clickra.Launcher.Program");
        Assert.True(programType is not null, "Clickra.Launcher.Program type must exist.");
        var resolveMethod = programType!.GetMethod(
            "ResolveTargetExe",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        Assert.True(resolveMethod is not null, "ResolveTargetExe method must exist.");

        string tempRoot = Path.Combine(Path.GetTempPath(), "ClickraLauncherRoutingTest_" + Guid.NewGuid().ToString("N"));
        string dirWithoutDesktop = Path.Combine(tempRoot, "without_desktop");
        string dirWithDesktop = Path.Combine(tempRoot, "with_desktop");
        Directory.CreateDirectory(dirWithoutDesktop);
        Directory.CreateDirectory(dirWithDesktop);
        try
        {
            string desktopWith = Path.Combine(dirWithDesktop, "Clickra.Desktop.exe");
            File.WriteAllBytes(desktopWith, Array.Empty<byte>());

            string? resolvedWithout = (string?)resolveMethod!.Invoke(null, new object?[] { dirWithoutDesktop, new[] { "compress-pdf", "a.pdf" } });
            Assert.True(resolvedWithout is null,
                "When Clickra.Desktop.exe is absent, ResolveTargetExe must return null so the launcher logs an error and alerts the user.");

            string? resolvedMainWindow = (string?)resolveMethod.Invoke(null, new object?[] { dirWithDesktop, Array.Empty<string>() });
            Assert.Equal(desktopWith, resolvedMainWindow ?? "");

            string? resolvedContextMenu = (string?)resolveMethod.Invoke(null, new object?[] { dirWithDesktop, new[] { "compress-pdf", "a.pdf" } });
            Assert.Equal(desktopWith, resolvedContextMenu ?? "");

            string? resolvedVersion = (string?)resolveMethod.Invoke(null, new object?[] { dirWithDesktop, new[] { "--version" } });
            Assert.True(resolvedVersion is null,
                "CLI-only flags like --version must be handled by the launcher instead of launching Clickra.Desktop.exe.");

            string? resolvedDeploy = (string?)resolveMethod.Invoke(null, new object?[] { dirWithDesktop, new[] { "--deploy", "out" } });
            Assert.True(resolvedDeploy is null,
                "--deploy must be handled by the launcher instead of launching Clickra.Desktop.exe.");
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { /* best effort */ }
        }
    }
}
