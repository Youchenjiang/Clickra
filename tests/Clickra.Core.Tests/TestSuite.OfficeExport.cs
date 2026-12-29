using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string OfficeSaveAsMember = "Presentation.SaveAs";
    private const string OfficeWordExportMember = "Document.ExportAsFixedFormat";
    private const string OfficeOpenDocumentMember = "Documents.Open";
    private const string OfficeWordFile = "report.docx";
    private const string ExcelApp = "Excel";
    private const string OfficeQuitWord = "Word.Quit()";
    private const string OfficeQuitPowerPoint = "PowerPoint.Quit()";
    private const int OfficeUsersProcessId = 100;
    private static readonly TimeSpan OfficeShortTime = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan OfficeLongTime = TimeSpan.FromSeconds(30);

    public static void RegisterOfficeExportTests(TestRunner runner)
    {
        runner.Run("Office export controls Word step by step", TestWordExportSteps);
        runner.Run("Office export controls Excel step by step", TestExcelExportSteps);
        runner.Run("Office export closes the PowerPoint that Clickra started", TestOwnPowerPointExportSteps);
        runner.Run("Office export leaves the user's PowerPoint alone", TestSharedPowerPointExport);
        runner.Run("Office export keeps PowerPoint open when the user starts using it", TestPowerPointTakenOverByUser);
        runner.Run("Office export reports progress for each step", TestOfficeExportProgress);
        runner.Run("Office export closes the document and program after a failure", TestOfficeExportFailure);
        runner.Run("Office export keeps the PDF when closing fails and ends the leftover process", TestOfficeQuitFailure);
        runner.Run("Office export reports a program that produced no PDF", TestOfficeExportWithoutOutput);
        runner.Run("Office cancellation ends the process and removes the unfinished PDF", TestOfficeExportCancellation);
        runner.Run("Office timeout ends only the process that Clickra started", TestOfficeExportTimeout);
        runner.Run("Office timeout in the user's PowerPoint never writes the PDF later", TestSharedPowerPointTimeout);
        runner.Run("Office cancellation before the program is up closes it once it is", TestOfficeCancellationWhileStarting);
        runner.Run("Office process ownership allows ending only a process known to be Clickra's", TestOfficeProcessOwnership);
        runner.Run("Office process lookup lists and never ends a program that Clickra did not start", TestOfficeProcessLookup);
        runner.Run("Office process ending checks the program and its start time first", TestOfficeProcessTermination);
        runner.Run("Office failures map to user messages and keep the original error", TestOfficeFailureMessages);
        runner.Run("Office export works through a real COM pointer", TestOfficeExportThroughCom);
        runner.Run("Office engine choice falls back only when it may", TestOfficeEngineFallback);
        runner.Run("Office engine choice reports when no engine can be used", TestOfficeEngineUnavailable);
    }

    private static OfficeExportRunner CreateOfficeRunner(FakeOffice office, TimeSpan? timeout = null, TimeSpan? stopGrace = null) =>
        new(office, office.Start, timeout ?? OfficeLongTime, stopGrace ?? OfficeLongTime);

    private static OfficeConversionRequest CreateOfficeRequest(string directory, string appType, string fileName)
    {
        string input = Path.Combine(directory, fileName);
        File.WriteAllText(input, "source");
        return new OfficeConversionRequest(appType, input, Path.Combine(directory, "輸出 檔案.pdf"), 0, 1);
    }

    private static void RunOfficeExport(FakeOffice office, OfficeConversionRequest request, CancellationToken cancellationToken = default) =>
        CreateOfficeRunner(office).Run(request, OfficeTestLanguage, null, cancellationToken);

    private static void AssertOfficeCalls(FakeOffice office, params string[] expected) =>
        Assert.Equal(string.Join(Environment.NewLine, expected), string.Join(Environment.NewLine, office.GetCalls()));

    private static void AssertOfficeExported(FakeOffice office, OfficeConversionRequest request)
    {
        Assert.Equal(FakeOffice.ExportedText, File.ReadAllText(request.OutputPdfPath));
        Assert.Equal(0, office.OpenObjects);
        Assert.Equal(0, office.TerminatedIds.Count);
        if (OperatingSystem.IsWindows())
            Assert.True(office.Apartment == ApartmentState.STA, "Office must be controlled from a single-threaded apartment.");
    }

    private static void TestWordExportSteps() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", "報告 一.docx");

        RunOfficeExport(office, request);

        AssertOfficeCalls(
            office,
            "Start Word.Application",
            "Word.Visible = False",
            "Word.DisplayAlerts = 0",
            "Documents.Open(報告 一.docx, False, True, missing, -)",
            "Document.ExportAsFixedFormat(輸出 檔案.pdf, 17)",
            "Document.Close(False)",
            OfficeQuitWord);
        AssertOfficeExported(office, request);
    });

    private static void TestExcelExportSteps() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        OfficeConversionRequest request = CreateOfficeRequest(directory, ExcelApp, "預算 '26.xlsx");

        RunOfficeExport(office, request);

        AssertOfficeCalls(
            office,
            "Start Excel.Application",
            "Excel.Visible = False",
            "Excel.DisplayAlerts = False",
            "Workbooks.Open(預算 '26.xlsx, missing, True, missing, -)",
            "Workbook.ExportAsFixedFormat(0, 輸出 檔案.pdf)",
            "Workbook.Close(False)",
            "Excel.Quit()");
        AssertOfficeExported(office, request);
    });

    private static void TestOwnPowerPointExportSteps() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        OfficeConversionRequest request = CreateOfficeRequest(directory, PowerPointApp, "簡報.pptx");

        RunOfficeExport(office, request);

        AssertOfficeCalls(
            office,
            "Start PowerPoint.Application",
            "PowerPoint.DisplayAlerts = 1",
            "Presentations.Open(簡報.pptx, True, False, False)",
            "Presentation.SaveAs(輸出 檔案.pdf, 32)",
            "Presentation.Close()",
            OfficeQuitPowerPoint);
        AssertOfficeExported(office, request);
    });

    private static void TestSharedPowerPointExport()
    {
        // Any one of the three signs means that the user is working in PowerPoint.
        AssertPowerPointIsLeftAlone(office => office.AddRunningProcess(OfficeUsersProcessId));
        AssertPowerPointIsLeftAlone(office => office.Numbers["Presentations.Count"] = 1);
        AssertPowerPointIsLeftAlone(office => office.Numbers["PowerPoint.Visible"] = -1);
    }

    private static void AssertPowerPointIsLeftAlone(Action<FakeOffice> arrange) => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        arrange(office);
        OfficeConversionRequest request = CreateOfficeRequest(directory, PowerPointApp, "簡報.pptx");
        string openedPath = "";
        string savedPath = "";
        office.Handlers["Presentations.Open"] = arguments =>
        {
            openedPath = (string)arguments[0];
            Assert.Equal("source", File.ReadAllText(openedPath));
        };
        office.Handlers[OfficeSaveAsMember] = arguments =>
        {
            savedPath = (string)arguments[0];
            FakeOffice.WriteExport(arguments);
        };

        RunOfficeExport(office, request);

        Assert.True(openedPath != request.FullPath, "The user may have this file open, so a copy must be used.");
        Assert.False(File.Exists(openedPath) || File.Exists(savedPath), "Temporary copies must be removed.");
        Assert.False(
            office.GetCalls().Any(call => call == OfficeQuitPowerPoint || call.Contains("DisplayAlerts", StringComparison.Ordinal)),
            "Clickra must not close the user's PowerPoint or change its settings.");
        AssertOfficeExported(office, request);
    });

    private static void TestPowerPointTakenOverByUser() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        office.Handlers[OfficeSaveAsMember] = arguments =>
        {
            office.Numbers["PowerPoint.Visible"] = -1;
            FakeOffice.WriteExport(arguments);
        };
        OfficeConversionRequest request = CreateOfficeRequest(directory, PowerPointApp, "slides.pptx");

        RunOfficeExport(office, request);

        Assert.Equal("PowerPoint.DisplayAlerts = 2", office.GetCalls()[^1]);
        Assert.False(office.GetCalls().Contains(OfficeQuitPowerPoint), "PowerPoint belongs to the user once they opened it.");
        AssertOfficeExported(office, request);
    });

    private static void TestOfficeExportProgress() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", "second.docx") with { FileIndex = 1, TotalFiles = 3 };
        var reports = new List<string>();

        CreateOfficeRunner(office).Run(
            request,
            OfficeTestLanguage,
            (current, total, message) => reports.Add($"{current}/{total} {message}"),
            CancellationToken.None);

        string[] expected =
        {
            "120/300 " + Localization.Format("status_office_starting", OfficeTestLanguage, ("app", "Word"), ("current", 2), ("total", 3)),
            "150/300 " + Localization.Format("core_progress_reading_file", OfficeTestLanguage, ("name", "second.docx")),
            "180/300 " + Localization.T("status_office_exporting", OfficeTestLanguage),
            "200/300 " + Localization.Format("status_office_completed", OfficeTestLanguage, ("name", "second.docx"))
        };
        Assert.Equal(string.Join("|", expected), string.Join("|", reports));
    });

    private static void TestOfficeExportFailure()
    {
        foreach ((string appType, string member, string closed, string quit) in new[]
        {
            ("Word", OfficeWordExportMember, "Document.Close(False)", OfficeQuitWord),
            (ExcelApp, "Workbook.ExportAsFixedFormat", "Workbook.Close(False)", "Excel.Quit()"),
            (PowerPointApp, OfficeSaveAsMember, "Presentation.Close()", OfficeQuitPowerPoint)
        })
        {
            RunWithTempDirectory(directory =>
            {
                var office = new FakeOffice();
                office.Handlers[member] = arguments =>
                {
                    FakeOffice.WriteExport(arguments);
                    throw new ComCallException(member, unchecked((int)0x80004005), "The disk is full.");
                };
                OfficeConversionRequest request = CreateOfficeRequest(directory, appType, "file.bin");

                InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => RunOfficeExport(office, request));

                Assert.True(failure.Message.Contains("The disk is full.", StringComparison.Ordinal), failure.Message);
                Assert.True(failure.InnerException is ComCallException, "The original error must stay available for the log.");
                Assert.Equal($"{closed}|{quit}", string.Join("|", office.GetCalls().TakeLast(2)));
                Assert.Equal(0, office.OpenObjects);
                Assert.False(File.Exists(request.OutputPdfPath), "A failed export must not leave part of a PDF.");
            });
        }

        RunWithTempDirectory(directory =>
        {
            var office = new FakeOffice();
            office.Handlers[OfficeOpenDocumentMember] = _ => throw new ComCallException(OfficeOpenDocumentMember, unchecked((int)0x800A1401), "Damaged.");
            OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", "broken.docx");
            File.WriteAllText(request.OutputPdfPath, "earlier");

            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => RunOfficeExport(office, request));

            Assert.Equal(Localization.Format("error_office_file_unreadable", OfficeTestLanguage, ("app", "Word")), failure.Message);
            Assert.Equal(OfficeQuitWord, office.GetCalls()[^1]);
            Assert.Equal("earlier", File.ReadAllText(request.OutputPdfPath));
        });
    }

    private static void TestOfficeQuitFailure() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        office.Handlers["Document.Close"] = _ => throw new ComCallException("Document.Close", -1);
        office.Handlers["Word.Quit"] = _ => throw new ComCallException("Word.Quit", -1);
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", OfficeWordFile);

        RunOfficeExport(office, request);

        Assert.Equal(FakeOffice.ExportedText, File.ReadAllText(request.OutputPdfPath));
        Assert.Equal(FakeOffice.OwnProcessId, office.TerminatedIds.Single());
    });

    private static void TestOfficeExportWithoutOutput() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        office.Handlers[OfficeWordExportMember] = _ => { };
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", OfficeWordFile);

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => RunOfficeExport(office, request));
        Assert.Equal(Localization.Format("error_office_output_missing", OfficeTestLanguage, ("app", "Word")), failure.Message);

        Assert.Throws<NotSupportedException>(() => RunOfficeExport(office, request with { AppType = "Access" }));
    });

    /// <summary>Makes the export hang inside Office until its process is ended.</summary>
    private static ManualResetEventSlim HangOfficeExport(FakeOffice office, string member)
    {
        var exporting = new ManualResetEventSlim(false);
        var ended = new ManualResetEventSlim(false);
        office.OnTerminate = ended.Set;
        office.Handlers[member] = arguments =>
        {
            FakeOffice.WriteExport(arguments);
            exporting.Set();
            ended.Wait(OfficeLongTime);
            throw new ComCallException(member, unchecked((int)0x800706BE));
        };
        return exporting;
    }

    private static void TestOfficeExportCancellation() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        ManualResetEventSlim exporting = HangOfficeExport(office, OfficeWordExportMember);
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", OfficeWordFile);
        using var cancellation = new CancellationTokenSource();
        Task cancel = Task.Run(() =>
        {
            exporting.Wait(OfficeLongTime);
            cancellation.Cancel();
        });

        Assert.Throws<OperationCanceledException>(() => RunOfficeExport(office, request, cancellation.Token));

        cancel.Wait(OfficeLongTime);
        Assert.Equal(FakeOffice.OwnProcessId, office.TerminatedIds.Single());
        Assert.False(File.Exists(request.OutputPdfPath), "A cancelled export must not leave part of a PDF.");
        Assert.Equal(0, office.OpenObjects);

        var notStarted = new FakeOffice();
        Assert.Throws<OperationCanceledException>(() => RunOfficeExport(notStarted, request, cancellation.Token));
        Assert.Equal(0, notStarted.GetCalls().Count);
    });

    private static void TestOfficeExportTimeout() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        HangOfficeExport(office, OfficeWordExportMember);
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", OfficeWordFile);

        TimeoutException timeout = Assert.Throws<TimeoutException>(() =>
            CreateOfficeRunner(office, timeout: OfficeShortTime).Run(request, OfficeTestLanguage, null, CancellationToken.None));

        Assert.Equal(Localization.Format("error_office_timeout", OfficeTestLanguage, ("app", "Word")), timeout.Message);
        Assert.Equal(FakeOffice.OwnProcessId, office.TerminatedIds.Single());
        Assert.False(File.Exists(request.OutputPdfPath), "An export that timed out must not leave part of a PDF.");

        // Two new processes: one may be the user's, so neither is ended.
        var ambiguous = new FakeOffice();
        ambiguous.ProcessesOnStart.Add(OfficeUsersProcessId);
        using var release = new ManualResetEventSlim(false);
        ambiguous.Handlers[OfficeWordExportMember] = _ => release.Wait(OfficeLongTime);
        Assert.Throws<TimeoutException>(() =>
            CreateOfficeRunner(ambiguous, OfficeShortTime, OfficeShortTime).Run(request, OfficeTestLanguage, null, CancellationToken.None));
        Assert.Equal(0, ambiguous.TerminatedIds.Count);
        release.Set();
        WaitForOffice(ambiguous);
        Assert.Equal(OfficeQuitWord, ambiguous.GetCalls()[^1]);
    });

    private static void TestSharedPowerPointTimeout() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        office.AddRunningProcess(OfficeUsersProcessId);
        using var release = new ManualResetEventSlim(false);
        office.Handlers[OfficeSaveAsMember] = arguments =>
        {
            release.Wait(OfficeLongTime);
            FakeOffice.WriteExport(arguments);
        };
        OfficeConversionRequest request = CreateOfficeRequest(directory, PowerPointApp, "slides.pptx");

        Assert.Throws<TimeoutException>(() =>
            CreateOfficeRunner(office, OfficeShortTime, OfficeShortTime).Run(request, OfficeTestLanguage, null, CancellationToken.None));
        release.Set();
        WaitForOffice(office);

        Assert.Equal(0, office.TerminatedIds.Count);
        Assert.Equal("Presentation.Close()", office.GetCalls()[^1]);
        Assert.False(File.Exists(request.OutputPdfPath), "An export that was given up must not write its PDF later.");
    });

    private static void TestOfficeCancellationWhileStarting() => RunWithTempDirectory(directory =>
    {
        var office = new FakeOffice();
        using var starting = new ManualResetEventSlim(false);
        using var cancellation = new CancellationTokenSource();
        office.Handlers["Word.Application"] = _ =>
        {
            starting.Set();
            cancellation.Token.WaitHandle.WaitOne(OfficeLongTime);
            Thread.Sleep(OfficeShortTime);
        };
        Task cancel = Task.Run(() =>
        {
            starting.Wait(OfficeLongTime);
            cancellation.Cancel();
        });

        Assert.Throws<OperationCanceledException>(() =>
            RunOfficeExport(office, CreateOfficeRequest(directory, "Word", OfficeWordFile), cancellation.Token));

        cancel.Wait(OfficeLongTime);
        Assert.False(office.GetCalls().Any(call => call.StartsWith(OfficeOpenDocumentMember, StringComparison.Ordinal)), "No file may be opened after cancelling.");
        Assert.Equal(OfficeQuitWord, office.GetCalls()[^1]);
    });

    private static void WaitForOffice(FakeOffice office) =>
        Assert.True(SpinWait.SpinUntil(() => office.OpenObjects == 0, OfficeLongTime), "The export thread must finish on its own.");

    private static void TestOfficeProcessOwnership()
    {
        var ownership = new OfficeProcessOwnership();
        Assert.True(ownership.IsOwned is null && ownership.TerminableProcessId is null, "Nothing may be ended before the owner is known.");
        ownership.MarkOwned(null);
        Assert.True(ownership.IsOwned == true && ownership.TerminableProcessId is null, "Without a process number nothing may be ended.");
        ownership.MarkOwned(FakeOffice.OwnProcessId);
        Assert.Equal(FakeOffice.OwnProcessId, ownership.TerminableProcessId ?? -1);
        ownership.MarkShared();
        Assert.True(ownership.IsOwned == false && ownership.TerminableProcessId is null, "The user's program must never be ended.");

        Assert.True(OfficeProcessOwnership.FindSingleSpawnedProcessId(new[] { 100, 200 }, new[] { 100, 200 }) is null,
            "0 new processes must return null.");
        Assert.Equal(300, OfficeProcessOwnership.FindSingleSpawnedProcessId(new[] { 100, 200 }, new[] { 100, 200, 300 }) ?? -1);
        Assert.True(OfficeProcessOwnership.FindSingleSpawnedProcessId(new[] { 100 }, new[] { 100, 200, 300 }) is null,
            "2 new processes must be treated as ambiguous and return null.");
    }

    private static void TestOfficeProcessLookup()
    {
        Assert.Equal("WINWORD EXCEL POWERPNT", string.Join(' ', new[] { "Word", ExcelApp, PowerPointApp }.Select(OfficeProcesses.GetImageName)));
        Assert.False(OfficeProcesses.Instance.GetIds("Word").Contains(Environment.ProcessId), "The test itself is not Word.");

        // This test process is not Word, so asking to end it must do nothing. A number nobody uses is fine too.
        OfficeProcesses.Instance.Terminate(Environment.ProcessId, "Word", DateTime.UtcNow.AddYears(-1));
        OfficeProcesses.Instance.Terminate(int.MaxValue, "Word", DateTime.UtcNow);
    }

    /// <summary>A harmless program copied under Word's name, so the real lookup and ending are exercised without Word.</summary>
    private static void TestOfficeProcessTermination() => RunWithTempDirectory(directory =>
    {
        string program = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/cat";
        string standIn = Path.Combine(directory, OperatingSystem.IsWindows() ? "WINWORD.EXE" : "WINWORD");
        File.Copy(program, standIn);
        DateTime startedUtc = DateTime.UtcNow;
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(standIn)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        })!;
        try
        {
            Assert.True(OfficeProcesses.Instance.GetIds("Word").Contains(process.Id), "A running program must be listed.");

            OfficeProcesses.Instance.Terminate(process.Id, ExcelApp, startedUtc);
            Assert.False(process.HasExited, "A process of another program must not be ended.");
            OfficeProcesses.Instance.Terminate(process.Id, "Word", startedUtc.AddMinutes(5));
            Assert.False(process.HasExited, "A process that was already running before the export must not be ended.");

            OfficeProcesses.Instance.Terminate(process.Id, "Word", startedUtc);
            Assert.True(process.WaitForExit(OfficeLongTime), "The process that Clickra started must be ended.");
        }
        finally
        {
            if (!process.HasExited)
                process.Kill();
            process.WaitForExit(OfficeLongTime);
        }
    });

    private static void TestOfficeFailureMessages()
    {
        AssertOfficeFailure("error_office_not_installed", new ComCallException("Word.Application", unchecked((int)0x80040154), "Class not registered"));
        AssertOfficeFailure("error_office_not_installed", new ComCallException("Word.Application", unchecked((int)0x800401F3), "Invalid class string"));
        foreach (uint code in new[] { 0x80070570, 0x800A1401, 0x800A140E, 0x80CB4000, 0x80030050 })
            AssertOfficeFailure("error_office_file_unreadable", new ComCallException(OfficeOpenDocumentMember, unchecked((int)code), "Reason"));
        AssertOfficeFailure("error_office_file_unreadable", new ComCallException("Workbooks.Open", unchecked((int)0x800A03EC)));
        AssertOfficeFailure("error_office_exit_code", new ComCallException("Workbook.ExportAsFixedFormat", unchecked((int)0x800A03EC)));

        // Excel uses one code for a wrong password and for damage, so its own words must reach the user.
        var password = new ComCallException("Workbooks.Open", unchecked((int)0x800A03EC), "The password is not correct.");
        InvalidOperationException shown = OfficeInteropFailure.Create(password, ExcelApp, OfficeTestLanguage);
        Assert.Equal(
            Localization.Format("error_office_failed", OfficeTestLanguage, ("app", ExcelApp), ("reason", "The password is not correct. (0x800A03EC)")),
            shown.Message);
        Assert.True(ReferenceEquals(password, shown.InnerException), "The original error must stay inside.");
    }

    private static void AssertOfficeFailure(string messageKey, ComCallException failure)
    {
        InvalidOperationException shown = OfficeInteropFailure.Create(failure, "Word", OfficeTestLanguage);
        Assert.Equal(Localization.Format(messageKey, OfficeTestLanguage, ("app", "Word")), shown.Message);
        Assert.True(ReferenceEquals(failure, shown.InnerException), "The original error must stay inside.");
    }

    private static void TestOfficeExportThroughCom() => RunWithTempDirectory(directory =>
    {
        var document = new FakeAutomationServer();
        var documents = new FakeAutomationServer();
        var word = new FakeAutomationServer();
        word.Results["Documents"] = () => DispatchVariant.FromObjectPointer(documents.TakeReference());
        documents.Results["Open"] = () => DispatchVariant.FromObjectPointer(document.TakeReference());
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", "報告.docx");
        document.Results["ExportAsFixedFormat"] = () =>
        {
            File.WriteAllText(document.Calls[^1].Arguments[0].Text!, FakeOffice.ExportedText);
            return default;
        };

        new OfficeExportRunner(new FakeOffice(), word.Connect, OfficeLongTime, OfficeLongTime)
            .Run(request, OfficeTestLanguage, null, CancellationToken.None);

        Assert.Equal(FakeOffice.ExportedText, File.ReadAllText(request.OutputPdfPath));
        Assert.Equal(request.FullPath, documents.Calls.Single().Arguments[0].Text ?? "");
        Assert.Equal("Visible,DisplayAlerts,Documents,Quit", string.Join(',', word.Calls.Select(call => call.Member)));
        Assert.Equal("ExportAsFixedFormat,Close", string.Join(',', document.Calls.Select(call => call.Member)));
    });

    private static void TestOfficeEngineFallback() => RunWithTempDirectory(directory =>
    {
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", OfficeWordFile);
        var failure = new ComCallException(OfficeOpenDocumentMember, unchecked((int)0x800A1520), "The password is incorrect.");

        // Automatic: Microsoft Office is tried first, and LibreOffice takes over after a failure.
        var working = new FakeOffice();
        var libreOffice = new FakeOfficeStrategy(ClickraSettings.OfficeEngineLibreOffice);
        ConvertWithEngines(working, true, libreOffice, ClickraSettings.DefaultOfficeEngineAuto, request);
        Assert.Equal(OfficeQuitWord, working.GetCalls()[^1]);
        Assert.Equal(0, libreOffice.ConvertedCount);

        ConvertWithEngines(CreateFailingOffice(failure), true, libreOffice, ClickraSettings.DefaultOfficeEngineAuto, request);
        Assert.Equal(1, libreOffice.ConvertedCount);

        // Automatic without Microsoft Office: it is not started at all.
        var missing = new FakeOffice();
        ConvertWithEngines(missing, false, libreOffice, ClickraSettings.DefaultOfficeEngineAuto, request);
        Assert.Equal(0, missing.GetCalls().Count);
        Assert.Equal(2, libreOffice.ConvertedCount);

        // A chosen engine is the only one used.
        Assert.Throws<InvalidOperationException>(() =>
            ConvertWithEngines(CreateFailingOffice(failure), true, libreOffice, ClickraSettings.OfficeEngineMicrosoft, request));
        Assert.Equal(2, libreOffice.ConvertedCount);
        var unused = new FakeOffice();
        ConvertWithEngines(unused, true, libreOffice, ClickraSettings.OfficeEngineLibreOffice, request);
        Assert.Equal(0, unused.GetCalls().Count);
        Assert.Equal(3, libreOffice.ConvertedCount);

        // An Office process that could not be ended may still hold the file.
        var stuck = new FakeOffice { OnTerminate = () => throw new OfficeProcessTerminationException("Still running.") };
        stuck.Handlers["Word.Quit"] = _ => throw failure;
        Assert.Throws<OfficeProcessTerminationException>(() =>
            ConvertWithEngines(stuck, true, libreOffice, ClickraSettings.DefaultOfficeEngineAuto, request));
        Assert.Equal(3, libreOffice.ConvertedCount);

        // LibreOffice cannot take over when it is not usable, so the Office error stays.
        var unusable = new FakeOfficeStrategy(ClickraSettings.OfficeEngineLibreOffice, isReady: false);
        InvalidOperationException original = Assert.Throws<InvalidOperationException>(() =>
            ConvertWithEngines(CreateFailingOffice(failure), true, unusable, ClickraSettings.DefaultOfficeEngineAuto, request));
        Assert.True(ReferenceEquals(failure, original.InnerException), "The Microsoft Office error must be reported.");
    });

    private static void TestOfficeEngineUnavailable() => RunWithTempDirectory(directory =>
    {
        OfficeConversionRequest request = CreateOfficeRequest(directory, "Word", OfficeWordFile);
        string notReady = Localization.T("error_libreoffice_not_ready", OfficeTestLanguage);
        var libreOffice = new LibreOfficeConversionStrategy();

        // LibreOffice waiting for a restart to be removed counts as not there, whatever its path is.
        foreach (string engine in new[] { ClickraSettings.DefaultOfficeEngineAuto, ClickraSettings.OfficeEngineLibreOffice })
        {
            var office = new FakeOffice();
            InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() =>
                ConvertWithEngines(office, false, libreOffice, engine, request, removalPending: true));
            Assert.Equal(notReady, failure.Message);
            Assert.Equal(0, office.GetCalls().Count);
        }

        Assert.False(File.Exists(request.OutputPdfPath), "Nothing may be written without an engine.");
    });

    private static FakeOffice CreateFailingOffice(Exception failure)
    {
        var office = new FakeOffice();
        office.Handlers[OfficeOpenDocumentMember] = _ => throw failure;
        return office;
    }

    private static void ConvertWithEngines(
        FakeOffice office,
        bool isInstalled,
        IOfficeConversionStrategy libreOffice,
        string engine,
        OfficeConversionRequest request,
        bool removalPending = false)
    {
        var microsoft = new MicrosoftOfficeConversionStrategy(CreateOfficeRunner(office), _ => isInstalled, isSupportedPlatform: true);
        new OfficeConversionStrategyResolver(microsoft, libreOffice).ExecuteConversion(
            request,
            new OfficeConversionSettings(engine, OfficeTestLanguage, OfficeTestPath("none"), removalPending),
            null,
            CancellationToken.None);
    }
}
