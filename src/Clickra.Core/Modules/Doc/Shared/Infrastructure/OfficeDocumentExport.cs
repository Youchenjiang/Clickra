using System;
using System.Collections.Generic;
using System.IO;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Doc.Shared.Application;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// The steps that turn one document into a PDF with Word, Excel or PowerPoint, or into a .docx with Word. Runs on a thread of its own;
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
    private const int WordDocumentFormat = 12;
    private const int ExcelPdfFormat = 0;
    private const int PowerPointAlertsNone = 1;
    private const int PowerPointAlertsAll = 2;
    private const int PowerPointPdfFormat = 32;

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
            case "PowerPoint":
                ExportWithPowerPoint();
                break;
            default:
                throw new NotSupportedException(_request.AppType);
        }
    }

    /// <summary>ConfirmConversions is off: opening an older format must not ask how to convert it.</summary>
    private void ExportWithWord()
    {
        bool isDocument = Path.GetExtension(_request.OutputPath).Equals(".docx", StringComparison.OrdinalIgnoreCase);
        ExportWithOwnApplication("Documents", WordAlertsNone, false, isDocument ? SaveWordDocument : ExportWordPdf);
    }

    private void ExportWordPdf(IOfficeObject document) =>
        document.Call("ExportAsFixedFormat", _request.OutputPath, WordPdfFormat);

    private void SaveWordDocument(IOfficeObject document)
    {
        if (_request.Chinese is { } chinese)
            WordChineseRewriter.Rewrite(document, chinese, ThrowIfStopRequested);
        document.Call("SaveAs2", _request.OutputPath, WordDocumentFormat);
    }

    /// <summary>UpdateLinks is left to Excel, which does not ask while its messages are off.</summary>
    private void ExportWithExcel() =>
        ExportWithOwnApplication("Workbooks", false, Type.Missing, workbook =>
            workbook.Call("ExportAsFixedFormat", ExcelPdfFormat, _request.OutputPath));

    /// <summary>Word and Excel take the same steps and differ only in a few values.</summary>
    private void ExportWithOwnApplication(
        string documentList,
        object alertsOff,
        object secondOpenArgument,
        Action<IOfficeObject> export)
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
                export(document);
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
    /// PowerPoint runs once per user, so this may be the one the user is working in. Then nothing about it is
    /// changed and it is never closed.
    /// </summary>
    private void ExportWithPowerPoint()
    {
        EnterStep(StartingStep);
        IReadOnlyCollection<int> beforeIds = _processes.GetIds(_request.AppType);
        using IOfficeObject powerPoint = Start();
        IReadOnlyCollection<int> afterIds = _processes.GetIds(_request.AppType);
        using IOfficeObject presentations = powerPoint.GetObject("Presentations");
        if (beforeIds.Count > 0 || IsInUse(powerPoint, presentations))
        {
            Ownership.MarkShared();
            ExportWithSharedPowerPoint(presentations);
            return;
        }

        Ownership.MarkOwned(OfficeProcessOwnership.FindSingleSpawnedProcessId(beforeIds, afterIds));
        try
        {
            powerPoint.Set("DisplayAlerts", PowerPointAlertsNone);
            ExportPresentation(presentations, _request.FullPath, _request.OutputPath);
        }
        finally
        {
            QuitPowerPointUnlessInUse(powerPoint, presentations);
        }
    }

    /// <summary>
    /// Works on copies, because the user may have this very file open. The PDF is moved into place at the end,
    /// so an export that was given up cannot write it later.
    /// </summary>
    private void ExportWithSharedPowerPoint(IOfficeObject presentations)
    {
        string temporaryBase = Path.Combine(Path.GetTempPath(), $"clickra_ppt_{Guid.NewGuid():N}");
        string inputCopy = temporaryBase + Path.GetExtension(_request.FullPath);
        string temporaryPdf = temporaryBase + ".pdf";
        try
        {
            System.IO.File.Copy(_request.FullPath, inputCopy, overwrite: true);
            ExportPresentation(presentations, inputCopy, temporaryPdf);
            ThrowIfStopRequested();
            System.IO.File.Move(temporaryPdf, _request.OutputPath, overwrite: true);
        }
        finally
        {
            TryCleanUp("delete the temporary presentation", () => System.IO.File.Delete(inputCopy));
            TryCleanUp("delete the temporary PDF", () => System.IO.File.Delete(temporaryPdf));
        }
    }

    private void ExportPresentation(IOfficeObject presentations, string inputPath, string outputPath)
    {
        EnterStep(OpeningStep);
        // FileName, ReadOnly, Untitled, WithWindow
        using IOfficeObject presentation = presentations.CallObject("Open", inputPath, true, false, false);
        try
        {
            EnterStep(ExportingStep);
            presentation.Call("SaveAs", outputPath, PowerPointPdfFormat);
        }
        finally
        {
            TryCleanUp("close the presentation", () => presentation.Call("Close"));
        }

        ReportCompleted();
    }

    private static bool IsInUse(IOfficeObject powerPoint, IOfficeObject presentations) =>
        presentations.GetInt32("Count") != 0 || powerPoint.GetInt32("Visible") != 0;

    private void QuitPowerPointUnlessInUse(IOfficeObject powerPoint, IOfficeObject presentations)
    {
        bool isInUse = false;
        if (!TryCleanUp("check whether PowerPoint is in use", () => isInUse = IsInUse(powerPoint, presentations)))
        {
            QuitFailed = true;
            return;
        }

        if (!isInUse)
        {
            Quit(powerPoint);
            return;
        }

        // The user opened PowerPoint during the export, so it is theirs now.
        TryCleanUp("turn PowerPoint messages back on", () => powerPoint.Set("DisplayAlerts", PowerPointAlertsAll));
        Ownership.MarkShared();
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
