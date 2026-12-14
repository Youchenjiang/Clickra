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
    return UiSmokeRunner.HandleCliAndCleanup(args, uiSmokeIdx, suiteTempRoot);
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

int filterIdx = Array.FindIndex(args, a => a.Equals("--filter", StringComparison.OrdinalIgnoreCase));
string? nameFilter = filterIdx >= 0 && filterIdx + 1 < args.Length ? args[filterIdx + 1] : null;
int repeatIdx = Array.FindIndex(args, a => a.Equals("--repeat", StringComparison.OrdinalIgnoreCase));
int repeatCount = repeatIdx >= 0 && repeatIdx + 1 < args.Length && int.TryParse(args[repeatIdx + 1], out int r) ? Math.Max(1, r) : 1;

var runner = new TestRunner(suiteTempRoot, requireFixtures, filterMode, nameFilter, repeatCount);

TestSuite.RegisterDesktopContextMenuTests(runner);
TestSuite.RegisterMainWindowQueueTests(runner);
TestSuite.RegisterConvertFlowTests(runner);
TestSuite.RegisterWindowsAndSeamTests(runner);
TestSuite.RegisterBatch2OptionsAndWorkspacesTests(runner);
TestSuite.RegisterCompactProgressTests(runner);
TestSuite.RegisterBatch3HistoryTests(runner);
TestSuite.RegisterBatch3SettingsAndMainWindowTests(runner);
TestSuite.RegisterBatch3OrderAndPrintPreviewTests(runner);
runner.RunGuard("All TestSuite Register* methods are invoked", () =>
{
    string? dir = AppContext.BaseDirectory;
    while (dir is not null && !Directory.Exists(Path.Combine(dir, "tests", "Clickra.Desktop.Tests")))
        dir = Directory.GetParent(dir)?.FullName;
    if (dir is null) return;
    string testDir = Path.Combine(dir, "tests", "Clickra.Desktop.Tests");
    string allSource = string.Join("\n", Directory.EnumerateFiles(testDir, "*.cs").Select(File.ReadAllText));
    var registerMethods = typeof(TestSuite)
        .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
        .Where(m => m.Name.StartsWith("Register", StringComparison.Ordinal) &&
                    m.GetParameters().Length == 1 &&
                    m.GetParameters()[0].ParameterType == typeof(TestRunner))
        .Select(m => m.Name)
        .Distinct(StringComparer.Ordinal);
    var uncalled = registerMethods.Where(name =>
        System.Text.RegularExpressions.Regex.Matches(allSource, $@"\b{System.Text.RegularExpressions.Regex.Escape(name)}\s*\(").Count < 2).ToList();
    Assert.True(uncalled.Count == 0, $"Uncalled TestSuite Register* methods: {string.Join(", ", uncalled)}");
});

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
