using System;
using System.IO;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string DesktopProjectDir = "Clickra.Desktop";

    public static void RegisterDesktopArchitectureTests(TestRunner runner)
    {
        runner.RunGuard("Universal desktop: project contracts enforce Avalonia 12 and NativeAOT specifications", GuardDesktopProjectContracts);
        runner.RunGuard("Universal desktop: build script and manifest enforce standalone execution contracts", GuardDesktopBuildAndManifest);
        runner.RunGuard("Universal desktop: launcher preserves packaged fluent priority and isolates desktop preview contracts", GuardDesktopLauncherRouting);
        runner.RunGuard("Universal desktop: motion and shell navigation wire destination highlighting and dynamic motion preference contracts", GuardDesktopMotionAndNavigation);
        runner.RunGuard("Universal desktop: history resume guards busy state and returns claimed tasks on concurrency", GuardDesktopResumeConcurrencyContracts);
        runner.RunGuard("Universal desktop: ConvertPage enforces file row back button and drag overlay hit test invariants", GuardDesktopConvertPageInvariants);
        runner.RunGuard("Universal desktop: About version string contains no prerelease tag", GuardDesktopAboutVersionHasNoPrereleaseTag);
    }

    private static void GuardDesktopProjectContracts()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        // 1. Verify Desktop project exists and targets net8.0
        string projPath = Path.Combine(root, "src", DesktopProjectDir, "Clickra.Desktop.csproj");
        Assert.True(File.Exists(projPath), "Clickra.Desktop.csproj must exist.");

        string projText = File.ReadAllText(projPath);
        Assert.True(projText.Contains("<TargetFramework>net8.0</TargetFramework>", StringComparison.Ordinal),
            "Clickra.Desktop must target universal net8.0.");
        int baseTfmIndex = projText.IndexOf("<TargetFramework>net8.0</TargetFramework>", StringComparison.Ordinal);
        int winTfmIndex = projText.IndexOf("<TargetFramework Condition=\"$(RuntimeIdentifier.StartsWith('win'))\">net8.0-windows10.0.19041.0</TargetFramework>", StringComparison.Ordinal);
        Assert.True(baseTfmIndex >= 0 && winTfmIndex > baseTfmIndex,
            "Clickra.Desktop must declare the Windows TargetFramework override after the universal net8.0 target so MSBuild evaluates it correctly.");
        Assert.True(projText.Contains("<PublishAot>true</PublishAot>", StringComparison.Ordinal),
            "Clickra.Desktop must enable PublishAot for NativeAOT compilation.");
        Assert.True(projText.Contains("<PackageReference Include=\"Avalonia\" Version=\"12.", StringComparison.Ordinal),
            "Clickra.Desktop must reference Avalonia 12 packages.");
        Assert.True(projText.Contains("Clickra.Core.csproj", StringComparison.Ordinal),
            "Clickra.Desktop must reference Clickra.Core.");
        Assert.False(projText.Contains("Clickra.Fluent", StringComparison.Ordinal),
            "Clickra.Desktop must not reference Windows-specific Clickra.Fluent.");
        Assert.False(projText.Contains("ClickraShell", StringComparison.Ordinal),
            "Clickra.Desktop must not reference Windows-specific ClickraShell.");

        // 2. Verify specifications consistently reference Clickra.Desktop instead of legacy Clickra.App
        string roadmapPath = Path.Combine(root, "docs", "ROADMAP.md");
        if (File.Exists(roadmapPath))
        {
            Assert.False(File.ReadAllText(roadmapPath).Contains("Clickra.App", StringComparison.Ordinal),
                "docs/ROADMAP.md must reference Clickra.Desktop instead of legacy Clickra.App.");
        }

        string specPath = Path.Combine(root, "docs", "specs", "v4_cross_platform_unification.md");
        if (File.Exists(specPath))
        {
            Assert.False(File.ReadAllText(specPath).Contains("Clickra.App", StringComparison.Ordinal),
                "v4_cross_platform_unification.md must reference Clickra.Desktop instead of legacy Clickra.App.");
        }
    }

    private static void GuardDesktopBuildAndManifest()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        // 1. Verify build script
        string scriptPath = Path.Combine(root, "scripts", "build_desktop.ps1");
        Assert.True(File.Exists(scriptPath), "scripts/build_desktop.ps1 must exist.");

        string scriptText = File.ReadAllText(scriptPath);
        Assert.True(scriptText.Contains("publish", StringComparison.OrdinalIgnoreCase) &&
                    scriptText.Contains("win-x64", StringComparison.Ordinal),
            "build_desktop.ps1 must publish win-x64 NativeAOT standalone executable.");

        // 2. Verify manifest DPI awareness
        string manifestPath = Path.Combine(root, "src", DesktopProjectDir, "app.manifest");
        Assert.True(File.Exists(manifestPath), "app.manifest must exist.");

        string manifestText = File.ReadAllText(manifestPath);
        Assert.True(manifestText.Contains("PerMonitorV2", StringComparison.Ordinal),
            "Desktop app.manifest must declare PerMonitorV2 DPI awareness.");
    }

    private static void GuardDesktopLauncherRouting()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string launcherPath = Path.Combine(root, "src", "ClickraLauncher", "Program.cs");
        Assert.True(File.Exists(launcherPath), "ClickraLauncher Program.cs must exist.");

        string launcherSource = File.ReadAllText(launcherPath);
        Assert.True(launcherSource.Contains("Clickra.Desktop.exe", StringComparison.Ordinal),
            "ClickraLauncher must route GUI and context-menu invocations to Clickra.Desktop.exe.");
        Assert.False(launcherSource.Contains("TryActivateFluent", StringComparison.Ordinal) ||
                     launcherSource.Contains("Clickra.exe", StringComparison.Ordinal),
            "ClickraLauncher must not reference Fluent or Clickra.exe after Desktop became the default UI.");
        Assert.True(launcherSource.Contains("psi.ArgumentList.Add", StringComparison.Ordinal) &&
                    launcherSource.Contains("IsVersionFlag", StringComparison.Ordinal) &&
                    launcherSource.Contains("IsDeployFlag", StringComparison.Ordinal),
            "ClickraLauncher must forward action arguments to Clickra.Desktop.exe and handle --version / --deploy itself.");
        Assert.True(launcherSource.Contains("MessageBoxW", StringComparison.Ordinal) &&
                    launcherSource.Contains("WriteLog", StringComparison.Ordinal),
            "ClickraLauncher must show a system error dialog and write to ClickraLog if Clickra.Desktop.exe cannot be started.");
    }

    private static void GuardDesktopMotionAndNavigation()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        // 1. Motion.cs must dynamically evaluate motion preference without caching stale session values
        string motionPath = Path.Combine(root, "src", DesktopProjectDir, "Controls", "Motion.cs");
        Assert.True(File.Exists(motionPath), "Motion.cs must exist.");
        string motionSource = File.ReadAllText(motionPath);
        Assert.True(motionSource.Contains("public static bool Enabled => DetectEnabled();", StringComparison.Ordinal),
            "Motion.Enabled must dynamically evaluate system motion preference.");

        // 2. SettingsPage must subscribe to SettingsSectionRequested and bring destination into view
        string settingsPagePath = Path.Combine(root, "src", DesktopProjectDir, DesktopViewsDir, DesktopPagesDir, "SettingsPage.axaml.cs");
        Assert.True(File.Exists(settingsPagePath), "SettingsPage.axaml.cs must exist.");
        string settingsSource = File.ReadAllText(settingsPagePath);
        Assert.True(settingsSource.Contains("SettingsSectionRequested", StringComparison.Ordinal),
            "SettingsPage must subscribe to SettingsSectionRequested.");
        Assert.True(settingsSource.Contains("ContextMenuGroup.BringIntoView()", StringComparison.Ordinal),
            "SettingsPage must scroll destination section into view on request.");

        // 3. THIRD-PARTY-NOTICES.txt must contain SIL Open Font License 1.1 full text
        string noticesPath = Path.Combine(root, "THIRD-PARTY-NOTICES.txt");
        Assert.True(File.Exists(noticesPath), "THIRD-PARTY-NOTICES.txt must exist.");
        string noticesText = File.ReadAllText(noticesPath);
        Assert.True(noticesText.Contains("SIL OPEN FONT LICENSE Version 1.1", StringComparison.Ordinal),
            "THIRD-PARTY-NOTICES.txt must include full SIL OFL 1.1 text.");
    }

    private static void GuardDesktopResumeConcurrencyContracts()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string hostPath = Path.Combine(root, "src", DesktopProjectDir, DesktopViewModelsDir, "HistoryRowHost.cs");
        Assert.True(File.Exists(hostPath), "HistoryRowHost.cs must exist.");
        string hostText = File.ReadAllText(hostPath);
        Assert.True(hostText.Contains("if (IsBusy?.Invoke() == true)", StringComparison.Ordinal),
            "HistoryRowHost must recheck busy state in deferred resume callbacks.");

        string convertPath = Path.Combine(root, "src", DesktopProjectDir, DesktopViewModelsDir, "ConvertViewModel.cs");
        Assert.True(File.Exists(convertPath), "ConvertViewModel.cs must exist.");
        string convertText = File.ReadAllText(convertPath);
        Assert.True(convertText.Contains("ReturnToParked(task.TaskId", StringComparison.Ordinal),
            "ConvertViewModel must return claimed tasks to parked when execution cannot proceed.");
    }

    private static void GuardDesktopConvertPageInvariants()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string axamlPath = Path.Combine(root, "src", DesktopProjectDir, DesktopViewsDir, DesktopPagesDir, "ConvertPage.axaml");
        Assert.True(File.Exists(axamlPath), "ConvertPage.axaml must exist.");
        string axamlText = File.ReadAllText(axamlPath);

        // 1. Back button and offstage style
        Assert.True(axamlText.Contains("<Style Selector=\"Button.offstage\">", StringComparison.Ordinal),
            "ConvertPage.axaml must declare Style Selector='Button.offstage' with Opacity 0 and IsHitTestVisible False.");
        Assert.True(axamlText.Contains("Name=\"BackToStartButton\"", StringComparison.Ordinal),
            "ConvertPage.axaml must contain BackToStartButton in the file summary row.");
        Assert.True(axamlText.Contains("Classes.offstage=\"{Binding !IsActionCatalog}\"", StringComparison.Ordinal),
            "BackToStartButton must bind Classes.offstage to !IsActionCatalog to prevent layout shifting.");
        Assert.False(axamlText.Contains("RePickFilesButton", StringComparison.Ordinal),
            "ConvertPage.axaml must not contain obsolete RePickFilesButton.");

        // 2. Drag overlay hit-test
        Assert.True(axamlText.Contains("Name=\"DragOverlay\"", StringComparison.Ordinal),
            "ConvertPage.axaml must contain DragOverlay Panel.");
        Assert.True(axamlText.Contains("IsHitTestVisible=\"False\"", StringComparison.Ordinal) &&
                    axamlText.Contains("Name=\"DragOverlay\"", StringComparison.Ordinal),
            "DragOverlay Panel must set IsHitTestVisible='False' to avoid blocking file drop routing.");

        // 3. Code-behind click handler
        string csPath = Path.Combine(root, "src", DesktopProjectDir, DesktopViewsDir, DesktopPagesDir, "ConvertPage.axaml.cs");
        Assert.True(File.Exists(csPath), "ConvertPage.axaml.cs must exist.");
        string csText = File.ReadAllText(csPath);
        Assert.True(csText.Contains("BackToStartButton.Click += (_, _) => GetViewModel()?.ResetToStart();", StringComparison.Ordinal),
            "ConvertPage.axaml.cs must wire BackToStartButton.Click to ResetToStart().");
    }

    private static void GuardDesktopAboutVersionHasNoPrereleaseTag()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string settingsAxaml = File.ReadAllText(Path.Combine(root, "src", DesktopProjectDir, DesktopViewsDir, DesktopPagesDir, "SettingsPage.axaml"));
        string settingsVm = File.ReadAllText(Path.Combine(root, "src", DesktopProjectDir, DesktopViewModelsDir, "SettingsViewModel.cs"));
        string externalOpen = File.ReadAllText(Path.Combine(root, "src", DesktopProjectDir, DesktopViewModelsDir, "ExternalOpen.cs"));

        Assert.True(settingsAxaml.Contains("AboutVersionText", StringComparison.Ordinal),
            "SettingsPage.axaml must bind the About version to AboutVersionText instead of hardcoding a version string.");
        Assert.True(settingsVm.Contains("AboutVersionText", StringComparison.Ordinal),
            "SettingsViewModel must expose AboutVersionText.");

        foreach (string tag in new[] { "preview", "alpha", "beta" })
        {
            Assert.False(settingsAxaml.Contains("Clickra ", StringComparison.Ordinal) && settingsAxaml.Contains(tag, StringComparison.OrdinalIgnoreCase),
                $"SettingsPage.axaml must not contain prerelease tag '{tag}' in version display.");
            Assert.False(externalOpen.Contains(tag, StringComparison.OrdinalIgnoreCase),
                $"ExternalOpen.cs AppVersion must not contain prerelease tag '{tag}'.");
        }
    }
}
