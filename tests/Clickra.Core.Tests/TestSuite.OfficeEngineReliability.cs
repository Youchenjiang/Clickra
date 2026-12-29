using Clickra.Core.Application;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;
using Clickra.Core.Processors;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string PowerPointApp = "PowerPoint";
    private const string NullDisplay = "<null>";
    private const string OfficeTestLanguage = "en-US";

    private static string OfficeTestPath(string label) =>
        Path.Combine(Path.GetTempPath(), "ClickraOfficeTest", label, "soffice.exe");

    private static void WithRestoredOfficeSettings(Action action)
    {
        string originalEngine = ClickraStorage.GetSetting(ClickraSettings.OfficeEngine);
        string originalLanguage = ClickraStorage.GetSetting(ClickraSettings.Language);
        string originalLibreOfficePath = ClickraStorage.GetSetting(ClickraSettings.LibreOfficePath);
        string originalRemovalPending = ClickraStorage.GetSetting(ClickraSettings.LibreOfficeRemovalPendingRestart);
        try
        {
            action();
        }
        finally
        {
            ClickraStorage.SaveSetting(ClickraSettings.OfficeEngine, originalEngine);
            ClickraStorage.SaveSetting(ClickraSettings.Language, originalLanguage);
            ClickraStorage.SaveSetting(ClickraSettings.LibreOfficePath, originalLibreOfficePath);
            ClickraStorage.SaveSetting(ClickraSettings.LibreOfficeRemovalPendingRestart, originalRemovalPending);
        }
    }

    private static void SetUnavailableOfficeTestSettings(string path)
    {
        ClickraStorage.SaveSetting(ClickraSettings.OfficeEngine, ClickraSettings.OfficeEngineLibreOffice);
        ClickraStorage.SaveSetting(ClickraSettings.Language, OfficeTestLanguage);
        ClickraStorage.SaveSetting(ClickraSettings.LibreOfficePath, path);
        ClickraStorage.SaveSetting(ClickraSettings.LibreOfficeRemovalPendingRestart, ClickraSettings.ValueTrue);
    }

    public static void RegisterOfficeEngineReliabilityTests(TestRunner runner)
    {
        runner.Run("Excel to PDF use case owns legacy source-directory planning", () =>
            AssertOfficeUseCasePlanning(
                new ExcelToPdfUseCase(),
                ExcelToPdfUseCase.CommandName,
                "budget.xlsx",
                "placeholder"));

        runner.Run("PowerPoint to PDF use case owns legacy source-directory planning", () =>
            AssertOfficeUseCasePlanning(
                new PptToPdfUseCase(),
                PptToPdfUseCase.CommandName,
                "slides.pptx",
                "placeholder"));

        runner.Run("Word to PDF use case owns legacy source-directory planning", () =>
            AssertOfficeUseCasePlanning(
                new WordToPdfUseCase(),
                WordToPdfUseCase.CommandName,
                "report.docx",
                "fixture"));

        runner.Run("Office to PDF planning numbers outputs instead of replacing existing PDFs", () =>
        {
            AssertOfficePlanningKeepsExistingPdf(new WordToPdfUseCase(), WordToPdfUseCase.CommandName, ".docx", ".doc");
            AssertOfficePlanningKeepsExistingPdf(new ExcelToPdfUseCase(), ExcelToPdfUseCase.CommandName, ".xlsx", ".xls");
            AssertOfficePlanningKeepsExistingPdf(new PptToPdfUseCase(), PptToPdfUseCase.CommandName, ".pptx", ".ppt");
        });

        runner.Run("Office conversion planning snapshots saved execution settings", () =>
            WithRestoredOfficeSettings(() =>
            {
                string plannedPath = OfficeTestPath("snapshot");
                SetUnavailableOfficeTestSettings(plannedPath);

                RunWithTempDirectory(tempDir =>
                {
                    string input = Path.Combine(tempDir, "snapshot.docx");
                    File.WriteAllText(input, "fixture");
                    ConversionPlan plan = new WordToPdfUseCase().Plan(new ConversionRequest(
                        WordToPdfUseCase.CommandName,
                        new[] { input },
                        TrackTaskLifecycle: false));

                    ClickraStorage.SaveSetting(ClickraSettings.OfficeEngine, ClickraSettings.OfficeEngineMicrosoft);
                    ClickraStorage.SaveSetting(ClickraSettings.Language, "zh-TW");
                    ClickraStorage.SaveSetting(ClickraSettings.LibreOfficePath, OfficeTestPath("changed"));
                    ClickraStorage.SaveSetting(ClickraSettings.LibreOfficeRemovalPendingRestart, ClickraSettings.ValueFalse);

                    Assert.Equal(ClickraSettings.OfficeEngineLibreOffice, plan.NormalizedOptions["office_engine"].ToString() ?? "");
                    Assert.Equal(OfficeTestLanguage, plan.NormalizedOptions["office_language"].ToString() ?? "");
                    Assert.Equal(plannedPath, plan.NormalizedOptions["libreoffice_path"].ToString() ?? "");
                    Assert.True(
                        plan.NormalizedOptions["libreoffice_removal_pending_restart"] is bool removalPending && removalPending,
                        "Office conversion must retain the removal-pending value captured during planning.");
                });
            }));

        runner.Run("Office execution enforces readiness from the planned settings snapshot", () =>
            WithRestoredOfficeSettings(() =>
            {
                SetUnavailableOfficeTestSettings(OfficeTestPath("planned"));

                RunWithTempDirectory(tempDir =>
                {
                    string input = Path.Combine(tempDir, "not-executed.docx");
                    File.WriteAllText(input, "fixture");
                    var useCase = new WordToPdfUseCase();
                    ConversionPlan plan = useCase.Plan(new ConversionRequest(
                        WordToPdfUseCase.CommandName,
                        new[] { input },
                        TrackTaskLifecycle: false));

                    // Mutating live settings after planning must not make execution use a different policy snapshot.
                    ClickraStorage.SaveSetting(ClickraSettings.OfficeEngine, ClickraSettings.OfficeEngineMicrosoft);
                    ClickraStorage.SaveSetting(ClickraSettings.LibreOfficeRemovalPendingRestart, ClickraSettings.ValueFalse);

                    var interaction = new DelegateConversionInteraction(
                        (_, _, _, _) => Task.FromResult<string?>(null),
                        (_, _, _) => Task.FromResult<string?>(null),
                        (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));
                    ConversionResult result = useCase.ExecuteAsync(plan, interaction, null)
                        .GetAwaiter()
                        .GetResult();

                    Assert.True(
                        result.Status == ConversionResultStatus.Failed,
                        $"Expected readiness failure, got {result.Status}.");
                    Assert.Equal(
                        Localization.T("error_libreoffice_not_ready", OfficeTestLanguage),
                        result.Error ?? "");
                    Assert.False(File.Exists(plan.Outputs[0]),
                        "Office readiness failure must stop before processor execution creates output.");
                });
            }));

        runner.Run("Office readiness maps commands and supported app types", () =>
        {
            Assert.Equal(
                "Word.Application",
                OfficeEngineDetector.GetMicrosoftOfficeProgId("Word") ?? NullDisplay);
            Assert.Equal(
                "Excel.Application",
                OfficeEngineDetector.GetMicrosoftOfficeProgId("Excel") ?? NullDisplay);
            Assert.Equal(
                "PowerPoint.Application",
                OfficeEngineDetector.GetMicrosoftOfficeProgId(PowerPointApp) ?? NullDisplay);
            Assert.True(
                OfficeEngineDetector.GetMicrosoftOfficeProgId("Unknown") is null,
                "Unknown Office application types must not map to a COM ProgID.");
        });

        runner.Run("Office readiness registry probe executes for supported app types", () =>
        {
            // Installed Office availability is environment-dependent, so these are smoke calls.
            // The mapping semantics are asserted separately above.
            _ = OfficeEngineDetector.IsMicrosoftOfficeReady("Word");
            _ = OfficeEngineDetector.IsMicrosoftOfficeReady("Excel");
            _ = OfficeEngineDetector.IsMicrosoftOfficeReady(PowerPointApp);
            Assert.False(
                OfficeEngineDetector.IsMicrosoftOfficeReady("Unknown"),
                "Unknown Office application types must not be reported as registered.");
        });

        runner.Run("Office readiness maps conversion commands to Office applications", () =>
        {
            Assert.Equal("Word", OfficeEngineDetector.GetOfficeAppForCommand("word2pdf") ?? NullDisplay);
            Assert.Equal("Excel", OfficeEngineDetector.GetOfficeAppForCommand("excel2pdf") ?? NullDisplay);
            Assert.Equal(PowerPointApp, OfficeEngineDetector.GetOfficeAppForCommand("ppt2pdf") ?? NullDisplay);
            Assert.True(
                OfficeEngineDetector.GetOfficeAppForCommand("merge-pdf") is null,
                "Non-Office commands must not require an Office application.");
        });

        runner.Run("Office readiness applies an explicit engine policy", () =>
        {
            Assert.True(OfficeEngineDetector.IsSelectedEngineReady(ClickraSettings.DefaultOfficeEngineAuto, true, false), "Auto accepts Microsoft Office.");
            Assert.True(OfficeEngineDetector.IsSelectedEngineReady(ClickraSettings.DefaultOfficeEngineAuto, false, true), "Auto accepts LibreOffice.");
            Assert.False(OfficeEngineDetector.IsSelectedEngineReady(ClickraSettings.DefaultOfficeEngineAuto, false, false), "Auto rejects when no engine is available.");

            Assert.True(OfficeEngineDetector.IsSelectedEngineReady(ClickraSettings.OfficeEngineMicrosoft, true, false), "Microsoft mode requires Microsoft Office.");
            Assert.False(OfficeEngineDetector.IsSelectedEngineReady(ClickraSettings.OfficeEngineMicrosoft, false, true), "Microsoft mode must not silently select LibreOffice.");
            Assert.Equal("error_microsoftoffice_not_ready", OfficeEngineDetector.GetUnavailableErrorKey(ClickraSettings.OfficeEngineMicrosoft));

            Assert.True(OfficeEngineDetector.IsSelectedEngineReady(ClickraSettings.OfficeEngineLibreOffice, false, true), "LibreOffice mode requires LibreOffice.");
            Assert.False(OfficeEngineDetector.IsSelectedEngineReady(ClickraSettings.OfficeEngineLibreOffice, true, false), "LibreOffice mode must not silently select Microsoft Office.");
            Assert.Equal("error_libreoffice_not_ready", OfficeEngineDetector.GetUnavailableErrorKey(ClickraSettings.OfficeEngineLibreOffice));
        });

        runner.Run("Office fallback policy never retries a cancelled job", () =>
        {
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();

            Assert.False(
                PowerShellHelper.ShouldFallBackToLibreOffice("auto", "Word", cancelled.Token),
                "A cancelled Office job must not launch LibreOffice.");
            Assert.False(
                PowerShellHelper.ShouldFallBackToLibreOffice("microsoft", "Word", CancellationToken.None),
                "A pinned Microsoft engine must report its own failure.");
            Assert.True(
                PowerShellHelper.ShouldFallBackToLibreOffice("auto", "Word", CancellationToken.None),
                "An uncancelled automatic Word conversion may recover through LibreOffice.");
        });

        runner.Run("Office fallback policy recognizes recoverable Microsoft launch failures", () =>
        {
            Exception[] recoverable =
            {
                new InvalidOperationException("Office interop failed."),
                new NotSupportedException("Office application is unsupported."),
                new TimeoutException("Office interop timed out."),
                new System.ComponentModel.Win32Exception(),
                new IOException("Office output cannot be written."),
                new UnauthorizedAccessException("Office output access denied."),
                new System.Security.SecurityException()
            };

            foreach (Exception exception in recoverable)
            {
                Assert.True(
                    PowerShellHelper.IsRecoverableMicrosoftOfficeFailure(exception),
                    $"{exception.GetType().Name} should allow the automatic engine to recover through LibreOffice.");
            }

            Assert.False(
                PowerShellHelper.IsRecoverableMicrosoftOfficeFailure(
                    new PowerShellHelper.OfficeProcessTerminationException("Timed-out Office process still running.")),
                "A process that could not be terminated must never trigger concurrent LibreOffice fallback.");

            Assert.False(
                PowerShellHelper.IsRecoverableMicrosoftOfficeFailure(new OperationCanceledException()),
                "Cancellation must remain terminal and must not launch a fallback engine.");
            Assert.False(
                PowerShellHelper.IsRecoverableMicrosoftOfficeFailure(new ArgumentException("Invalid Office conversion input.")),
                "Programming/input errors must not be hidden by a fallback engine.");
        });

        runner.Run("Office conversion strategy resolver dispatches and falls back correctly", () =>
        {
            var msFake = new FakeOfficeStrategy("microsoft", canConvert: true, isReady: true);
            var loFake = new FakeOfficeStrategy("libreoffice", canConvert: true, isReady: true);
            var resolver = new OfficeConversionStrategyResolver(msFake, loFake);

            var request = new OfficeConversionRequest("Word", "test.docx", "test.pdf", 0, 1);
            var autoSettings = new OfficeConversionSettings("auto", "en", "", false);
            var libreSettings = new OfficeConversionSettings("libreoffice", "en", "", false);
            var msSettings = new OfficeConversionSettings("microsoft", "en", "", false);

            // 1. Explicit LibreOffice engine routes to LibreOffice
            resolver.ExecuteConversion(request, libreSettings, null, CancellationToken.None);
            Assert.Equal(0, msFake.ConvertedCount);
            Assert.Equal(1, loFake.ConvertedCount);

            // 2. Explicit Microsoft engine routes to Microsoft
            resolver.ExecuteConversion(request, msSettings, null, CancellationToken.None);
            Assert.Equal(1, msFake.ConvertedCount);
            Assert.Equal(1, loFake.ConvertedCount);

            // 3. Auto engine when Microsoft not ready routes directly to LibreOffice
            msFake.IsReadyResult = false;
            resolver.ExecuteConversion(request, autoSettings, null, CancellationToken.None);
            Assert.Equal(1, msFake.ConvertedCount);
            Assert.Equal(2, loFake.ConvertedCount);

            // 4. Auto engine when Microsoft throws recoverable failure falls back to LibreOffice
            msFake.IsReadyResult = true;
            msFake.ExceptionToThrow = new InvalidOperationException("COM server crashed");
            resolver.ExecuteConversion(request, autoSettings, null, CancellationToken.None);
            Assert.Equal(3, loFake.ConvertedCount);

            // 5. Auto engine when Microsoft throws non-recoverable error does not fall back
            msFake.ExceptionToThrow = new ArgumentException("Bad parameter");
            bool caughtNonRecoverable = false;
            try
            {
                resolver.ExecuteConversion(request, autoSettings, null, CancellationToken.None);
            }
            catch (ArgumentException)
            {
                caughtNonRecoverable = true;
            }
            Assert.True(caughtNonRecoverable, "Non-recoverable exception should bubble up.");
            Assert.Equal(3, loFake.ConvertedCount);

            // 6. Injected LibreOffice strategy capability is honored during fallback
            var customLo = new FakeOfficeStrategy("libreoffice", canConvert: false, isReady: true);
            var customResolver = new OfficeConversionStrategyResolver(msFake, customLo);
            msFake.ExceptionToThrow = new InvalidOperationException("COM server crashed");
            bool caughtFallbackBypass = false;
            try
            {
                customResolver.ExecuteConversion(request, autoSettings, null, CancellationToken.None);
            }
            catch (InvalidOperationException ex) when (ex.Message == "COM server crashed")
            {
                caughtFallbackBypass = true;
            }
            Assert.True(caughtFallbackBypass, "When custom LibreOffice strategy cannot convert appType, Microsoft failure must bubble up.");
        });

        runner.Run("Office engine lock serializes concurrent callers and emits waiting message", () =>
        {
            string testMutex = $"Local\\ClickraTestLock_{Guid.NewGuid():N}";
            var req1 = new OfficeConversionRequest(PowerPointApp, "a.pptx", "a.pdf", 0, 2);
            var req2 = new OfficeConversionRequest(PowerPointApp, "b.pptx", "b.pdf", 1, 2);
            var messages = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using var firstAcquired = new ManualResetEventSlim(false);
            using var allowRelease = new ManualResetEventSlim(false);
            using var secondAcquired = new ManualResetEventSlim(false);

            var t1 = Task.Run(() =>
            {
                using (OfficeEngineLock.AcquireForRequest(testMutex, PowerPointApp, req1, "zh-TW", null, CancellationToken.None))
                {
                    firstAcquired.Set();
                    allowRelease.Wait();
                }
            });

            Assert.True(firstAcquired.Wait(5000), "First caller must acquire lock promptly.");

            var t2 = Task.Run(() =>
            {
                using (OfficeEngineLock.AcquireForRequest(
                    testMutex,
                    PowerPointApp,
                    req2,
                    "zh-TW",
                    (_, _, msg) => messages.Enqueue(msg),
                    CancellationToken.None))
                {
                    secondAcquired.Set();
                }
            });

            // Wait briefly to ensure t2 enters the wait state while t1 holds the lock
            Assert.False(secondAcquired.Wait(150), "Second caller must block while first caller holds lock.");
            allowRelease.Set();

            Task.WaitAll(t1, t2);
            Assert.True(secondAcquired.IsSet, "Second caller must acquire lock after release.");
            Assert.True(messages.Any(m => m.Contains("等 PowerPoint 空出來", StringComparison.Ordinal)),
                $"Expected waiting message, got: [{string.Join(", ", messages)}]");
        });

        runner.Run("Office engine lock honors cancellation while waiting", () =>
        {
            string testMutex = $"Local\\ClickraTestLockCancel_{Guid.NewGuid():N}";
            using var firstAcquired = new ManualResetEventSlim(false);
            using var allowRelease = new ManualResetEventSlim(false);
            using var cts = new CancellationTokenSource();

            var t1 = Task.Run(() =>
            {
                using (OfficeEngineLock.Acquire(testMutex))
                {
                    firstAcquired.Set();
                    allowRelease.Wait();
                }
            });

            Assert.True(firstAcquired.Wait(5000), "First caller must acquire lock.");

            bool canceled = false;
            var t2 = Task.Run(() =>
            {
                try
                {
                    using (OfficeEngineLock.Acquire(testMutex, null, cts.Token))
                    {
                        // Lock should not be acquired after cancellation
                    }
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
            });

            Thread.Sleep(80);
            cts.Cancel();
            t2.Wait(5000);
            allowRelease.Set();
            t1.Wait(5000);

            Assert.True(canceled, "Waiting caller must throw OperationCanceledException when canceled.");
            Assert.True(!string.Equals(OfficeEngineLock.PowerPointMutexName, OfficeEngineLock.LibreOfficeMutexName, StringComparison.Ordinal),
                "PowerPoint and LibreOffice must use distinct named mutexes.");
        });

        runner.Run("PowerPoint conversion script guards DisplayAlerts and Quit behind ownership", () =>
        {
            string localFixtureRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Clickra",
                "TestFixtures");
            string script = PowerShellHelper.BuildPowerPointConversionScript(
                Path.Combine(localFixtureRoot, "input.pptx"),
                Path.Combine(localFixtureRoot, "output.pdf"));

            Assert.True(script.Contains("$hadPowerPoint", StringComparison.Ordinal),
                "Script must check for existing POWERPNT processes before COM creation.");
            Assert.True(script.Contains("$ppt.Presentations.Count -eq 0", StringComparison.Ordinal),
                "Script must verify no presentations are open when determining ownership.");
            Assert.True(script.Contains("[int]$ppt.Visible -eq 0", StringComparison.Ordinal),
                "Script must verify the PowerPoint window is invisible when determining ownership.");

            static string ExtractIfBlock(string source, string header, int searchFrom)
            {
                int headerIdx = source.IndexOf(header, searchFrom, StringComparison.Ordinal);
                Assert.True(headerIdx >= 0, $"Expected '{header}' in script.");
                int braceStart = source.IndexOf("{{", headerIdx, StringComparison.Ordinal);
                if (braceStart < 0 || braceStart > source.IndexOf('{', headerIdx))
                {
                    braceStart = source.IndexOf('{', headerIdx);
                }
                Assert.True(braceStart >= 0, $"Expected opening brace for '{header}'.");
                int depth = 0;
                for (int i = braceStart; i < source.Length; i++)
                {
                    if (source[i] == '{') depth++;
                    else if (source[i] == '}')
                    {
                        depth--;
                        if (depth == 0)
                        {
                            return source.Substring(braceStart, i - braceStart + 1);
                        }
                    }
                }
                throw new InvalidOperationException($"Unclosed block for '{header}'.");
            }

            int innerTryIndex = script.IndexOf("Write-Host 'OWNED:0'", StringComparison.Ordinal);
            int openIndex = script.IndexOf("$ppt.Presentations.Open(", StringComparison.Ordinal);
            string ownedSetupBlock = ExtractIfBlock(script, "if ($owned)", innerTryIndex);
            Assert.True(ownedSetupBlock.Contains("$ppt.DisplayAlerts = 1", StringComparison.Ordinal),
                "DisplayAlerts = 1 must be inside the if ($owned) setup block.");

            int finallyIndex = script.IndexOf("} finally {", StringComparison.Ordinal);
            string ownedCleanupBlock = ExtractIfBlock(script, "if ($owned)", finallyIndex);
            int quitIndex = script.IndexOf("$ppt.Quit()", StringComparison.Ordinal);
            int lastQuitIndex = script.LastIndexOf("$ppt.Quit()", StringComparison.Ordinal);
            Assert.True(quitIndex >= 0 && quitIndex == lastQuitIndex,
                "Quit() must appear only once in the script.");
            Assert.True(ownedCleanupBlock.Contains("$ppt.Quit()", StringComparison.Ordinal),
                "Quit() must be inside the if ($owned) cleanup block.");
            Assert.True(ownedCleanupBlock.Contains("$ppt.DisplayAlerts = 2", StringComparison.Ordinal),
                "DisplayAlerts = 2 restore must be inside the if ($owned) cleanup block.");

            string notOwnedCopyBlock = ExtractIfBlock(script, "if (-not $owned)", 0);
            int fileCopyIndex = script.IndexOf("[System.IO.File]::Copy(", StringComparison.Ordinal);
            Assert.True(notOwnedCopyBlock.Contains("[System.IO.File]::Copy(", StringComparison.Ordinal) && fileCopyIndex < openIndex,
                "Non-owned PowerPoint conversions must always copy the input to a temp file inside if (-not $owned) before opening.");
            Assert.False(script.Contains("FullName", StringComparison.Ordinal),
                "Non-owned PowerPoint conversions must not rely on FullName comparison (OneDrive/SharePoint URLs differ from local paths).");
        });

        runner.Run("Office script ownership tracker requires OWNED:1 and numeric PID", () =>
        {
            var ownedWithPid = new PowerShellHelper.OfficeProcessOwnershipTracker();
            ownedWithPid.ObserveLine("PROGRESS:20");
            ownedWithPid.ObserveLine("OWNED:1");
            ownedWithPid.ObserveLine("PID:4321");
            Assert.Equal(4321, ownedWithPid.GetTimeoutTerminationPid() ?? -1);

            var notOwnedWithPid = new PowerShellHelper.OfficeProcessOwnershipTracker();
            notOwnedWithPid.ObserveLine("OWNED:0");
            notOwnedWithPid.ObserveLine("PID:4321");
            Assert.True(notOwnedWithPid.GetTimeoutTerminationPid() is null,
                "OWNED:0 must never allow timeout termination even if a PID is present.");

            var notOwnedNoPid = new PowerShellHelper.OfficeProcessOwnershipTracker();
            notOwnedNoPid.ObserveLine("OWNED:0");
            Assert.True(notOwnedNoPid.GetTimeoutTerminationPid() is null,
                "OWNED:0 without PID must not terminate any process.");

            var ownedNoPid = new PowerShellHelper.OfficeProcessOwnershipTracker();
            ownedNoPid.ObserveLine("OWNED:1");
            Assert.True(ownedNoPid.GetTimeoutTerminationPid() is null,
                "OWNED:1 without PID must not terminate any process.");

            var ownedInvalidPid = new PowerShellHelper.OfficeProcessOwnershipTracker();
            ownedInvalidPid.ObserveLine("OWNED:1");
            ownedInvalidPid.ObserveLine("PID:not-a-number");
            Assert.True(ownedInvalidPid.GetTimeoutTerminationPid() is null,
                "Non-numeric PID must not terminate any process.");

            var pidWithoutOwned = new PowerShellHelper.OfficeProcessOwnershipTracker();
            pidWithoutOwned.ObserveLine("PID:4321");
            Assert.True(pidWithoutOwned.GetTimeoutTerminationPid() is null,
                "PID without OWNED:1 must not terminate any process.");
        });

        runner.Run("Office process diff returns PID only when exactly one new process appears", () =>
        {
            Assert.True(
                PowerShellHelper.FindSingleSpawnedProcessId(new[] { 100, 200 }, new[] { 100, 200 }) is null,
                "0 new processes must return null.");
            Assert.Equal(
                300,
                PowerShellHelper.FindSingleSpawnedProcessId(new[] { 100, 200 }, new[] { 100, 200, 300 }) ?? -1);
            Assert.True(
                PowerShellHelper.FindSingleSpawnedProcessId(new[] { 100 }, new[] { 100, 200, 300 }) is null,
                "2 new processes must be treated as ambiguous and return null.");
        });
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S1172", Justification = "Test fake implementation of IOfficeConversionStrategy interface.")]
    private sealed class FakeOfficeStrategy : IOfficeConversionStrategy
    {
        public FakeOfficeStrategy(string engineName, bool canConvert = true, bool isReady = true)
        {
            EngineName = engineName;
            CanConvertResult = canConvert;
            IsReadyResult = isReady;
        }

        public string EngineName { get; }
        public bool CanConvertResult { get; set; }
        public bool IsReadyResult { get; set; }
        public int ConvertedCount { get; private set; }
        public Exception? ExceptionToThrow { get; set; }

        public bool CanConvert(string appType)
        {
            _ = appType;
            return CanConvertResult;
        }

        public bool IsReady(string appType, OfficeConversionSettings settings)
        {
            _ = appType;
            _ = settings;
            return IsReadyResult;
        }

        public void ConvertToPdf(
            OfficeConversionRequest request,
            OfficeConversionSettings settings,
            Action<int, int, string>? onProgress,
            CancellationToken cancellationToken)
        {
            _ = request;
            _ = settings;
            _ = onProgress;
            _ = cancellationToken;
            if (ExceptionToThrow is not null)
                throw ExceptionToThrow;
            ConvertedCount++;
        }
    }
}
