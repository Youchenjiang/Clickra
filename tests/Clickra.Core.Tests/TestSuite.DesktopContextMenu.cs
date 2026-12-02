using System;
using System.IO;
using Clickra.Core;
using Clickra.Core.Application;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string DesktopDirName = "Clickra.Desktop";
    private const string DesktopViewsDir = "Views";
    private const string DesktopPagesDir = "Pages";
    private const string DesktopViewModelsDir = "ViewModels";
    private const string DesktopControlsDir = "Controls";
    private const string DesktopNet8Tfm = "net8.0";
    private const string DesktopDllFile = "Clickra.Desktop.dll";
    private const string PropExpandedWidth = "ExpandedWidth";
    private const string PropExpandedHeight = "ExpandedHeight";
    private const string PropCanStartOptions = "CanStartOptions";

    public static void RegisterDesktopContextMenuTests(TestRunner runner)
    {
        runner.RunGuard("Context-menu mode: compact window and quiet runner do not reference MainWindow pages", GuardContextMenuIsolation);
        runner.Run("Context-menu mode: startup argument parsing and flag-based window routing", TestStartupArgumentsAndWindowRouting);
        runner.Run("Context-menu mode: quiet mode executes without Avalonia windows and skips passwords", TestQuietModeNoWindowsAndPasswordSkip);
        runner.Run("Context-menu mode: password skip summary formatting uses agreed localization keys", TestPasswordSkipSummaryFormatting);
        runner.Run("Context-menu mode: compact window stagger calculation offsets by 28 px and clamps", TestCompactWindowStaggerCalculation);
        runner.Run("Context-menu mode: compact options state and batch-rename 720x520 lifecycle", TestCompactOptionsStateAndBatchRename);
        runner.Run("Context-menu mode: compact options state for Markdown 680x500 and Split 680x480", TestCompactOptionsMarkdownAndSplit);
        runner.Run("Context-menu mode: ClickraLauncher routes to Clickra.Desktop.exe when present and falls back to Clickra.exe when absent", TestLauncherContextMenuFallback);
        runner.Run("Context-menu mode: ClickraLauncher retries transient Win32 access errors and shows localized error dialogs", TestLauncherRetryAndLocalizedErrorDialogs);
    }

    private static void GuardContextMenuIsolation()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string[] isolatedFiles =
        [
            Path.Combine(root, "src", DesktopDirName, "StartupArguments.cs"),
            Path.Combine(root, "src", DesktopDirName, "QuietContextMenuRunner.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "CompactProgressViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "RenameWorkspaceViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "ActionOptionsViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "SplitWorkspaceViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "ZoomPreviewViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "IPrintOptionsHost.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "PrintPreviewViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "RenameOptionsView.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "RenameOptionsView.axaml.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "MarkdownOptionsView.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "MarkdownOptionsView.axaml.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "SplitOptionsView.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "SplitOptionsView.axaml.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "PrintOptionsView.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "PrintOptionsView.axaml.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "ZoomPreviewOverlay.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopControlsDir, "ZoomPreviewOverlay.axaml.cs"),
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

        string sessionSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "ConversionExecutionSession.cs"));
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

        string winSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml.cs"));
        Assert.True(winSource.Contains("StaggerStepPx = 28", StringComparison.Ordinal),
            "CompactProgressWindow must stagger by 28 px.");
        Assert.True(winSource.Contains("_activeCountAtLaunch % 5", StringComparison.Ordinal) &&
                    winSource.Contains("Math.Clamp(", StringComparison.Ordinal),
            "CompactProgressWindow must wrap stagger offset and clamp within the screen working area.");
    }

    private static void TestCompactOptionsStateAndBatchRename()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string vmSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "CompactProgressViewModel.cs"));
        string winCsSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml.cs"));
        string appSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, "App.axaml.cs"));
        string convertSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopPagesDir, "ConvertPage.axaml"));

        Assert.True(vmSource.Contains("CompactWindowState.Options", StringComparison.Ordinal) &&
                    vmSource.Contains("PrepareBatchRenameOptions()", StringComparison.Ordinal),
            "CompactProgressViewModel must support Options state and PrepareBatchRenameOptions.");
        Assert.True(winCsSource.Contains("PositionCenteredOnCursorScreen()", StringComparison.Ordinal) &&
                    winCsSource.Contains("Width = 440;", StringComparison.Ordinal) &&
                    winCsSource.Contains("Height = 200;", StringComparison.Ordinal),
            "CompactProgressWindow must center Options on the cursor screen and shrink in-place to 440x200 on confirm.");
        Assert.True(appSource.Contains("PrepareBatchRenameOptions()", StringComparison.Ordinal),
            "App.axaml.cs must route batch-rename context menu launches to CompactProgressWindow Options.");
        Assert.True(convertSource.Contains("<rows:RenameOptionsView", StringComparison.Ordinal),
            "ConvertPage must share RenameOptionsView instead of duplicating batch-rename XAML.");

        string desktopDll = Path.Combine(root, "src", DesktopDirName, "bin", "Release", DesktopNet8Tfm, DesktopDllFile);
        if (!File.Exists(desktopDll))
        {
            desktopDll = Path.Combine(root, "src", DesktopDirName, "bin", "Debug", DesktopNet8Tfm, DesktopDllFile);
        }
        if (File.Exists(desktopDll))
        {
            var asm = System.Reflection.Assembly.LoadFrom(desktopDll);
            var vmType = asm.GetType("Clickra.Desktop.ViewModels.CompactProgressViewModel")!;
            object vm = Activator.CreateInstance(vmType, "batch-rename", new[] { Path.Combine(root, "README.md") })!;
            vmType.GetMethod("PrepareBatchRenameOptions")!.Invoke(vm, null);

            Assert.True((bool)vmType.GetProperty("IsOptions")!.GetValue(vm)!, "IsOptions must be true after PrepareBatchRenameOptions.");
            Assert.True((bool)vmType.GetProperty("IsRenameOptions")!.GetValue(vm)!, "IsRenameOptions must be true.");
            AssertDimension(vmType, vm, PropExpandedWidth, 720.0, "ExpandedWidth must be 720.");
            AssertDimension(vmType, vm, PropExpandedHeight, 520.0, "ExpandedHeight must be 520.");
            Assert.True(!(bool)vmType.GetProperty(PropCanStartOptions)!.GetValue(vm)!, "CanStartOptions must be false when no rename rule changes names.");

            object renameVm = vmType.GetProperty("Rename")!.GetValue(vm)!;
            var renameType = renameVm.GetType();
            renameType.GetProperty("UseAffix")!.SetValue(renameVm, true);
            renameType.GetProperty("Prefix")!.SetValue(renameVm, "test_");
            Assert.True((bool)vmType.GetProperty(PropCanStartOptions)!.GetValue(vm)!, "CanStartOptions must become true when prefix changes names.");

            bool cancelled = false;
            var cancelEvent = vmType.GetEvent("OptionsCancelled")!;
            EventHandler handler = (_, _) => cancelled = true;
            cancelEvent.AddEventHandler(vm, handler);
            vmType.GetMethod("CancelOptions")!.Invoke(vm, null);
            Assert.True(cancelled, "CancelOptions must raise OptionsCancelled.");
            Assert.True((bool)vmType.GetProperty("IsOptions")!.GetValue(vm)!, "CancelOptions must not transition into Processing.");
        }
    }

    private static void TestCompactOptionsMarkdownAndSplit()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string convertSource = File.ReadAllText(Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, DesktopPagesDir, "ConvertPage.axaml"));
        Assert.True(convertSource.Contains("<rows:MarkdownOptionsView", StringComparison.Ordinal) &&
                    convertSource.Contains("<rows:SplitOptionsView", StringComparison.Ordinal) &&
                    convertSource.Contains("<rows:PrintOptionsView", StringComparison.Ordinal) &&
                    convertSource.Contains("<rows:ZoomPreviewOverlay", StringComparison.Ordinal),
            "ConvertPage must share MarkdownOptionsView, SplitOptionsView, PrintOptionsView, and ZoomPreviewOverlay.");

        string desktopDll = Path.Combine(root, "src", DesktopDirName, "bin", "Release", DesktopNet8Tfm, DesktopDllFile);
        if (!File.Exists(desktopDll))
            desktopDll = Path.Combine(root, "src", DesktopDirName, "bin", "Debug", DesktopNet8Tfm, DesktopDllFile);
        if (File.Exists(desktopDll))
        {
            var asm = System.Reflection.Assembly.LoadFrom(desktopDll);
            var vmType = asm.GetType("Clickra.Desktop.ViewModels.CompactProgressViewModel")!;

            object mdVm = Activator.CreateInstance(vmType, "md2pdf", new[] { Path.Combine(root, "README.md") })!;
            vmType.GetMethod("PrepareMarkdownOptions")!.Invoke(mdVm, null);
            Assert.True((bool)vmType.GetProperty("IsMarkdownOptions")!.GetValue(mdVm)!, "IsMarkdownOptions must be true.");
            AssertDimension(vmType, mdVm, PropExpandedWidth, 720.0, "Markdown ExpandedWidth must be 720.");
            AssertDimension(vmType, mdVm, PropExpandedHeight, 500.0, "Markdown ExpandedHeight must be 500.");
            Assert.True((bool)vmType.GetProperty(PropCanStartOptions)!.GetValue(mdVm)!, "Markdown CanStartOptions must be true by default.");

            string samplePdf = Path.Combine(root, "tmp", "acceptance", "fixtures", "Merged_PDF.pdf");
            if (File.Exists(samplePdf))
            {
                object splitVm = Activator.CreateInstance(vmType, "split-pdf", new[] { samplePdf })!;
                vmType.GetMethod("PrepareSplitOptions")!.Invoke(splitVm, null);
                Assert.True((bool)vmType.GetProperty("IsSplitOptions")!.GetValue(splitVm)!, "IsSplitOptions must be true.");
                AssertDimension(vmType, splitVm, PropExpandedWidth, 680.0, "Split ExpandedWidth must be 680.");
                AssertDimension(vmType, splitVm, PropExpandedHeight, 480.0, "Split ExpandedHeight must be 480.");

                object splitWs = vmType.GetProperty("Split")!.GetValue(splitVm)!;
                splitWs.GetType().GetProperty("Mode")!.SetValue(splitWs, 1);
                Assert.True((bool)vmType.GetProperty(PropCanStartOptions)!.GetValue(splitVm)!, "Split CanStartOptions must be true in Mode 1.");

                var pages = (System.Collections.IList)splitWs.GetType().GetProperty(DesktopPagesDir)!.GetValue(splitWs)!;
                if (pages.Count >= 2)
                {
                    object page1 = pages[0]!;
                    page1.GetType().GetMethod("OpenPreview")!.Invoke(page1, null);
                    Assert.True((bool)vmType.GetProperty("IsSplitZoomOpen")!.GetValue(splitVm)!, "IsSplitZoomOpen must be true after OpenPreview.");

                    object zoom = vmType.GetProperty("ActiveZoomPreview")!.GetValue(splitVm)!;
                    string title1 = (string)zoom.GetType().GetProperty("Title")!.GetValue(zoom)!;
                    zoom.GetType().GetMethod("Next")!.Invoke(zoom, null);
                    string title2 = (string)zoom.GetType().GetProperty("Title")!.GetValue(zoom)!;
                    Assert.True(!string.Equals(title1, title2, StringComparison.Ordinal), "Zoom Next must advance page title.");

                    zoom.GetType().GetMethod("Close")!.Invoke(zoom, null);
                    Assert.True(!(bool)vmType.GetProperty("IsSplitZoomOpen")!.GetValue(splitVm)!, "IsSplitZoomOpen must be false after Close.");
                }

                object printVm = Activator.CreateInstance(vmType, "print-pdf", new[] { samplePdf })!;
                vmType.GetMethod("PreparePrintOptions")!.Invoke(printVm, null);
                Assert.True((bool)vmType.GetProperty("IsPrintOptions")!.GetValue(printVm)!, "IsPrintOptions must be true.");
                AssertDimension(vmType, printVm, PropExpandedWidth, 760.0, "Print ExpandedWidth must be 760.");
                AssertDimension(vmType, printVm, PropExpandedHeight, 620.0, "Print ExpandedHeight must be 620.");
            }
        }
    }

    private static void AssertDimension(Type vmType, object vm, string propertyName, double expected, string message)
    {
        double actual = (double)vmType.GetProperty(propertyName)!.GetValue(vm)!;
        Assert.True(Math.Abs(actual - expected) < 0.001, message);
    }

    private static Type CompileLauncherProgramType()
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
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(System.Diagnostics.Process).Assembly.Location));
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(System.ComponentModel.Win32Exception).Assembly.Location));
        references.Add(Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(System.Globalization.CultureInfo).Assembly.Location));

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
        return programType!;
    }

    private static void TestLauncherContextMenuFallback()
    {
        var programType = CompileLauncherProgramType();
        var resolveMethod = programType.GetMethod(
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

    private static void TestLauncherRetryAndLocalizedErrorDialogs()
    {
        var programType = CompileLauncherProgramType();
        var launchMethod = programType.GetMethod(
            "LaunchDesktop",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        if (launchMethod is null)
        {
            Assert.True(false, "LaunchDesktop method must exist.");
            return;
        }

        const string pkgDir = @"C:\Program Files\WindowsApps\g1014308.Clickra_4.0.0.0_neutral__mgcm3zc7fc0ty";
        string exePath = Path.Combine(pkgDir, "Clickra.Desktop.exe");

        // 1. NativeErrorCode 5 fails twice then succeeds -> exit 0, 3 attempts, no dialog shown, WorkingDirectory == pkgDir.
        AssertLauncherRetrySuccessCase(launchMethod, exePath, pkgDir);

        // 2. NativeErrorCode 5 always fails -> retries 4 times (3000 ms total), shows localized message (a), logs full details.
        AssertLauncherFailureCase(launchMethod, exePath, pkgDir, new LauncherFailureSpec(
            ErrorCode: 5,
            ExceptionMessage: "Access is denied.",
            Language: "zh-TW",
            ExpectedAttempts: 5,
            ExpectedSleepCount: 4,
            ExpectedSleepTotalMs: 3000,
            ExpectedDialogSubstring: "Clickra 還沒準備好",
            ExpectedForbiddenSubstring: "Access is denied",
            ExpectedLogErrorCode: "NativeErrorCode=5"));

        // 3. NativeErrorCode 2 (file not found) -> no retry, shows localized message (b), logs details.
        AssertLauncherFailureCase(launchMethod, exePath, pkgDir, new LauncherFailureSpec(
            ErrorCode: 2,
            ExceptionMessage: "The system cannot find the file specified.",
            Language: "en-US",
            ExpectedAttempts: 1,
            ExpectedSleepCount: 0,
            ExpectedSleepTotalMs: 0,
            ExpectedDialogSubstring: "Could not open Clickra",
            ExpectedForbiddenSubstring: "cannot find",
            ExpectedLogErrorCode: "NativeErrorCode=2"));
    }

    private sealed record LauncherFailureSpec(
        int ErrorCode,
        string ExceptionMessage,
        string Language,
        int ExpectedAttempts,
        int ExpectedSleepCount,
        int ExpectedSleepTotalMs,
        string ExpectedDialogSubstring,
        string ExpectedForbiddenSubstring,
        string ExpectedLogErrorCode);

    private static void AssertLauncherRetrySuccessCase(
        System.Reflection.MethodInfo launchMethod,
        string exePath,
        string pkgDir)
    {
        int attempts = 0;
        string? observedWorkingDir = null;
        var sleeps = new List<int>();
        var dialogs = new List<string>();
        var logs = new List<string>();

        Func<System.Diagnostics.ProcessStartInfo, bool> start = psi =>
        {
            observedWorkingDir = psi.WorkingDirectory;
            attempts++;
            if (attempts <= 2) throw new System.ComponentModel.Win32Exception(5, "Access is denied.");
            return true;
        };
        Action<int> sleep = ms => sleeps.Add(ms);
        Action<string, uint> showBox = (msg, _) => dialogs.Add(msg);
        Action<string, string, string> writeLog = (lvl, area, msg) => logs.Add($"{lvl}|{area}|{msg}");

        int rc = (int)launchMethod.Invoke(null, new object?[]
        {
            exePath, new[] { "compress-pdf", "a.pdf" }, start, sleep, showBox, writeLog, "zh-TW"
        })!;

        Assert.Equal(0, rc);
        Assert.Equal(3, attempts);
        Assert.Equal(pkgDir, observedWorkingDir ?? "");
        Assert.Equal(2, sleeps.Count);
        Assert.Equal(0, dialogs.Count);
        Assert.Equal(0, logs.Count);
    }

    private static void AssertLauncherFailureCase(
        System.Reflection.MethodInfo launchMethod,
        string exePath,
        string pkgDir,
        LauncherFailureSpec spec)
    {
        int attempts = 0;
        var sleeps = new List<int>();
        var dialogs = new List<string>();
        var logs = new List<string>();

        Func<System.Diagnostics.ProcessStartInfo, bool> start = _ =>
        {
            attempts++;
            throw new System.ComponentModel.Win32Exception(spec.ErrorCode, spec.ExceptionMessage);
        };
        Action<int> sleep = ms => sleeps.Add(ms);
        Action<string, uint> showBox = (msg, _) => dialogs.Add(msg);
        Action<string, string, string> writeLog = (lvl, area, msg) => logs.Add($"{lvl}|{area}|{msg}");

        int rc = (int)launchMethod.Invoke(null, new object?[]
        {
            exePath, Array.Empty<string>(), start, sleep, showBox, writeLog, spec.Language
        })!;

        Assert.Equal(1, rc);
        Assert.Equal(spec.ExpectedAttempts, attempts);
        Assert.Equal(spec.ExpectedSleepCount, sleeps.Count);
        Assert.Equal(spec.ExpectedSleepTotalMs, sleeps.Sum());
        Assert.Equal(1, dialogs.Count);
        Assert.True(dialogs[0].Contains(spec.ExpectedDialogSubstring, StringComparison.Ordinal), $"Expected dialog substring: {spec.ExpectedDialogSubstring}");
        Assert.True(!dialogs[0].Contains("WindowsApps", StringComparison.OrdinalIgnoreCase) && !dialogs[0].Contains(spec.ExpectedForbiddenSubstring, StringComparison.OrdinalIgnoreCase),
            "Error dialog must not expose paths or raw exception text.");
        Assert.Equal(1, logs.Count);
        Assert.True(logs[0].Contains(spec.ExpectedLogErrorCode, StringComparison.Ordinal), $"Log must record {spec.ExpectedLogErrorCode}.");
        Assert.True(logs[0].Contains(pkgDir, StringComparison.Ordinal), "Log must record workingDir.");
    }
}
