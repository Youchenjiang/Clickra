using System;
using System.IO;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string NautilusDirectory = "nautilus";
    private const string InstalledLinuxExe = "/opt/clickra/Clickra.Desktop";
    private const string DefaultLinuxMenuTitle = "Process with Clickra";
    private const string FormerZhTwLinuxMenuTitle = "用 Clickra 處理";
    private const string ZhTwLinuxMenuTitle = "用搞定啦處理";

    public static void RegisterLinuxContextMenuTests(TestRunner runner)
    {
        runner.Run("Linux context menu installs four file manager configs with localized names", () =>
        {
            string tempHome = Path.Combine(GetTestDataRoot(), $"clickra-linux-cm-{Guid.NewGuid():N}");
            try
            {
                string exePath = "/opt/clickra/Clickra Desktop/Clickra.Desktop";
                LinuxContextMenuService.Install(exePath, ZhTwLinuxMenuTitle, tempHome);

                Assert.True(LinuxContextMenuService.IsInstalled(tempHome), "Expected IsInstalled to return true after Install.");
                Assert.True(LinuxContextMenuService.GetInstalledNautilusScriptName(tempHome) == ZhTwLinuxMenuTitle,
                    "Expected Nautilus script name to match localized entry title.");

                var targets = LinuxContextMenuService.GetTargetPaths(tempHome, ZhTwLinuxMenuTitle);
                Assert.True(targets.Count == 4, $"Expected 4 target paths, got {targets.Count}");

                foreach (string target in targets)
                {
                    Assert.True(File.Exists(target), $"Expected config file to exist: {target}");
                    string content = File.ReadAllText(target);
                    Assert.True(content.Contains(LinuxContextMenuService.ManagedMarker, StringComparison.Ordinal),
                        $"Missing Clickra marker in {target}");
                    Assert.True(content.Contains(exePath, StringComparison.Ordinal),
                        $"Missing executable path in {target}");
                    if (!target.Contains(NautilusDirectory, StringComparison.Ordinal))
                    {
                        Assert.True(content.Contains("Name[zh_TW]=用搞定啦處理", StringComparison.Ordinal)
                            && content.Contains("Name[en]=Process with Clickra", StringComparison.Ordinal)
                            && content.Contains("Name[ja]=Clickra で処理", StringComparison.Ordinal)
                            && content.Contains("Name[ko]=Clickra로 처리", StringComparison.Ordinal),
                            $"Expected localized Name[xx] entries in {target}");
                    }
                }
            }
            finally
            {
                if (Directory.Exists(tempHome))
                    Directory.Delete(tempHome, recursive: true);
            }
        });

        runner.Run("Linux context menu uninstall deletes any localized Clickra script only", () =>
        {
            string tempHome = Path.Combine(GetTestDataRoot(), $"clickra-linux-cm-{Guid.NewGuid():N}");
            try
            {
                string nautilusDir = Path.Combine(tempHome, NautilusDirectory, "scripts");
                Directory.CreateDirectory(nautilusDir);
                string userScript = Path.Combine(nautilusDir, "User Custom Script");
                File.WriteAllText(userScript, "#!/usr/bin/env bash\necho hello\n");

                string nemoDir = Path.Combine(tempHome, "nemo", "actions");
                Directory.CreateDirectory(nemoDir);
                string foreignNemo = Path.Combine(nemoDir, "clickra.nemo_action");

                LinuxContextMenuService.Install(InstalledLinuxExe, ZhTwLinuxMenuTitle, tempHome);
                File.WriteAllText(foreignNemo, "[Nemo Action]\nName=Third Party\nExec=other %F\n");

                int removed = LinuxContextMenuService.Uninstall(tempHome);
                Assert.True(removed == 3, $"Expected 3 managed files removed (excluding foreign nemo file), got {removed}");
                Assert.True(File.Exists(userScript), "User script must never be deleted.");
                Assert.True(File.Exists(foreignNemo), "Foreign file without Clickra marker must never be deleted.");
                Assert.True(!LinuxContextMenuService.IsInstalled(tempHome), "Expected IsInstalled to be false after Uninstall.");
            }
            finally
            {
                if (Directory.Exists(tempHome))
                    Directory.Delete(tempHome, recursive: true);
            }
        });

        runner.Run("Linux context menu refreshes path and renames Nautilus script on language change", () =>
        {
            string tempHome = Path.Combine(GetTestDataRoot(), $"clickra-linux-cm-{Guid.NewGuid():N}");
            try
            {
                string oldExe = "/opt/old/Clickra.Desktop";
                string newExe = "/opt/new/Clickra.Desktop";
                LinuxContextMenuService.Install(oldExe, DefaultLinuxMenuTitle, tempHome);

                bool unchanged = LinuxContextMenuService.RefreshExecutablePathIfInstalled(oldExe, DefaultLinuxMenuTitle, tempHome);
                Assert.True(!unchanged, "Expected no rewrite when executable path and language have not changed.");

                bool refreshed = LinuxContextMenuService.RefreshExecutablePathIfInstalled(newExe, ZhTwLinuxMenuTitle, tempHome);
                Assert.True(refreshed, "Expected rewrite when executable path or language changed.");
                Assert.True(LinuxContextMenuService.GetInstalledNautilusScriptName(tempHome) == ZhTwLinuxMenuTitle,
                    "Expected Nautilus script to be renamed to new language.");
                Assert.True(!File.Exists(Path.Combine(tempHome, NautilusDirectory, "scripts", DefaultLinuxMenuTitle)),
                    "Old English Nautilus script must be removed after rename.");

                foreach (string target in LinuxContextMenuService.GetTargetPaths(tempHome, ZhTwLinuxMenuTitle))
                {
                    string content = File.ReadAllText(target);
                    Assert.True(content.Contains(newExe, StringComparison.Ordinal), $"Expected new path in {target}");
                    Assert.True(!content.Contains(oldExe, StringComparison.Ordinal), $"Did not expect old path in {target}");
                }
            }
            finally
            {
                if (Directory.Exists(tempHome))
                    Directory.Delete(tempHome, recursive: true);
            }
        });

        runner.Run("Linux context menu takes the new Chinese name after an update", TestLinuxMenuTakesNewName);

        runner.Run("Linux context menu shows on folders in Dolphin, also after an update", TestDolphinMenuOnFolders);

        runner.Run("Relaunch path is the AppImage file only when Clickra itself runs from the mounted folder", TestRelaunchPath);

        runner.RunGuard("Relaunch path: the desktop app never keeps the path of the running process",
            TestDesktopUsesRelaunchPath);
    }

    /// <summary>An entry written before the Chinese name changed is replaced, not left beside the new one.</summary>
    private static void TestLinuxMenuTakesNewName()
    {
        string tempHome = Path.Combine(GetTestDataRoot(), $"clickra-linux-cm-{Guid.NewGuid():N}");
        try
        {
            const string exe = InstalledLinuxExe;
            LinuxContextMenuService.Install(exe, FormerZhTwLinuxMenuTitle, tempHome);

            Assert.True(LinuxContextMenuService.RefreshExecutablePathIfInstalled(exe, ZhTwLinuxMenuTitle, tempHome),
                "Expected the entry to be rewritten under the new name.");
            string[] scripts = Directory.GetFiles(Path.Combine(tempHome, NautilusDirectory, "scripts"));
            Assert.Equal(1, scripts.Length);
            Assert.Equal(ZhTwLinuxMenuTitle, Path.GetFileName(scripts[0]));
        }
        finally
        {
            if (Directory.Exists(tempHome))
                Directory.Delete(tempHome, recursive: true);
        }
    }

    private static void TestDolphinMenuOnFolders()
    {
        string tempHome = Path.Combine(GetTestDataRoot(), $"clickra-linux-cm-{Guid.NewGuid():N}");
        try
        {
            const string exe = InstalledLinuxExe;
            LinuxContextMenuService.Install(exe, DefaultLinuxMenuTitle, tempHome);
            string kdePath = Path.Combine(tempHome, "kio", "servicemenus", "clickra.desktop");
            string installed = File.ReadAllText(kdePath);
            Assert.True(installed.Contains("inode/directory;", StringComparison.Ordinal), "Dolphin needs the folder type listed.");

            // The entry an earlier version wrote, for files only.
            File.WriteAllText(kdePath, installed.Replace("inode/directory;", "", StringComparison.Ordinal));
            Assert.True(LinuxContextMenuService.RefreshExecutablePathIfInstalled(exe, DefaultLinuxMenuTitle, tempHome),
                "An entry without folders is written again.");
            Assert.Equal(installed, File.ReadAllText(kdePath));
        }
        finally
        {
            if (Directory.Exists(tempHome))
                Directory.Delete(tempHome, recursive: true);
        }
    }

    private static void TestDesktopUsesRelaunchPath()
    {
        string root = FindRepoRoot() ?? throw new TestSkippedException(RepositoryRootMissingMessage);
        string desktopDir = Path.Combine(root, "src", "Clickra.Desktop");
        foreach (string file in Directory.EnumerateFiles(desktopDir, "*.cs", SearchOption.AllDirectories))
        {
            Assert.False(File.ReadAllText(file).Contains("Environment.ProcessPath", StringComparison.Ordinal),
                $"{Path.GetRelativePath(root, file)} must use AppExecutable.RelaunchPath: an AppImage's process path is gone after it closes.");
        }
    }

    private static void TestRelaunchPath()
    {
        const string AppImage = "/home/me/Downloads/clickra-desktop-linux-x64.AppImage";
        const string MountedFolder = "/home/me/.cache/.mount_clickrAbCdEf";
        const string MountedExe = MountedFolder + "/usr/lib/clickra/Clickra.Desktop";
        const string InstalledExe = InstalledLinuxExe;

        Assert.Equal(AppImage, AppExecutable.ResolveRelaunchPath(MountedExe, AppImage, MountedFolder));
        Assert.Equal(AppImage, AppExecutable.ResolveRelaunchPath(MountedExe, AppImage, MountedFolder + "/"));
        Assert.Equal(InstalledExe, AppExecutable.ResolveRelaunchPath(InstalledExe, null, null));

        // Another program's AppImage started this Clickra, so its variables say nothing about us.
        Assert.Equal(InstalledExe, AppExecutable.ResolveRelaunchPath(InstalledExe, "/home/me/files.AppImage", MountedFolder));
        Assert.Equal(MountedFolder + "2/Clickra.Desktop",
            AppExecutable.ResolveRelaunchPath(MountedFolder + "2/Clickra.Desktop", AppImage, MountedFolder));
        Assert.True(AppExecutable.ResolveRelaunchPath(null, AppImage, MountedFolder) is null, "No process path means no path to start.");
    }
}
