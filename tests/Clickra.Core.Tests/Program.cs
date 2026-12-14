using Clickra.Core.Tests;

// 隔離 ClickraStorage 資料目錄：整個測試套件使用暫存目錄，不讀寫真實使用者
// 資料（%LOCALAPPDATA%\Clickra）。必須在任何 ClickraStorage 靜態初始化之前設定。
string testDataDir = Path.Combine(TestSuite.GetTestDataRoot(), $"clickra-test-data-{Guid.NewGuid():N}");
Directory.CreateDirectory(testDataDir);
Environment.SetEnvironmentVariable("CLICKRA_DATA_DIR", testDataDir);

int benchIdx = Array.IndexOf(args, "--pdf-benchmark");
if (benchIdx >= 0)
{
    string outDir = benchIdx + 1 < args.Length ? args[benchIdx + 1] : Path.Combine(testDataDir, "pdf-bench");
    int extraIdx = Array.IndexOf(args, "--extra");
    string? extraPath = extraIdx >= 0 && extraIdx + 1 < args.Length ? args[extraIdx + 1] : null;
    int extraDirIdx = Array.IndexOf(args, "--extra-dir");
    string? extraDir = extraDirIdx >= 0 && extraDirIdx + 1 < args.Length ? args[extraDirIdx + 1] : null;
    return PdfCompressionBenchmark.RunCliBenchmark(outDir, extraPath, extraDir);
}

// Mirrors tests/PdfRegression/run_translation_tests.py --require-fixtures:
// when set, fixture-dependent tests that cannot run are reported as failures
// instead of skips, so a regression gate that expects fixtures fails loudly
// when they are missing rather than quietly passing.
bool requireFixtures = args.Contains("--require-fixtures", StringComparer.Ordinal);
bool clean = args.Contains("--clean", StringComparer.OrdinalIgnoreCase);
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
if (guardsOnly)
{
    filterMode = TestFilterMode.GuardsOnly;
}
else if (functionalOnly)
{
    filterMode = TestFilterMode.FunctionalOnly;
}

if (clean)
{
    var (dirs, files) = TestSuite.CleanStaleArtifacts(testDataDir);
    Console.WriteLine($"[Clean] Cleaned {dirs} stale directory(s) and {files} leftover artifact file(s).");
}
int filterIdx = Array.FindIndex(args, a => a.Equals("--filter", StringComparison.OrdinalIgnoreCase));
string? nameFilter = filterIdx >= 0 && filterIdx + 1 < args.Length ? args[filterIdx + 1] : null;
int repeatIdx = Array.FindIndex(args, a => a.Equals("--repeat", StringComparison.OrdinalIgnoreCase));
int repeatCount = repeatIdx >= 0 && repeatIdx + 1 < args.Length && int.TryParse(args[repeatIdx + 1], out int r) ? Math.Max(1, r) : 1;

var runner = new TestRunner(requireFixtures, filterMode, nameFilter, repeatCount);

TestSuite.RegisterPentestGrayPromptTests(runner);
TestSuite.RegisterFinalProjectTests(runner);
TestSuite.RegisterGitPolicyTests(runner);
TestSuite.RegisterTogllLayoutTests(runner);
TestSuite.RegisterFigureRegressionTests(runner);
TestSuite.RegisterPdfLayoutRegressionTests(runner);
TestSuite.RegisterTranslationTests(runner);
TestSuite.RegisterLibreOfficeEngineTests(runner);
TestSuite.RegisterFileBackupTests(runner);
TestSuite.RegisterOfficeEngineReliabilityTests(runner);
TestSuite.RegisterPdfCompressionTests(runner);
TestSuite.RegisterPdfMergeTests(runner);
TestSuite.RegisterPdfSplitTests(runner);
TestSuite.RegisterPdfPrintTests(runner);
TestSuite.RegisterPrintBatchTests(runner);
TestSuite.RegisterPdfToImageTests(runner);
TestSuite.RegisterPdfPageRendererTests(runner);
TestSuite.RegisterBatchRenameTests(runner);
TestSuite.RegisterVisualSplitterParityTests(runner);
TestSuite.RegisterPdfDecryptTests(runner);
TestSuite.RegisterPdfUnlockStepTests(runner);
TestSuite.RegisterTaskQueueTests(runner);
TestSuite.RegisterConversionWorkspaceStateTests(runner);
TestSuite.RegisterUseCaseSettingsInjectionTests(runner);
TestSuite.RegisterArchitectureBoundaryTests(runner);
TestSuite.RegisterWicImageTests(runner);
TestSuite.RegisterImageConvertTests(runner);
TestSuite.RegisterImageCompressionTests(runner);
TestSuite.RegisterMarkdownToPdfTests(runner);
TestSuite.RegisterMarkdownToWordTests(runner);
TestSuite.RegisterMarkdownUiIntegrationTests(runner);
TestSuite.RegisterSettingsRegistryTests(runner);
TestSuite.RegisterHistoryFeedTests(runner);
TestSuite.RegisterLocalizationOrphanTests(runner);
TestSuite.RegisterUiResourceCoverageTests(runner);
TestSuite.RegisterMsixToolingTests(runner);
TestSuite.RegisterCliHeadlessTests(runner);
TestSuite.RegisterUniversalPackageTests(runner);
TestSuite.RegisterDesktopArchitectureTests(runner);
TestSuite.RegisterDesktopContextMenuTests(runner);
TestSuite.RegisterMainWindowQueueTests(runner);
TestSuite.RegisterDesktopLocalizationTests(runner);
TestSuite.RegisterCoreMessageLocalizationTests(runner);
TestSuite.RegisterClickraLogTests(runner);
TestSuite.RegisterBatch4CoreGapsTests(runner);
TestSuite.RegisterBatch4ExternalToolsTests(runner);
TestSuite.RegisterPlatformCapabilityTests(runner);
TestSuite.RegisterBitmapServiceTests(runner);
TestSuite.RegisterLinuxContextMenuTests(runner);
runner.RunGuard("All TestSuite Register* methods are invoked", () =>
{
    string? testDir = TestSuite.FindRepoRoot() is { } root ? Path.Combine(root, "tests", "Clickra.Core.Tests") : null;
    if (testDir is null || !Directory.Exists(testDir)) return;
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

// Print an explicit summary so CI logs show the actual executed test count
// instead of only a build-success signal. Skipped counts fixture-dependent
// tests whose git-ignored test_pdfs/ fixtures are absent (fresh CI checkout).
if (filterMode != TestFilterMode.FunctionalOnly)
{
    Console.WriteLine($"[Localization] Orphan baseline: {TestSuite.UnconsumedKeyBaselineCount} keys remaining (ceiling: {TestSuite.BaselineCeiling}, monotonic shrinking)");
}
runner.PrintSummary();

try
{
    if (Directory.Exists(testDataDir))
    {
        Directory.Delete(testDataDir, recursive: true);
    }
}
catch
{
    // Best-effort cleanup of the isolated data dir.
}

return runner.Failures == 0 ? 0 : 1;
