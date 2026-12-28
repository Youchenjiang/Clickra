using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

/// <summary>
/// Abstraction over <see cref="ConversionExecutionController"/> so tests can inject a controlled
/// or gated executor without changing production behavior.
/// </summary>
public interface IConversionExecutionBackend
{
    IReadOnlyList<string> Prepare(
        string command,
        string[] files,
        IReadOnlyDictionary<string, object>? options,
        string? existingTaskId,
        int resumeStartIndex,
        string? outputOverride);

    Task<ConversionExecutionPresentationResult> ExecutePreparedAsync(
        ConversionExecutionCallbacks callbacks,
        IProgress<TaskProgressReport> progress,
        CancellationToken cancellationToken);
}

internal sealed class DefaultConversionExecutionBackend : IConversionExecutionBackend
{
    private readonly ConversionExecutionController _controller = new();

    public IReadOnlyList<string> Prepare(
        string command,
        string[] files,
        IReadOnlyDictionary<string, object>? options,
        string? existingTaskId,
        int resumeStartIndex,
        string? outputOverride) =>
        _controller.Prepare(command, files, options, existingTaskId, resumeStartIndex, outputOverride).Outputs;

    public Task<ConversionExecutionPresentationResult> ExecutePreparedAsync(
        ConversionExecutionCallbacks callbacks,
        IProgress<TaskProgressReport> progress,
        CancellationToken cancellationToken) =>
        _controller.ExecutePreparedAsync(callbacks, progress, cancellationToken);
}

/// <summary>
/// Shared execution, progress, and result-summary state used by both the main window
/// (<see cref="ConvertViewModel"/>) and the context-menu compact window (<see cref="CompactProgressViewModel"/>).
/// </summary>
public sealed class ConversionExecutionSession : ViewModelBase, IConversionSession
{
    private readonly Func<IConversionExecutionBackend> _createBackend;
    private CancellationTokenSource? _cts;
    private bool _isRunning;
    private string? _taskId;
    private int _fileIndex;
    private int _fileCount;
    private bool _pauseRequested;
    private bool _fileStepsReported;
    private int _parkedAt;
    private double _progressPercent;
    private string _progressMessage = "";
    private bool _isWaitingForEngine;
    private string? _waitingEngineName;
    private string _resultSummary = "";
    private string _resultDetail = "";
    private bool _hasSkippedResults;

    public ConversionExecutionSession(Func<IConversionExecutionBackend>? createBackend = null)
    {
        _createBackend = createBackend ?? (() => new DefaultConversionExecutionBackend());
    }

    public ObservableCollection<ExecutionResultItemViewModel> ResultItems { get; } = [];

    public event EventHandler? Changed;
    public event EventHandler? Finished;

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (_isRunning == value) return;
            _isRunning = value;
            OnPropertyChanged();
        }
    }

    public string? TaskId => _taskId;
    public int FileIndex => _fileIndex;
    public int FileCount => _fileCount;
    public double Percent => ProgressPercent;
    public int RemainingCount => Math.Max(0, _fileCount - _fileIndex);

    /// <summary>
    /// Core parks only between files, and only actions that work file by file report each file start, so
    /// pause shows once a file start was reported and another file follows.
    /// </summary>
    public bool CanPause => IsRunning && _fileStepsReported && !_pauseRequested && _fileIndex < _fileCount - 1;

    public double ProgressPercent
    {
        get => _progressPercent;
        set { _progressPercent = value; OnPropertyChanged(); }
    }

    public string ProgressMessage
    {
        get => _progressMessage;
        set { _progressMessage = value; OnPropertyChanged(); }
    }

    public bool IsWaitingForEngine
    {
        get => _isWaitingForEngine;
        private set
        {
            if (_isWaitingForEngine == value) return;
            _isWaitingForEngine = value;
            OnPropertyChanged();
        }
    }

    public string? WaitingEngineName
    {
        get => _waitingEngineName;
        private set
        {
            if (_waitingEngineName == value) return;
            _waitingEngineName = value;
            OnPropertyChanged();
        }
    }

    public string ResultSummary
    {
        get => _resultSummary;
        set { _resultSummary = value; OnPropertyChanged(); }
    }

    public string ResultDetail
    {
        get => _resultDetail;
        set
        {
            if (_resultDetail == value) return;
            _resultDetail = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasResultDetail));
        }
    }

    public bool HasResultDetail => _resultDetail.Length > 0;

    public bool HasSkippedResults
    {
        get => _hasSkippedResults;
        set
        {
            if (_hasSkippedResults == value) return;
            _hasSkippedResults = value;
            OnPropertyChanged();
        }
    }

    public int ParkedAt => _parkedAt;

    public void RequestPause()
    {
        if (!CanPause) return;
        _pauseRequested = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Stop() => _cts?.Cancel();

    public void Reset()
    {
        ResultItems.Clear();
        ProgressPercent = 0;
        ProgressMessage = "";
        IsWaitingForEngine = false;
        WaitingEngineName = null;
        ResultSummary = "";
        ResultDetail = "";
        HasSkippedResults = false;
        _taskId = null;
        _fileIndex = 0;
        _fileCount = 0;
        _pauseRequested = false;
        _fileStepsReported = false;
        _parkedAt = 0;
    }

    public async Task<ConversionExecutionOutcome> RunAsync(
        string command,
        string[] files,
        IReadOnlyDictionary<string, object>? options,
        Func<int, string, bool, CancellationToken, Task<PasswordPromptResult>> passwordPrompt,
        ConversionRunOptions? runOptions = null)
    {
        Action<int>? onFileStarting = runOptions?.OnFileStarting;
        Func<string, bool>? hadOpenPassword = runOptions?.HadOpenPassword;
        Dictionary<string, string>? renamed = runOptions?.Renamed;
        string? existingTaskId = runOptions?.ExistingTaskId;
        int resumeStartIndex = runOptions?.ResumeStartIndex ?? 0;

        _taskId = existingTaskId;
        _fileIndex = resumeStartIndex;
        _fileCount = files.Length;
        _pauseRequested = false;
        _fileStepsReported = false;
        _parkedAt = 0;
        IsRunning = true;
        ProgressPercent = 0;
        ProgressMessage = Strings.T("ui_run_preparing");
        ResultItems.Clear();
        ResultDetail = "";
        ResultSummary = "";
        HasSkippedResults = false;

        _cts = new CancellationTokenSource();
        IConversionExecutionBackend backend = _createBackend();

        try
        {
            IReadOnlyList<string> plannedOutputs = backend.Prepare(command, files, options, existingTaskId, resumeStartIndex, runOptions?.OutputOverride);
            Changed?.Invoke(this, EventArgs.Empty);

            var progress = new Progress<TaskProgressReport>(report =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (report.Total > 0)
                    {
                        ProgressPercent = Math.Clamp((double)report.Current / report.Total * 100.0, 0.0, 100.0);
                    }
                    IsWaitingForEngine = report.IsWaitingForEngine;
                    WaitingEngineName = report.WaitingEngineName;
                    ProgressMessage = string.IsNullOrWhiteSpace(report.Message)
                        ? Strings.F("ui_run_processing_n_of_total", ("current", report.Current), ("total", report.Total))
                        : report.Message;
                    Changed?.Invoke(this, EventArgs.Empty);
                });
            });

            var callbacks = new ConversionExecutionCallbacks(
                PasswordResultPrompt: passwordPrompt,
                TaskStarted: taskId => Dispatcher.UIThread.Post(() =>
                {
                    _taskId = taskId;
                    Changed?.Invoke(this, EventArgs.Empty);
                }),
                FileStarting: index =>
                {
                    if (_pauseRequested && index > resumeStartIndex)
                    {
                        _parkedAt = index;
                        throw ConversionExecutionController.CreateParkSignal(Strings.T("ui_run_paused"), index);
                    }
                    Dispatcher.UIThread.Post(() =>
                    {
                        _fileIndex = index;
                        _fileStepsReported = true;
                        IsWaitingForEngine = false;
                        WaitingEngineName = null;
                        onFileStarting?.Invoke(index);
                        Changed?.Invoke(this, EventArgs.Empty);
                    });
                });

            ConversionExecutionPresentationResult result = await Task.Run(
                () => backend.ExecutePreparedAsync(callbacks, progress, _cts.Token),
                _cts.Token);

            return ApplyResult(result, files, plannedOutputs, renamed, resumeStartIndex, hadOpenPassword);
        }
        catch (OperationCanceledException)
        {
            ApplyStoppedResults(files, _fileIndex, resumeStartIndex);
            return ConversionExecutionOutcome.Stopped;
        }
        catch (Exception ex)
        {
            ResultSummary = Strings.T("ui_result_not_completed_2");
            ResultItems.Add(new ExecutionResultItemViewModel(files.FirstOrDefault() ?? "", false, ex.Message));
            return ConversionExecutionOutcome.Failed;
        }
        finally
        {
            IsRunning = false;
            IsWaitingForEngine = false;
            WaitingEngineName = null;
            _pauseRequested = false;
            _cts?.Dispose();
            _cts = null;
            Finished?.Invoke(this, EventArgs.Empty);
        }
    }

    private ConversionExecutionOutcome ApplyResult(
        ConversionExecutionPresentationResult result,
        string[] files,
        IReadOnlyList<string> plannedOutputs,
        Dictionary<string, string>? renamed,
        int resumeStartIndex,
        Func<string, bool>? hadOpenPassword)
    {
        var noticeMap = result.FileNotices
            .GroupBy(n => n.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => string.Join("; ", g.Select(n => n.Message)), StringComparer.OrdinalIgnoreCase);
        if (result.Status == ConversionExecutionPresentationStatus.Canceled)
        {
            ApplyStoppedResults(files, _fileIndex, resumeStartIndex, noticeMap);
            return ConversionExecutionOutcome.Stopped;
        }
        if (result.Status == ConversionExecutionPresentationStatus.Parked)
        {
            int left = Math.Max(0, files.Length - _parkedAt);
            ResultSummary = Strings.F("ui_run_paused_remaining", ("count", left));
            AddDoneItems(files.Take(_parkedAt).Skip(resumeStartIndex), noticeMap);
            return ConversionExecutionOutcome.Parked;
        }

        string error = FirstLine(result.Error);
        if (renamed is not null)
        {
            ApplyRenameResults(result, renamed, error);
            return result.Status == ConversionExecutionPresentationStatus.Succeeded
                ? ConversionExecutionOutcome.Succeeded
                : ConversionExecutionOutcome.Failed;
        }

        var skippedMap = result.SkippedFiles.ToDictionary(s => s.Path, s => s, StringComparer.OrdinalIgnoreCase);
        int succeeded = AppendProcessedResults(result, files, plannedOutputs, skippedMap, noticeMap, error, hadOpenPassword);
        int skipped = AppendSkippedResults(files, skippedMap);
        int failed = files.Length - succeeded - skipped;

        ResultSummary = FormatResultSummary(files.Length, succeeded, skipped, failed);
        HasSkippedResults = skipped > 0;

        if (failed > 0) return ConversionExecutionOutcome.Failed;
        if (skipped > 0) return ConversionExecutionOutcome.HasSkipped;
        return ConversionExecutionOutcome.Succeeded;
    }

    public void ApplyStoppedOutcome(string[] files, int doneCount, int resumeStartIndex = 0)
    {
        IsRunning = false;
        ResultItems.Clear();
        ApplyStoppedResults(files, doneCount, resumeStartIndex);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void AddDoneItems(IEnumerable<string> files, IReadOnlyDictionary<string, string>? noticeMap)
    {
        foreach (string file in files)
        {
            string? notice = noticeMap?.GetValueOrDefault(file);
            ResultItems.Add(new ExecutionResultItemViewModel(file, true, notice ?? Strings.T("ui_result_done"), hasNotice: notice is not null));
        }
    }

    private void ApplyStoppedResults(
        string[] files,
        int doneCount,
        int resumeStartIndex,
        IReadOnlyDictionary<string, string>? noticeMap = null)
    {
        int done = Math.Clamp(doneCount, 0, files.Length);
        int left = Math.Max(0, files.Length - done);
        ResultSummary = Strings.T(done > 0 ? "ui_run_stopped_2" : "ui_run_stopped");
        if (done > 0)
            ResultDetail = Strings.F("ui_run_stopped_summary", ("done", done), ("left", left));
        else if (files.Length == 1)
            ResultDetail = Strings.T("ui_run_stopped_summary_single");
        else
            ResultDetail = Strings.F("ui_run_stopped_summary_none", ("left", left));
        AddDoneItems(files.Take(done).Skip(resumeStartIndex), noticeMap);
    }

    private int AppendProcessedResults(
        ConversionExecutionPresentationResult result,
        IReadOnlyList<string> files,
        IReadOnlyList<string> plannedOutputs,
        Dictionary<string, SkippedFileInfo> skippedMap,
        Dictionary<string, string> noticeMap,
        string error,
        Func<string, bool>? hadOpenPassword)
    {
        bool ok = result.Status == ConversionExecutionPresentationStatus.Succeeded;
        int succeeded = 0;

        for (int i = 0; i < files.Count; i++)
        {
            string file = files[i];
            if (skippedMap.ContainsKey(file) || HasResultItem(file)) continue;

            bool fileOk = ok || IsFinishedBeforeFailure(result, plannedOutputs, files.Count, i);
            if (AddProcessedFileResult(file, fileOk, noticeMap, error, hadOpenPassword))
            {
                succeeded++;
            }
        }

        return succeeded;
    }

    /// <summary>
    /// Whether file <paramref name="index"/> of a failed job was already done. Jobs that work file by file
    /// count finished files; Office converts the whole batch at once, so there the output on disk decides.
    /// </summary>
    private static bool IsFinishedBeforeFailure(
        ConversionExecutionPresentationResult result,
        IReadOnlyList<string> plannedOutputs,
        int fileCount,
        int index)
    {
        if (result.CompletedFiles > 0) return index < result.CompletedFiles;
        if (plannedOutputs.Count != fileCount) return false;
        string output = result.Outputs.Count == fileCount ? result.Outputs[index] : plannedOutputs[index];
        return File.Exists(output) && result.Outputs.Contains(output, StringComparer.OrdinalIgnoreCase);
    }

    private bool AddProcessedFileResult(
        string file,
        bool fileOk,
        Dictionary<string, string> noticeMap,
        string error,
        Func<string, bool>? hadOpenPassword)
    {
        if (!fileOk)
        {
            string fallback = error.Length > 0 ? error : Strings.T("ui_result_not_completed");
            ResultItems.Add(new ExecutionResultItemViewModel(file, false, fallback));
            return false;
        }

        bool hasNotice = noticeMap.TryGetValue(file, out string? noticeMsg) && !string.IsNullOrEmpty(noticeMsg);
        bool hadPassword = hadOpenPassword?.Invoke(file) == true;
        string detail = FormatProcessedDetail(hasNotice, noticeMsg, hadPassword);
        ResultItems.Add(new ExecutionResultItemViewModel(file, true, detail, hasNotice: hasNotice));
        return true;
    }

    private static string FormatProcessedDetail(bool hasNotice, string? noticeMsg, bool hadPassword)
    {
        if (hasNotice) return noticeMsg!;
        return hadPassword ? Strings.T("ui_result_completed_no_password") : Strings.T("ui_result_done");
    }

    private int AppendSkippedResults(
        IReadOnlyList<string> files,
        Dictionary<string, SkippedFileInfo> skippedMap)
    {
        int skipped = 0;
        for (int i = 0; i < files.Count; i++)
        {
            string file = files[i];
            if (!skippedMap.TryGetValue(file, out SkippedFileInfo skipInfo) || HasResultItem(file)) continue;

            skipped++;
            string detail = skipInfo.Reason == ConversionSkipReason.NotEncrypted
                ? Strings.T("pdf_not_encrypted")
                : Strings.T("ui_result_skipped_needs_password");
            bool isPasswordSkip = skipInfo.Reason != ConversionSkipReason.NotEncrypted;
            ResultItems.Add(new ExecutionResultItemViewModel(file, false, detail, needsPassword: isPasswordSkip, isSkipped: true));
        }
        return skipped;
    }

    private bool HasResultItem(string file) =>
        ResultItems.Any(r => string.Equals(r.FullPath, file, StringComparison.OrdinalIgnoreCase));

    private static string FormatResultSummary(int totalFiles, int succeeded, int skipped, int failed)
    {
        if (succeeded == 0 && skipped > 0 && failed == 0)
        {
            return Strings.T("core_pdf_all_files_need_password");
        }
        if (skipped > 0)
        {
            return Strings.F("ui_result_summary_done_and_skipped", ("done", succeeded), ("skipped", skipped));
        }
        if (failed > 0)
        {
            return Strings.F("ui_result_done_some_failed", ("done", succeeded), ("failed", failed));
        }
        return Strings.Count("ui_result_done_count", totalFiles);
    }

    private void ApplyRenameResults(ConversionExecutionPresentationResult result, Dictionary<string, string> renamed, string error)
    {
        bool ok = result.Status == ConversionExecutionPresentationStatus.Succeeded;
        var done = result.Outputs.Select(Path.GetFileName).Where(n => n is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (newName, oldName) in renamed)
        {
            bool fileOk = done.Contains(newName);
            string fallback = error.Length > 0 ? error : Strings.T("ui_result_not_renamed");
            string detail = fileOk ? Strings.F("ui_result_was_name", ("name", oldName)) : fallback;
            ResultItems.Add(new ExecutionResultItemViewModel(newName, fileOk, detail));
        }
        int count = ResultItems.Count(r => r.Succeeded);
        ResultSummary = ok
            ? Strings.Count("ui_result_renamed_count", count)
            : Strings.F("ui_result_renamed_some", ("done", count), ("unchanged", renamed.Count - count));
    }

    /// <summary>Up to two notices, one per line, for the compact window and the quiet-mode notification.</summary>
    public static string SummarizeNotices(IEnumerable<string> notices)
    {
        const int maxNotices = 2;
        string[] distinct = notices.Distinct(StringComparer.Ordinal).ToArray();
        string text = string.Join("\n", distinct.Take(maxNotices));
        return distinct.Length > maxNotices ? text + "\n…" : text;
    }

    private static string FirstLine(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "" : text.Split('\n')[0].Trim();

    public static string ResolveOutputDirectory(string? customOutputPath, bool isCustomOutput, string? firstInputFile)
    {
        if (isCustomOutput && !string.IsNullOrWhiteSpace(customOutputPath) && Directory.Exists(customOutputPath))
            return customOutputPath;

        var pref = SettingsController.OutputDirectory;
        return pref.Kind switch
        {
            OutputDirectoryKind.Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            OutputDirectoryKind.Downloads => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            OutputDirectoryKind.Custom when !string.IsNullOrWhiteSpace(pref.CustomPath) && Directory.Exists(pref.CustomPath) => pref.CustomPath,
            _ => !string.IsNullOrWhiteSpace(firstInputFile) ? (Path.GetDirectoryName(firstInputFile) ?? ".") : "."
        };
    }
}

public sealed record ConversionRunOptions(
    Action<int>? OnFileStarting = null,
    Func<string, bool>? HadOpenPassword = null,
    Dictionary<string, string>? Renamed = null,
    string? ExistingTaskId = null,
    int ResumeStartIndex = 0,
    string? OutputOverride = null);

public enum ConversionExecutionOutcome
{
    Succeeded,
    HasSkipped,
    Failed,
    Stopped,
    Parked,
}
