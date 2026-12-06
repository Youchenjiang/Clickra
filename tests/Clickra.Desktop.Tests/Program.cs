using System.Reflection;
using System.Runtime.Versioning;
using Clickra.Core.Diagnostics;
using Clickra.Desktop.Tests;

string suiteTempRoot = Path.Combine(Path.GetTempPath(), $"clickra-desktop-tests-{Guid.NewGuid():N}");
Directory.CreateDirectory(suiteTempRoot);
Environment.SetEnvironmentVariable("CLICKRA_DATA_DIR", suiteTempRoot);

int uiSmokeIdx = Array.FindIndex(args, a => a.Equals("--ui-smoke", StringComparison.OrdinalIgnoreCase));
if (uiSmokeIdx >= 0)
{
    string outDir = uiSmokeIdx + 1 < args.Length
        ? args[uiSmokeIdx + 1]
        : Path.Combine(Directory.GetCurrentDirectory(), "tmp", "ui-smoke");
    try
    {
        return UiSmokeRunner.Run(outDir);
    }
    finally
    {
        try
        {
            if (Directory.Exists(suiteTempRoot))
            {
                Directory.Delete(suiteTempRoot, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of the isolated data dir.
        }
    }
}

bool requireFixtures = args.Contains("--require-fixtures", StringComparer.Ordinal);
bool guardsOnly = args.Contains("--guards", StringComparer.OrdinalIgnoreCase) ||
                  args.Contains("--guards-only", StringComparer.OrdinalIgnoreCase);
bool functionalOnly = args.Contains("--functional", StringComparer.OrdinalIgnoreCase) ||
                      args.Contains("--functional-only", StringComparer.OrdinalIgnoreCase);

if (guardsOnly && functionalOnly)
{
    await Console.Error.WriteLineAsync("Error: Cannot specify both --guards and --functional flags simultaneously.");
    return 2;
}

var filterMode = TestFilterMode.All;
if (guardsOnly) filterMode = TestFilterMode.GuardsOnly;
else if (functionalOnly) filterMode = TestFilterMode.FunctionalOnly;

HeadlessHost.EnsureInitialized();

string coreTfm = typeof(ClickraLog).Assembly
    .GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "Unknown";
string corePlatform = typeof(ClickraLog).Assembly
    .GetCustomAttribute<TargetPlatformAttribute>()?.PlatformName ?? "Neutral";
Console.WriteLine($"[Runtime] Clickra.Core TargetFramework: {coreTfm} ({corePlatform})");

var runner = new TestRunner(suiteTempRoot, requireFixtures, filterMode);

TestSuite.RegisterDesktopContextMenuTests(runner);
TestSuite.RegisterMainWindowQueueTests(runner);
TestSuite.RegisterConvertFlowTests(runner);
TestSuite.RegisterWindowsAndSeamTests(runner);
TestSuite.RegisterBatch2OptionsAndWorkspacesTests(runner);
TestSuite.RegisterCompactProgressTests(runner);
TestSuite.RegisterBatch3HistoryTests(runner);
TestSuite.RegisterBatch3SettingsAndMainWindowTests(runner);
TestSuite.RegisterBatch3OrderAndPrintPreviewTests(runner);

runner.PrintSummary();

try
{
    if (Directory.Exists(suiteTempRoot))
    {
        Directory.Delete(suiteTempRoot, recursive: true);
    }
}
catch
{
    // Best-effort cleanup of the isolated data dir.
}

return runner.Failures == 0 ? 0 : 1;
