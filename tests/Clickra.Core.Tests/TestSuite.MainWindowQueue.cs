using System;
using System.IO;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterMainWindowQueueTests(TestRunner runner)
    {
        runner.RunGuard("MainWindow queue: CompactProgressWindow types do not reference ConversionJobQueue", GuardCompactDoesNotReferenceQueue);
    }

    private static void GuardCompactDoesNotReferenceQueue()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string[] isolatedPaths =
        {
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "CompactProgressViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, "QuietContextMenuRunner.cs"),
        };

        foreach (string path in isolatedPaths)
        {
            string text = File.ReadAllText(path);
            Assert.True(!text.Contains("ConversionJobQueue", StringComparison.Ordinal),
                $"Compact/quiet mode file must not reference ConversionJobQueue: {Path.GetFileName(path)}");
        }
    }
}
