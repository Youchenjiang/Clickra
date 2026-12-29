using System.Collections.Concurrent;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private static readonly string[] AllOfficeApps = ["Word", "Excel", PowerPointApp];

    public static void RegisterOfficeEngineStateTests(TestRunner runner)
    {
        runner.Run("Office engine state: without any engine every Office action says which one is missing", TestOfficeActionsWithoutAnyEngine);
        runner.Run("Office engine state: an engine that is not the selected one does not count", TestOfficeActionsWithTheWrongEngine);
        runner.Run("Office engine state: the settings summary follows the engines on the computer", () =>
            WithRestoredOfficeSettings(TestOfficeReadinessSummary));
        runner.Run("Office engine state: a busy engine is reported as waiting and can be cancelled", TestBusyOfficeEngine);
    }

    private static void TestOfficeActionsWithoutAnyEngine()
    {
        var nothing = new FakeOfficeEngineSource(libreOffice: false);
        AssertOfficeActionsFail(nothing, ClickraSettings.DefaultOfficeEngineAuto, "setting_engine_none_available");
        AssertOfficeActionsFail(nothing, ClickraSettings.OfficeEngineMicrosoft, "error_microsoftoffice_not_ready");
        AssertOfficeActionsFail(nothing, ClickraSettings.OfficeEngineLibreOffice, "error_libreoffice_not_ready");
    }

    private static void TestOfficeActionsWithTheWrongEngine()
    {
        AssertOfficeActionsFail(
            new FakeOfficeEngineSource(libreOffice: true), ClickraSettings.OfficeEngineMicrosoft, "error_microsoftoffice_not_ready");
        AssertOfficeActionsFail(
            new FakeOfficeEngineSource(libreOffice: false, AllOfficeApps), ClickraSettings.OfficeEngineLibreOffice, "error_libreoffice_not_ready");
    }

    private static void AssertOfficeActionsFail(IOfficeEngineSource engines, string engine, string expectedErrorKey)
    {
        var settings = new FakeConversionSettings { Language = OfficeTestLanguage, OfficeEngineValue = engine };
        (OfficeToPdfUseCaseBase UseCase, string FileName)[] actions =
        [
            (new WordToPdfUseCase(settings, engines), "report.docx"),
            (new ExcelToPdfUseCase(settings, engines), "budget.xlsx"),
            (new PptToPdfUseCase(settings, engines), "slides.pptx"),
        ];

        RunWithTempDirectory(tempDir =>
        {
            foreach ((OfficeToPdfUseCaseBase useCase, string fileName) in actions)
            {
                ConversionPlan plan = PlanOfficeFile(useCase, tempDir, fileName);
                ConversionResult result = useCase.ExecuteAsync(plan, WithoutPrompts(), null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Failed, $"{useCase.Command} with '{engine}': expected Failed, got {result.Status}.");
                Assert.Equal(Localization.T(expectedErrorKey, OfficeTestLanguage), result.Error ?? "");
                Assert.False(File.Exists(plan.Outputs[0]), $"{useCase.Command} must not leave a PDF behind.");
            }
        });
    }

    private static void TestOfficeReadinessSummary()
    {
        ClickraStorage.SaveSetting(ClickraSettings.LibreOfficeRemovalPendingRestart, ClickraSettings.ValueFalse);
        ClickraStorage.SaveSetting(ClickraSettings.OfficeEngine, ClickraSettings.DefaultOfficeEngineAuto);

        AssertOfficeReadiness(
            new OfficeReadinessState(false, false, false, ClickraSettings.DefaultOfficeEngineAuto),
            new FakeOfficeEngineSource(libreOffice: false));
        AssertOfficeReadiness(
            new OfficeReadinessState(false, true, true, ClickraSettings.OfficeEngineLibreOffice),
            new FakeOfficeEngineSource(libreOffice: true));
        AssertOfficeReadiness(
            new OfficeReadinessState(true, true, true, ClickraSettings.OfficeEngineMicrosoft),
            new FakeOfficeEngineSource(libreOffice: true, AllOfficeApps));

        ClickraStorage.SaveSetting(ClickraSettings.OfficeEngine, ClickraSettings.OfficeEngineLibreOffice);
        AssertOfficeReadiness(
            new OfficeReadinessState(true, false, false, ClickraSettings.OfficeEngineLibreOffice),
            new FakeOfficeEngineSource(libreOffice: false, AllOfficeApps));
    }

    private static void AssertOfficeReadiness(OfficeReadinessState expected, IOfficeEngineSource engines)
    {
        OfficeReadinessState actual = LibreOfficeSettingsController.GetOfficeReadiness(engines);
        Assert.True(actual == expected, $"Expected {expected}, got {actual}.");
    }

    /// <summary>
    /// Holds the real lock that a running conversion holds, then runs a second conversion into it. PowerPoint can
    /// only be asked for on Windows; elsewhere the same path runs with LibreOffice.
    /// </summary>
    private static void TestBusyOfficeEngine()
    {
        bool isWindows = OperatingSystem.IsWindows();
        string engineName = isWindows ? PowerPointApp : "LibreOffice";
        string mutexName = isWindows ? OfficeEngineLock.PowerPointMutexName : OfficeEngineLock.LibreOfficeMutexName;
        var settings = new FakeConversionSettings
        {
            Language = OfficeTestLanguage,
            OfficeEngineValue = isWindows ? ClickraSettings.OfficeEngineMicrosoft : ClickraSettings.OfficeEngineLibreOffice,
        };
        var useCase = new PptToPdfUseCase(settings, new FakeOfficeEngineSource(!isWindows, AllOfficeApps));

        RunWithTempDirectory(tempDir =>
        {
            ConversionPlan plan = PlanOfficeFile(useCase, tempDir, "slides.pptx");
            using var held = new ManualResetEventSlim(false);
            using var release = new ManualResetEventSlim(false);
            Task holder = Task.Run(() =>
            {
                using (OfficeEngineLock.Acquire(mutexName))
                {
                    held.Set();
                    release.Wait();
                }
            });

            try
            {
                Assert.True(held.Wait(TimeSpan.FromSeconds(10)), "The test must hold the engine first.");
                using var cancellation = new CancellationTokenSource();
                using var giveUp = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                using CancellationTokenRegistration stop = giveUp.Token.Register(cancellation.Cancel);
                var reports = new ConcurrentQueue<ConversionProgress>();
                var progress = new InlineProgress(report =>
                {
                    reports.Enqueue(report);
                    if (report.IsWaitingForEngine) cancellation.Cancel();
                });

                ConversionResult result = useCase
                    .ExecuteAsync(plan, WithoutPrompts(), progress, null, cancellation.Token)
                    .GetAwaiter()
                    .GetResult();

                Assert.True(reports.Any(report => report.IsWaitingForEngine), "A busy engine must be reported as waiting.");
                ConversionProgress waiting = reports.First(report => report.IsWaitingForEngine);
                Assert.Equal(engineName, waiting.WaitingEngineName ?? "");
                Assert.Equal(
                    Localization.Format("status_office_waiting_engine", OfficeTestLanguage, ("engine", engineName)),
                    waiting.Message);
                Assert.True(result.Status == ConversionResultStatus.Canceled, $"Expected Canceled, got {result.Status}: {result.Error}");
                Assert.False(File.Exists(plan.Outputs[0]), "A cancelled wait must not leave a PDF behind.");
            }
            finally
            {
                release.Set();
                holder.Wait();
            }
        });
    }

    private static ConversionPlan PlanOfficeFile(OfficeToPdfUseCaseBase useCase, string directory, string fileName)
    {
        string input = Path.Combine(directory, fileName);
        File.WriteAllText(input, "fixture");
        return useCase.Plan(new ConversionRequest(useCase.Command, [input], TrackTaskLifecycle: false));
    }

    private static DelegateConversionInteraction WithoutPrompts() => new(
        (_, _, _, _) => Task.FromResult<string?>(null),
        (_, _, _) => Task.FromResult<string?>(null),
        (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));

    /// <summary>Reports on the calling thread, so that a test sees each report before the conversion goes on.</summary>
    private sealed class InlineProgress(Action<ConversionProgress> report) : IProgress<ConversionProgress>
    {
        public void Report(ConversionProgress value) => report(value);
    }
}
