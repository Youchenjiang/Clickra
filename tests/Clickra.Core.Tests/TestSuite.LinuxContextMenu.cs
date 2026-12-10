using System;
using System.IO;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterLinuxContextMenuTests(TestRunner runner)
    {
        runner.Run("Linux context menu installs four file manager configs with Clickra marker", () =>
        {
            string tempHome = Path.Combine(Path.GetTempPath(), $"clickra-linux-cm-{Guid.NewGuid():N}");
            try
            {
                string exePath = "/opt/clickra/Clickra Desktop/Clickra.Desktop";
                LinuxContextMenuService.Install(exePath, "用 Clickra 處理", tempHome);

                Assert.True(LinuxContextMenuService.IsInstalled(tempHome), "Expected IsInstalled to return true after Install.");
                var targets = LinuxContextMenuService.GetTargetPaths(tempHome);
                Assert.True(targets.Count == 4, $"Expected 4 target paths, got {targets.Count}");

                foreach (string target in targets)
                {
                    Assert.True(File.Exists(target), $"Expected config file to exist: {target}");
                    string content = File.ReadAllText(target);
                    Assert.True(content.Contains(LinuxContextMenuService.ManagedMarker, StringComparison.Ordinal),
                        $"Missing Clickra marker in {target}");
                    Assert.True(content.Contains(exePath, StringComparison.Ordinal),
                        $"Missing executable path in {target}");
                }
            }
            finally
            {
                if (Directory.Exists(tempHome))
                    Directory.Delete(tempHome, recursive: true);
            }
        });

        runner.Run("Linux context menu uninstall only deletes Clickra-managed files", () =>
        {
            string tempHome = Path.Combine(Path.GetTempPath(), $"clickra-linux-cm-{Guid.NewGuid():N}");
            try
            {
                string nautilusDir = Path.Combine(tempHome, "nautilus", "scripts");
                Directory.CreateDirectory(nautilusDir);
                string userScript = Path.Combine(nautilusDir, "User Custom Script");
                File.WriteAllText(userScript, "#!/usr/bin/env bash\necho hello\n");

                string nemoDir = Path.Combine(tempHome, "nemo", "actions");
                Directory.CreateDirectory(nemoDir);
                string foreignNemo = Path.Combine(nemoDir, "clickra.nemo_action");
                File.WriteAllText(foreignNemo, "[Nemo Action]\nName=Third Party\nExec=other %F\n");

                LinuxContextMenuService.Install("/opt/clickra/Clickra.Desktop", "Process with Clickra", tempHome);
                // Overwrite nemo file with foreign content lacking marker to verify Uninstall refuses to delete non-Clickra files.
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

        runner.Run("Linux context menu refreshes executable path when app moves", () =>
        {
            string tempHome = Path.Combine(Path.GetTempPath(), $"clickra-linux-cm-{Guid.NewGuid():N}");
            try
            {
                string oldExe = "/tmp/old/Clickra.Desktop";
                string newExe = "/opt/new/Clickra.Desktop";
                LinuxContextMenuService.Install(oldExe, "Process with Clickra", tempHome);

                bool unchanged = LinuxContextMenuService.RefreshExecutablePathIfInstalled(oldExe, "Process with Clickra", tempHome);
                Assert.True(!unchanged, "Expected no rewrite when executable path has not changed.");

                bool refreshed = LinuxContextMenuService.RefreshExecutablePathIfInstalled(newExe, "Process with Clickra", tempHome);
                Assert.True(refreshed, "Expected rewrite when executable path changed.");

                foreach (string target in LinuxContextMenuService.GetTargetPaths(tempHome))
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
    }
}
