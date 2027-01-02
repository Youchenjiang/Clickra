using Clickra.Core.Tests;

// 隔離 ClickraStorage 資料目錄：整個測試套件使用暫存目錄，不讀寫真實使用者
// 資料（%LOCALAPPDATA%\Clickra）。必須在任何 ClickraStorage 靜態初始化之前設定。
string testDataDir = Path.Combine(TestSuite.GetTestDataRoot(), $"clickra-test-data-{Guid.NewGuid():N}");
Directory.CreateDirectory(testDataDir);
Environment.SetEnvironmentVariable("CLICKRA_DATA_DIR", testDataDir);

if (args.Contains("--pdf-benchmark", StringComparer.Ordinal))
{
    return PdfCompressionBenchmark.RunCliBenchmark(
        ValueAfter("--pdf-benchmark") ?? Path.Combine(testDataDir, "pdf-bench"),
        ValueAfter("--extra"),
        ValueAfter("--extra-dir"));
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

TestFilterMode filterMode = (guardsOnly, functionalOnly) switch
{
    (true, _) => TestFilterMode.GuardsOnly,
    (_, true) => TestFilterMode.FunctionalOnly,
    _ => TestFilterMode.All,
};

if (clean)
{
    var (dirs, files) = TestSuite.CleanStaleArtifacts(testDataDir);
    Console.WriteLine($"[Clean] Cleaned {dirs} stale directory(s) and {files} leftover artifact file(s).");
}
int repeatCount = int.TryParse(ValueAfter("--repeat"), out int repeat) ? Math.Max(1, repeat) : 1;

var runner = new TestRunner(requireFixtures, filterMode, ValueAfter("--filter"), repeatCount);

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
TestSuite.RegisterChineseTextTests(runner);
TestSuite.RegisterChineseDocumentTests(runner);
TestSuite.RegisterOfficeEngineStateTests(runner);
TestSuite.RegisterAutomationObjectTests(runner);
TestSuite.RegisterOfficeExportTests(runner);
TestSuite.RegisterPdfCompressionTests(runner);
TestSuite.RegisterPdfMergeTests(runner);
TestSuite.RegisterPdfSplitTests(runner);
TestSuite.RegisterOutputNamingTests(runner);
TestSuite.RegisterPdfPrintTests(runner);
TestSuite.RegisterPrintBatchTests(runner);
TestSuite.RegisterPdfToImageTests(runner);
TestSuite.RegisterPdfToMarkdownTests(runner);
TestSuite.RegisterPdfToPptxTests(runner);
TestSuite.RegisterPdfToPptxScanTests(runner);
TestSuite.RegisterPdfPageRendererTests(runner);
TestSuite.RegisterBatchRenameTests(runner);
TestSuite.RegisterFolderMenuTests(runner);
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
TestSuite.RegisterMarkdownPaperTests(runner);
TestSuite.RegisterMarkdownWordFormatTests(runner);
TestSuite.RegisterMarkdownInlineTextTests(runner);
TestSuite.RegisterWordToMarkdownTests(runner);
TestSuite.RegisterMarkdownUiIntegrationTests(runner);
TestSuite.RegisterSettingsRegistryTests(runner);
TestSuite.RegisterUpdateTests(runner);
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
TestSuite.RegisterImageEditTests(runner);
TestSuite.RegisterRotateTests(runner);
TestSuite.RegisterManagedGifEncoderTests(runner);
TestSuite.RegisterProjectionTests(runner);
TestSuite.RegisterLinuxContextMenuTests(runner);
runner.RunGuard("All TestSuite Register* methods are invoked", () =>
    Clickra.Tests.Shared.TestRegistrationGuard.AssertAllRegisterMethodsInvoked(Path.Combine("tests", "Clickra.Core.Tests")));

// Print an explicit summary so CI logs show the actual executed test count
// instead of only a build-success signal. Skipped counts fixture-dependent
// tests whose git-ignored test_pdfs/ fixtures are absent (fresh CI checkout).
if (filterMode != TestFilterMode.FunctionalOnly)
{
    Console.WriteLine($"[Localization] Orphan baseline: {TestSuite.UnconsumedKeyBaselineCount} keys remaining (ceiling: {TestSuite.BaselineCeiling}, monotonic shrinking)");
}
runner.PrintSummary();

TestSuite.TryDeleteDirectory(testDataDir);

return runner.Failures == 0 ? 0 : 1;

// The argument right after an option, or null when the option is missing or comes last.
string? ValueAfter(string option)
{
    int index = Array.FindIndex(args, arg => arg.Equals(option, StringComparison.OrdinalIgnoreCase));
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
