using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using Clickra.Core;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

public enum CompactWindowState
{
    Processing,
    WaitingForEngine,
    NeedsPassword,
    Succeeded,
    HasSkipped,
    HasFailed,
    MissingOfficeTool,
}

public sealed class CompactProgressViewModel : ViewModelBase, IConversionSession
{
    private CompactWindowState _state = CompactWindowState.Processing;
    private string _currentFileName;
    private string _passwordFileName = "";
    private string _passwordInput = "";
    private string _passwordError = "";
    private bool _canSkipPassword;
    private string _failureDetail = "";
    private string _waitingMessage = "";
    private TaskCompletionSource<PasswordPromptResult>? _passwordWait;
    private bool _started;

    public CompactProgressViewModel(string command, IReadOnlyList<string> files)
    {
        Command = command;
        Files = files;
        _currentFileName = files.Count > 0 ? Path.GetFileName(files[0]) : string.Empty;
        FeatureIcon = FeatureIcons.Get(command);
        Execution = new ConversionExecutionSession();
        Execution.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ConversionExecutionSession.ProgressPercent))
            {
                OnPropertyChanged(nameof(ProgressPercent));
                OnPropertyChanged(nameof(ProgressText));
            }
            else if (e.PropertyName is nameof(ConversionExecutionSession.ProgressMessage))
            {
                HandleProgressMessageChanged(Execution.ProgressMessage);
            }
            else if (e.PropertyName is nameof(ConversionExecutionSession.ResultSummary))
            {
                OnPropertyChanged(nameof(ResultSummary));
            }
            else if (e.PropertyName is nameof(ConversionExecutionSession.ResultDetail))
            {
                OnPropertyChanged(nameof(ResultDetail));
                OnPropertyChanged(nameof(HasResultDetail));
            }
        };
    }

    public string Command { get; }
    public IReadOnlyList<string> Files { get; private set; }
    public IImage? FeatureIcon { get; }
    public ConversionExecutionSession Execution { get; }

    public event EventHandler? PasswordPromptOpened;
    public event EventHandler? OpenFullWindowRequested;
    public event EventHandler? SucceededAutoCloseRequested;

    public CompactWindowState State
    {
        get => _state;
        private set
        {
            if (_state == value) return;
            _state = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsProcessing));
            OnPropertyChanged(nameof(IsWaitingForEngine));
            OnPropertyChanged(nameof(IsNeedsPassword));
            OnPropertyChanged(nameof(IsSucceeded));
            OnPropertyChanged(nameof(IsHasSkipped));
            OnPropertyChanged(nameof(IsHasFailed));
            OnPropertyChanged(nameof(IsMissingOfficeTool));
        }
    }

    public bool IsProcessing => State == CompactWindowState.Processing;
    public bool IsWaitingForEngine => State == CompactWindowState.WaitingForEngine;
    public bool IsNeedsPassword => State == CompactWindowState.NeedsPassword;
    public bool IsSucceeded => State == CompactWindowState.Succeeded;
    public bool IsHasSkipped => State == CompactWindowState.HasSkipped;
    public bool IsHasFailed => State == CompactWindowState.HasFailed;
    public bool IsMissingOfficeTool => State == CompactWindowState.MissingOfficeTool;

    public string CurrentFileName
    {
        get => _currentFileName;
        private set { _currentFileName = value; OnPropertyChanged(); }
    }

    public string FileCounterText => Files.Count > 1
        ? Strings.F("ui_compact_file_counter", ("current", Math.Clamp(Execution.FileIndex + 1, 1, Files.Count)), ("total", Files.Count))
        : "";

    public bool ShowFileCounter => Files.Count > 1;
    public double ProgressPercent => Execution.ProgressPercent;
    public string ProgressText => $"{ProgressPercent:0}%";
    public string WaitingMessage { get => _waitingMessage; private set { _waitingMessage = value; OnPropertyChanged(); } }

    public string ResultSummary => Execution.ResultSummary;
    public string ResultDetail => Execution.ResultDetail;
    public bool HasResultDetail => Execution.HasResultDetail;
    public string FailureDetail { get => _failureDetail; private set { _failureDetail = value; OnPropertyChanged(); } }
    public bool HasSucceededOutputs => Execution.ResultItems.Any(r => r.Succeeded);

    public string OutputLocationText
    {
        get
        {
            var pref = SettingsController.OutputDirectory;
            return pref.Kind switch
            {
                OutputDirectoryKind.Desktop => Strings.T("ui_start_bar_save_to_desktop"),
                OutputDirectoryKind.Downloads => Strings.T("ui_start_bar_save_to_downloads"),
                OutputDirectoryKind.Custom when !string.IsNullOrWhiteSpace(pref.CustomPath) => Strings.F("ui_start_bar_save_to_path", ("path", pref.CustomPath)),
                _ => Strings.T("ui_start_bar_save_to_the_original_folder")
            };
        }
    }

    public string FilesSummaryList => Strings.ShortList(Files.Select(Path.GetFileName).Where(n => !string.IsNullOrEmpty(n)).Cast<string>().ToList());

    public string PasswordFileName { get => _passwordFileName; private set { _passwordFileName = value; OnPropertyChanged(); } }
    public string PasswordInput { get => _passwordInput; set { _passwordInput = value ?? ""; OnPropertyChanged(); } }
    public string PasswordError { get => _passwordError; private set { _passwordError = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasPasswordError)); } }
    public bool HasPasswordError => _passwordError.Length > 0;
    public bool CanSkipPassword { get => _canSkipPassword; private set { _canSkipPassword = value; OnPropertyChanged(); } }

    public async Task StartAsync()
    {
        if (_started || Files.Count == 0) return;
        _started = true;

        if (IsOfficeCommand(Command))
        {
            bool ready = await Task.Run(() => LibreOfficeSettingsController.IsOfficeCommandReady(Command));
            if (!ready)
            {
                State = CompactWindowState.MissingOfficeTool;
                return;
            }
        }

        // Option B: finish unprotected files first, then ask passwords at the end (except merge-pdf where order matters).
        string[] orderedFiles = await Task.Run(() => OrderAndCountProtectedFiles(Command, Files, out int openProtectedCount) is var ordered
            ? (ordered, openProtectedCount)
            : (Files.ToArray(), 0)) switch
        {
            var (arr, count) => SetSkipPolicy(arr, count)
        };

        var options = BuildDefaultOptions(Command);
        ConversionExecutionOutcome outcome = await Execution.RunAsync(
            Command,
            orderedFiles,
            options,
            PromptPasswordAsync,
            index =>
            {
                if (index >= 0 && index < orderedFiles.Length)
                {
                    CurrentFileName = Path.GetFileName(orderedFiles[index]);
                }
                OnPropertyChanged(nameof(FileCounterText));
                if (State == CompactWindowState.WaitingForEngine)
                {
                    State = CompactWindowState.Processing;
                }
            });

        ApplyCompletedOutcome(outcome);
    }

    private string[] SetSkipPolicy(string[] orderedFiles, int openProtectedCount)
    {
        Files = orderedFiles;
        // Only show "略過這個檔案" when 2 or more files need an open password (spec 4 / user decision).
        CanSkipPassword = !string.Equals(Command, "merge-pdf", StringComparison.OrdinalIgnoreCase) && openProtectedCount >= 2;
        return orderedFiles;
    }

    private static string[] OrderAndCountProtectedFiles(string command, IReadOnlyList<string> files, out int openProtectedCount)
    {
        openProtectedCount = 0;
        if (!files.Any(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)))
        {
            return files.ToArray();
        }

        var unprotected = new List<string>(files.Count);
        var protectedFiles = new List<string>();
        foreach (string file in files)
        {
            bool needsOpenPwd = false;
            try
            {
                needsOpenPwd = file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) &&
                               PdfEncryptionQuery.IsEncrypted(file) &&
                               PdfEncryptionQuery.NeedsOpenPassword(file);
            }
            catch { /* best effort */ }

            if (needsOpenPwd)
            {
                openProtectedCount++;
                protectedFiles.Add(file);
            }
            else
            {
                unprotected.Add(file);
            }
        }

        if (string.Equals(command, "merge-pdf", StringComparison.OrdinalIgnoreCase) || protectedFiles.Count == 0)
        {
            return files.ToArray();
        }

        unprotected.AddRange(protectedFiles);
        return unprotected.ToArray();
    }

    private void HandleProgressMessageChanged(string message)
    {
        if (IsOfficeWaitingMessage(message))
        {
            WaitingMessage = message;
            if (State != CompactWindowState.NeedsPassword)
            {
                State = CompactWindowState.WaitingForEngine;
            }
        }
        else if (State == CompactWindowState.WaitingForEngine)
        {
            State = CompactWindowState.Processing;
        }
    }

    private static bool IsOfficeWaitingMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        string pp = Localization.Format("status_office_waiting_engine", Strings.Language, ("engine", "PowerPoint"));
        string lo = Localization.Format("status_office_waiting_engine", Strings.Language, ("engine", "LibreOffice"));
        return string.Equals(message, pp, StringComparison.Ordinal) ||
               string.Equals(message, lo, StringComparison.Ordinal);
    }

    private Task<PasswordPromptResult> PromptPasswordAsync(int index, string file, bool isWrong, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<PasswordPromptResult>();
        ct.Register(() => Dispatcher.UIThread.Post(() => tcs.TrySetResult(PasswordPromptResult.Cancel)));
        Dispatcher.UIThread.Post(() =>
        {
            _passwordWait = tcs;
            PasswordFileName = Path.GetFileName(file);
            PasswordError = isWrong ? Strings.T("ui_password_wrong_password_try_again") : "";
            PasswordInput = "";
            State = CompactWindowState.NeedsPassword;
            PasswordPromptOpened?.Invoke(this, EventArgs.Empty);
        });
        return tcs.Task;
    }

    public void SubmitPassword()
    {
        if (PasswordInput.Length == 0) return;
        State = CompactWindowState.Processing;
        _passwordWait?.TrySetResult(PasswordPromptResult.FromPassword(PasswordInput));
    }

    public void SkipPassword()
    {
        State = CompactWindowState.Processing;
        _passwordWait?.TrySetResult(PasswordPromptResult.Skip);
    }

    public void Stop()
    {
        _passwordWait?.TrySetResult(PasswordPromptResult.Cancel);
        Execution.Stop();
    }

    public void OpenFullWindow() => OpenFullWindowRequested?.Invoke(this, EventArgs.Empty);

    public void OpenOutputFolder()
    {
        string dir = ConversionExecutionSession.ResolveOutputDirectory(null, false, Files.Count > 0 ? Files[0] : null);
        if (Directory.Exists(dir))
        {
            ExternalOpen.Path(dir);
        }
    }

    private void ApplyCompletedOutcome(ConversionExecutionOutcome outcome)
    {
        OnPropertyChanged(nameof(HasSucceededOutputs));
        if (outcome == ConversionExecutionOutcome.Succeeded)
        {
            State = CompactWindowState.Succeeded;
            SucceededAutoCloseRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (outcome == ConversionExecutionOutcome.HasSkipped)
        {
            var skipped = Execution.ResultItems.Where(r => r.IsSkipped).Select(r => r.FileName).ToList();
            FailureDetail = Strings.ShortList(skipped);
            State = CompactWindowState.HasSkipped;
            return;
        }

        var firstFailed = Execution.ResultItems.FirstOrDefault(r => !r.Succeeded && !r.IsSkipped);
        FailureDetail = firstFailed is not null
            ? $"{firstFailed.FileName}: {firstFailed.DetailText}"
            : Execution.ResultDetail;
        State = CompactWindowState.HasFailed;
    }

    private static bool IsOfficeCommand(string command) =>
        command.Equals("word2pdf", StringComparison.OrdinalIgnoreCase) ||
        command.Equals("excel2pdf", StringComparison.OrdinalIgnoreCase) ||
        command.Equals("ppt2pdf", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyDictionary<string, object> BuildDefaultOptions(string command)
    {
        var opts = new Dictionary<string, object>(StringComparer.Ordinal);
        if (IsOfficeCommand(command))
        {
            opts["office_engine"] = SettingsController.OfficeEngineValue;
        }
        return opts;
    }

    /// <summary>Populates a deterministic visual state for screenshot verification without running Core.</summary>
    internal void ApplyPreviewState(CompactWindowState previewState)
    {
        _started = true;
        string sampleName = Files.Count > 0 ? Path.GetFileName(Files[0]) : "sample.pdf";
        switch (previewState)
        {
            case CompactWindowState.Processing:
                Execution.ProgressPercent = 42;
                CurrentFileName = sampleName;
                break;
            case CompactWindowState.WaitingForEngine:
                Execution.ProgressPercent = 15;
                WaitingMessage = Localization.Format("status_office_waiting_engine", Strings.Language, ("engine", "PowerPoint"));
                break;
            case CompactWindowState.NeedsPassword:
                PasswordFileName = sampleName;
                CanSkipPassword = true;
                PasswordError = "";
                break;
            case CompactWindowState.Succeeded:
                Execution.ResultSummary = Strings.Count("ui_result_done_count", 3);
                break;
            case CompactWindowState.HasSkipped:
                Execution.ResultSummary = Strings.F("ui_result_summary_done_and_skipped", ("done", 2), ("skipped", 1));
                FailureDetail = sampleName;
                Execution.ResultItems.Clear();
                Execution.ResultItems.Add(new ExecutionResultItemViewModel("a.pdf", true, Strings.T("ui_result_done")));
                break;
            case CompactWindowState.HasFailed:
                Execution.ResultSummary = Strings.F("ui_result_done_some_failed", ("done", 2), ("failed", 1));
                FailureDetail = $"{sampleName}: {Strings.T("ui_result_not_completed")}";
                Execution.ResultItems.Clear();
                Execution.ResultItems.Add(new ExecutionResultItemViewModel("a.pdf", true, Strings.T("ui_result_done")));
                break;
            case CompactWindowState.MissingOfficeTool:
                break;
        }
        State = previewState;
        OnPropertyChanged(nameof(HasSucceededOutputs));
        OnPropertyChanged(nameof(FileCounterText));
    }

    // IConversionSession forwarding
    public bool IsRunning => Execution.IsRunning;
    public string? TaskId => Execution.TaskId;
    public int FileIndex => Execution.FileIndex;
    public int FileCount => Execution.FileCount;
    public double Percent => Execution.Percent;
    public int RemainingCount => Execution.RemainingCount;
    public bool CanPause => Execution.CanPause;
    public void RequestPause() => Execution.RequestPause();
    public event EventHandler? Changed { add => Execution.Changed += value; remove => Execution.Changed -= value; }
    public event EventHandler? Finished { add => Execution.Finished += value; remove => Execution.Finished -= value; }
}
