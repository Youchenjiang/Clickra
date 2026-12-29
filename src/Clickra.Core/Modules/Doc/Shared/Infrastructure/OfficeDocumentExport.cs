using System;
using System.Collections.Generic;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Doc.Shared.Application;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// The steps that turn one document into a PDF with Word or Excel. Runs on a thread of its own;
/// the thread that waits for it may ask it to stop.
/// </summary>
internal sealed class OfficeDocumentExport
{
    internal const int StartingStep = 20;
    internal const int OpeningStep = 50;
    internal const int ExportingStep = 80;
    internal const int CompletedStep = 100;

    private const string LogArea = "OfficeInterop";
    private const int WordAlertsNone = 0;
    private const int WordPdfFormat = 17;
    private const int ExcelPdfFormat = 0;

    /// <summary>
    /// Given as the password when opening a file. Without one, Office asks for it in a dialog nobody can see
    /// and the export hangs. Files without a password ignore it.
    /// </summary>
    private const string PromptBlocker = "-";

    private readonly OfficeConversionRequest _request;
    private readonly IOfficeProcesses _processes;
    private readonly Func<string, IOfficeObject> _startApplication;
    private readonly Action<int> _reportStep;
    private volatile bool _stopRequested;

    public OfficeDocumentExport(
        OfficeConversionRequest request,
        IOfficeProcesses processes,
        Func<string, IOfficeObject> startApplication,
        Action<int> reportStep)
    {
        _request = request;
        _processes = processes;
        _startApplication = startApplication;
        _reportStep = reportStep;
    }

    public OfficeProcessOwnership Ownership { get; } = new();

    /// <summary>Set when the program Clickra started did not accept the request to close.</summary>
    public bool QuitFailed { get; private set; }

    /// <summary>Stops before the next step. A call that Office is already running has to end first.</summary>
    public void RequestStop() => _stopRequested = true;

    public void Run()
    {
        switch (_request.AppType)
        {
            case "Word":
                ExportWithWord();
                break;
            case "Excel":
                ExportWithExcel();
                break;
            default:
                throw new NotSupportedException(_request.AppType);
        }
    }

    /// <summary>ConfirmConversions is off: opening an older format must not ask how to convert it.</summary>
    private void ExportWithWord() =>
        ExportWithOwnApplication("Documents", WordAlertsNone, false, _request.OutputPdfPath, WordPdfFormat);

    /// <summary>UpdateLinks is left to Excel, which does not ask while its messages are off.</summary>
    private void ExportWithExcel() =>
        ExportWithOwnApplication("Workbooks", false, Type.Missing, ExcelPdfFormat, _request.OutputPdfPath);

    /// <summary>Word and Excel take the same steps and differ only in a few values.</summary>
    private void ExportWithOwnApplication(
        string documentList,
        object alertsOff,
        object secondOpenArgument,
        params object[] exportArguments)
    {
        EnterStep(StartingStep);
        using IOfficeObject application = StartOwnApplication();
        try
        {
            application.Set("Visible", false);
            application.Set("DisplayAlerts", alertsOff);
            EnterStep(OpeningStep);
            using IOfficeObject documents = application.GetObject(documentList);
            // File name, one that differs, read-only, one left out (Word: recent files, Excel: text format), password
            using IOfficeObject document = documents.CallObject(
                "Open", _request.FullPath, secondOpenArgument, true, Type.Missing, PromptBlocker);
            try
            {
                EnterStep(ExportingStep);
                document.Call("ExportAsFixedFormat", exportArguments);
            }
            finally
            {
                TryCleanUp("close the document", () => document.Call("Close", false));
            }

            ReportCompleted();
        }
        finally
        {
            Quit(application);
        }
    }

    /// <summary>
    /// Starts Word or Excel, which always run in a new process. Only one job at a time starts a program, so the
    /// process that appears belongs to this one.
    /// </summary>
    private IOfficeObject StartOwnApplication()
    {
        using (OfficeEngineLock.Acquire(OfficeEngineLock.GetStartMutexName(_request.AppType)))
        {
            IReadOnlyCollection<int> beforeIds = _processes.GetIds(_request.AppType);
            IOfficeObject application = Start();
            try
            {
                Ownership.MarkOwned(OfficeProcessOwnership.FindSingleSpawnedProcessId(
                    beforeIds,
                    _processes.GetIds(_request.AppType)));
                return application;
            }
            catch
            {
                Quit(application);
                application.Dispose();
                throw;
            }
        }
    }

    private IOfficeObject Start() =>
        _startApplication(OfficeEngineDetector.GetMicrosoftOfficeProgId(_request.AppType)!);

    private void Quit(IOfficeObject application) =>
        QuitFailed = !TryCleanUp($"close {_request.AppType}", () => application.Call("Quit"));

    private void EnterStep(int step)
    {
        ThrowIfStopRequested();
        _reportStep(step);
    }

    private void ReportCompleted()
    {
        if (!_stopRequested)
            _reportStep(CompletedStep);
    }

    private void ThrowIfStopRequested()
    {
        if (_stopRequested)
            throw new OperationCanceledException();
    }

    /// <summary>A failed clean-up is only logged, so it neither hides an earlier error nor discards a finished PDF.</summary>
    private static bool TryCleanUp(string purpose, Action cleanUp)
    {
        try
        {
            cleanUp();
            return true;
        }
        catch (Exception ex)
        {
            ClickraLog.Warn(LogArea, $"Could not {purpose}.", ex);
            return false;
        }
    }
}
