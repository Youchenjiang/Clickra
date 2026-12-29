using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Doc.Shared.Application;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// Runs one Microsoft Office export on a thread of its own, reports its progress, and ends it when the user
/// cancels or Office stops responding.
/// </summary>
internal sealed class OfficeExportRunner
{
    private const string LogArea = "OfficeInterop";
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan DefaultStopGrace = TimeSpan.FromSeconds(10);

    private readonly IOfficeProcesses _processes;
    private readonly Func<string, IOfficeObject> _startApplication;
    private readonly TimeSpan _timeout;
    private readonly TimeSpan _stopGrace;

    public OfficeExportRunner(
        IOfficeProcesses? processes = null,
        Func<string, IOfficeObject>? startApplication = null,
        TimeSpan? timeout = null,
        TimeSpan? stopGrace = null)
    {
        _processes = processes ?? OfficeProcesses.Instance;
        _startApplication = startApplication ?? AutomationObject.StartServer;
        _timeout = timeout ?? DefaultTimeout;
        _stopGrace = stopGrace ?? DefaultStopGrace;
    }

    public static OfficeExportRunner Default { get; } = new();

    public void Run(
        OfficeConversionRequest request,
        string language,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        if (OfficeEngineDetector.GetMicrosoftOfficeProgId(request.AppType) is null)
            throw new NotSupportedException(Localization.Format("error_office_unsupported", language, ("app", request.AppType)));

        cancellationToken.ThrowIfCancellationRequested();
        bool outputExisted = System.IO.File.Exists(request.OutputPdfPath);
        var export = new OfficeDocumentExport(
            request,
            _processes,
            _startApplication,
            step => ReportStep(step, request, language, onProgress));
        try
        {
            RunToEnd(export, request, language, cancellationToken);
        }
        catch
        {
            if (!outputExisted)
                DeleteUnfinishedOutput(request.OutputPdfPath);
            throw;
        }

        if (!System.IO.File.Exists(request.OutputPdfPath))
            throw new InvalidOperationException(Localization.Format("error_office_output_missing", language, ("app", request.AppType)));
    }

    private void RunToEnd(
        OfficeDocumentExport export,
        OfficeConversionRequest request,
        string language,
        CancellationToken cancellationToken)
    {
        DateTime startedUtc = DateTime.UtcNow;
        Task<Exception?> outcome = StartThreadAsync(export);
        if (!WaitForEnd(outcome, _timeout, cancellationToken))
        {
            Stop(export, outcome, request, startedUtc, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException(Localization.Format("error_office_timeout", language, ("app", request.AppType)));
        }

        if (export.QuitFailed)
            TerminateOwnedProcess(export, request, startedUtc);

        cancellationToken.ThrowIfCancellationRequested();
        Exception? failure = outcome.Result;
        if (failure is OperationCanceledException)
            ExceptionDispatchInfo.Throw(failure);
        if (failure is not null)
            throw OfficeInteropFailure.Create(failure, request.AppType, language);
    }

    /// <summary>Whether the export ended before the time was up or the user cancelled.</summary>
    private static bool WaitForEnd(Task outcome, TimeSpan limit, CancellationToken cancellationToken)
    {
        try
        {
            return outcome.Wait(limit, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Office objects belong to the single-threaded apartment that created them.</summary>
    private static Task<Exception?> StartThreadAsync(OfficeDocumentExport export)
    {
        var outcome = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                export.Run();
                outcome.SetResult(null);
            }
            catch (Exception ex)
            {
                outcome.SetResult(ex);
            }
        })
        {
            IsBackground = true,
            Name = "Clickra Office export"
        };
        if (OperatingSystem.IsWindows())
            thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return outcome.Task;
    }

    private void Stop(
        OfficeDocumentExport export,
        Task<Exception?> outcome,
        OfficeConversionRequest request,
        DateTime startedUtc,
        CancellationToken cancellationToken)
    {
        export.RequestStop();
        try
        {
            TerminateOwnedProcess(export, request, startedUtc);
        }
        catch (OfficeProcessTerminationException ex) when (cancellationToken.IsCancellationRequested)
        {
            ClickraLog.Warn(LogArea, $"{request.AppType} could not be ended after cancelling.", ex);
        }

        // Without a process to end, the export stops by itself before its next step. It gets this time even
        // though the user already cancelled.
        if (outcome.Wait(_stopGrace, CancellationToken.None))
            return;

        ClickraLog.Warn(
            LogArea,
            export.Ownership.IsOwned == false
                ? "Gave up on an export in the PowerPoint the user has open; an invisible presentation may remain open until PowerPoint responds."
                : $"Gave up on an export while {request.AppType} was not responding.");
    }

    private void TerminateOwnedProcess(OfficeDocumentExport export, OfficeConversionRequest request, DateTime startedUtc)
    {
        if (export.Ownership.TerminableProcessId is int processId)
            _processes.Terminate(processId, request.AppType, startedUtc);
    }

    /// <summary>Office writes the PDF in place, so an export that was ended can leave part of one behind.</summary>
    private static void DeleteUnfinishedOutput(string outputPath)
    {
        try
        {
            System.IO.File.Delete(outputPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ClickraLog.Warn(LogArea, "Could not delete the unfinished PDF.", ex);
        }
    }

    private static void ReportStep(
        int step,
        OfficeConversionRequest request,
        string language,
        Action<int, int, string>? onProgress)
    {
        string fileName = Path.GetFileName(request.FullPath);
        string message = step switch
        {
            OfficeDocumentExport.StartingStep => Localization.Format(
                "status_office_starting",
                language,
                ("app", request.AppType),
                ("current", request.FileIndex + 1),
                ("total", request.TotalFiles)),
            OfficeDocumentExport.OpeningStep => Localization.Format("core_progress_reading_file", language, ("name", fileName)),
            OfficeDocumentExport.ExportingStep => Localization.T("status_office_exporting", language),
            _ => Localization.Format("status_office_completed", language, ("name", fileName))
        };
        onProgress?.Invoke((request.FileIndex * 100) + step, request.TotalFiles * 100, message);
    }
}
