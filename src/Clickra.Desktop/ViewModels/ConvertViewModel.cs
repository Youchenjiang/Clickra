using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using Clickra.Core;
using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Crop.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Sys.HistoryTasks.Application;
using Clickra.Core.Modules.Sys.HistoryTasks.Presentation;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Shared;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

public enum ConvertWorkflowState
{
    DropZone,
    ActionCatalog,
    ActionPage,
    ManagingFiles,
    Executing,
    Completed
}

public sealed class FileItemViewModel(string path) : ViewModelBase
{
    public string Path { get; } = path;
    public string Name { get; } = System.IO.Path.GetFileName(path);
    /// <summary>True only for renaming, which works on folders themselves.</summary>
    public bool IsFolder { get; } = System.IO.Directory.Exists(path);
    public string Extension => IsFolder ? "" : System.IO.Path.GetExtension(Path).ToLowerInvariant();

    // ----- while running (spec 4.1: 能當場補救的問題不算失敗) -----
    private string _status = "";
    private bool _needsPassword;
    private string _passwordInput = "";
    private string _passwordError = "";
    private string _unlockText = Strings.T("ui_password_unlock_and_continue");
    private System.Threading.Tasks.TaskCompletionSource<PasswordPromptResult>? _passwordWait;

    public string StatusText { get => _status; set { _status = value; OnPropertyChanged(); } }
    public bool NeedsPassword { get => _needsPassword; private set { _needsPassword = value; OnPropertyChanged(); } }
    public string PasswordInput { get => _passwordInput; set { _passwordInput = value ?? ""; OnPropertyChanged(); } }
    public string PasswordError { get => _passwordError; private set { _passwordError = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasPasswordError)); } }
    public bool HasPasswordError => _passwordError.Length > 0;
    public string UnlockText { get => _unlockText; private set { _unlockText = value; OnPropertyChanged(); } }

    /// <summary>Shows the password field on this row and waits for 解鎖, 略過, or 停止.</summary>
    public System.Threading.Tasks.Task<PasswordPromptResult> AskPasswordAsync(bool wrong, string unlockText)
    {
        _passwordWait?.TrySetResult(PasswordPromptResult.Skip);
        _passwordWait = new System.Threading.Tasks.TaskCompletionSource<PasswordPromptResult>();
        UnlockText = unlockText;
        PasswordError = wrong ? Strings.T("ui_password_wrong_password_try_again") : "";
        PasswordInput = "";
        StatusText = Strings.T("ui_password_password_needed");
        NeedsPassword = true;
        return _passwordWait.Task;
    }

    public void SubmitPassword()
    {
        if (_passwordInput.Length == 0) return;
        NeedsPassword = false;
        StatusText = Strings.T("ui_run_processing");
        _passwordWait?.TrySetResult(PasswordPromptResult.FromPassword(_passwordInput));
    }

    public void SkipPassword()
    {
        NeedsPassword = false;
        StatusText = Strings.T("ui_result_skipped_needs_password");
        _passwordWait?.TrySetResult(PasswordPromptResult.Skip);
    }

    public void CancelAll()
    {
        NeedsPassword = false;
        StatusText = Strings.T("ui_run_stopped_2");
        _passwordWait?.TrySetResult(PasswordPromptResult.Cancel);
    }

    public string FileSizeText
    {
        get
        {
            try
            {
                var fi = new FileInfo(Path);
                if (!fi.Exists) return "";
                long bytes = fi.Length;
                if (bytes < 1024) return $"{bytes} B";
                if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
                return $"{bytes / (1024.0 * 1024.0):F1} MB";
            }
            catch
            {
                return "";
            }
        }
    }
}

public sealed class ActionItemViewModel : ViewModelBase
{
    public string Command { get; }
    public string Name { get; }
    public string ToolTip { get; }
    public string FullFeatureName { get; }
    public string SourceDomain { get; }
    public string ColorHex { get; }
    public string IconGeometry { get; }
    /// <summary>Official feature icon from assets/features (Assets/FeatureIcons.axaml).</summary>
    public Avalonia.Media.IImage? Icon => FeatureIcons.Get(Command);

    private bool _isSuggested;
    public string CardTip => HasUnavailableReason ? UnavailableReason : ToolTip;
    public bool IsEnabled { get; init; } = true;
    public string UnavailableReason { get; init; } = "";
    public bool HasUnavailableReason => !string.IsNullOrEmpty(UnavailableReason);
    public double CardOpacity => IsEnabled ? 1.0 : 0.48;
    public bool IsAvailable => IsEnabled;
    /// <summary>解密 when some files are protected: first and outlined.</summary>
    public bool IsSuggested { get => _isSuggested; set { _isSuggested = value; OnPropertyChanged(); } }

    private bool _isNew;

    /// <summary>An update added this action a short while ago and it was not used yet: the card carries a small mark.</summary>
    public bool IsNew
    {
        get => _isNew && IsEnabled;
        set
        {
            if (_isNew == value) return;
            _isNew = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SpokenName));
        }
    }

    /// <summary>What a screen reader says for the card, since it does not see the mark.</summary>
    public string SpokenName => IsNew ? Strings.List([Name, Strings.T("ui_catalog_new")]) : Name;

    public ActionItemViewModel(
        string command,
        string name,
        string toolTip,
        string fullFeatureName,
        string sourceDomain,
        string colorHex,
        string iconGeometry)
    {
        Command = command;
        Name = name;
        ToolTip = toolTip;
        FullFeatureName = fullFeatureName;
        SourceDomain = sourceDomain;
        ColorHex = colorHex;
        IconGeometry = iconGeometry;
    }
}

public sealed class ExecutionResultItemViewModel : ViewModelBase
{
    public string FileName { get; }
    public string FullPath { get; }
    public bool Succeeded { get; set; }
    public bool NeedsPassword { get; set; }
    public bool IsSkipped { get; set; }
    public bool HasNotice { get; set; }
    public string DetailText { get; set; }
    public string PasswordInput { get; set; } = "";

    public bool ShowSuccessIcon => Succeeded && !IsSkipped;
    public bool ShowFailedIcon => !Succeeded && !IsSkipped;

    public ExecutionResultItemViewModel(string path, bool succeeded, string detail = "", bool needsPassword = false, bool isSkipped = false, bool hasNotice = false)
    {
        FullPath = path;
        FileName = System.IO.Path.GetFileName(path);
        Succeeded = succeeded;
        DetailText = detail;
        NeedsPassword = needsPassword;
        IsSkipped = isSkipped;
        HasNotice = hasNotice;
    }
}

/// <summary>A row of 最近處理 was pressed: History opens with that task expanded (spec 4.1).</summary>
public sealed class ShowTaskEventArgs(string taskId) : EventArgs
{
    public string TaskId { get; } = taskId;
}

public sealed class ConvertViewModel : HistoryRowHostBase, IConversionSession, IPrintOptionsHost
{
    private const string ImageDomain = "image";
    private const string TextDomain = "text";
    private const string ImageFormatPrefix = "img-to-";

    private readonly ConvertWorkspaceController _workspace = new();
    private readonly ConversionJobQueue _queue = new();
    private readonly Dictionary<Guid, Task> _runningJobTasks = [];
    private readonly Action<TimeSpan, Action> _scheduleAutoDismiss;
    private readonly Func<IConversionExecutionBackend>? _createExecutionBackend;
    private readonly DesktopServices _services;
    private ConvertWorkflowState _state = ConvertWorkflowState.DropZone;
    private ActionItemViewModel? _selectedAction;
    private Guid? _inspectedJobId;
    private string _customOutputPath = "";
    private bool _isCustomOutput;

    private ConversionExecutionSession _execution = null!;
    public ConversionExecutionSession Execution => _execution;

    public ObservableCollection<FileItemViewModel> SelectedFiles { get; } = [];
    public ObservableCollection<ActionItemViewModel> AvailableActions { get; } = [];
    public ObservableCollection<ExecutionResultItemViewModel> ResultItems => Execution.ResultItems;
    public ObservableCollection<HistoryRowViewModel> RecentItems { get; } = [];
    public ObservableCollection<ConversionJobItemViewModel> QueueItems { get; } = [];

    /// <summary>Raised when a 最近處理 row is pressed.</summary>
    public event EventHandler<ShowTaskEventArgs>? ShowTaskRequested;
    public event EventHandler? QueueChanged;

    // ----- the running conversion (IConversionSession) -----
    public event EventHandler? Changed;
    public event EventHandler? Finished;

    public bool HasQueueItems => QueueItems.Count > 0;
    public bool HasActiveQueueJobs => _queue.Jobs.Any(j =>
        j.State is ConversionJobState.Running or ConversionJobState.Queued or ConversionJobState.PausedYielded or ConversionJobState.NeedsAttention);
    public string DropZoneTitle => HasActiveQueueJobs ? Strings.T("ui_start_which_more_files") : Strings.T("ui_start_which_files");
    public string QueueSectionTitle => HasActiveQueueJobs ? Strings.T("ui_queue_in_progress") : Strings.T("ui_queue_just_finished");

    private const string QueueParamRunning = "running";
    private const string QueueParamQueued = "queued";

    public string QueueHeaderSummary
    {
        get
        {
            if (!HasActiveQueueJobs) return "";
            int running = _queue.RunningCount;
            int queued = _queue.QueuedCount;
            if (running == 1 && queued > 0)
                return Strings.F("ui_queue_header_single_running_and_queued", (QueueParamRunning, running), (QueueParamQueued, queued));
            if (running > 1 && queued > 0)
                return Strings.F("ui_queue_header_running_and_queued", (QueueParamRunning, running), (QueueParamQueued, queued));
            if (running > 0)
                return Strings.F("ui_queue_header_running_only", (QueueParamRunning, running));
            if (queued > 0)
                return Strings.F("ui_queue_header_queued_only", (QueueParamQueued, queued));
            return "";
        }
    }

    public bool HasOtherActiveJobs => !string.IsNullOrEmpty(OtherActiveJobsSummary);

    public string OtherActiveJobsSummary
    {
        get
        {
            int otherRunning = _queue.Jobs.Count(j => j.State == ConversionJobState.Running && j.Id != _inspectedJobId);
            int otherQueued = _queue.Jobs.Count(j => j.State is ConversionJobState.Queued or ConversionJobState.PausedYielded && j.Id != _inspectedJobId);
            if (otherRunning > 0 && otherQueued > 0)
                return Strings.F("ui_queue_other_running_and_queued", (QueueParamRunning, otherRunning), (QueueParamQueued, otherQueued));
            if (otherRunning > 0)
                return Strings.F("ui_queue_other_running_only", (QueueParamRunning, otherRunning));
            if (otherQueued > 0)
                return Strings.F("ui_queue_other_queued_only", (QueueParamQueued, otherQueued));
            return "";
        }
    }

    public bool IsRunning => HasActiveQueueJobs || _execution.IsRunning;
    public int ActiveJobCount =>
        _queue.Jobs.Count(j =>
            j.State is ConversionJobState.Running or ConversionJobState.Queued or ConversionJobState.PausedYielded or ConversionJobState.NeedsAttention) +
        (_execution.IsRunning && QueueItems.All(q => q.Session != _execution) ? 1 : 0);
    public string? TaskId => Execution.TaskId;
    public int FileIndex => Execution.FileIndex;
    public int FileCount => Execution.FileCount;
    public double Percent => Execution.Percent;
    public int RemainingCount => Execution.RemainingCount;
    public bool CanPause => Execution.CanPause;

    public void RequestPause() => Execution.RequestPause();

    public void Stop()
    {
        foreach (ConversionJobItemViewModel queued in QueueItems.Where(q => q.Entry.State == ConversionJobState.Queued).ToList())
        {
            TryRemoveQueuedItem(queued);
        }
        foreach (ConversionJobItemViewModel paused in QueueItems.Where(q => q.Entry.State == ConversionJobState.PausedYielded).ToList())
        {
            StopQueueItem(paused);
        }
        foreach (ConversionJobItemViewModel active in QueueItems.Where(q => q.Entry.State is ConversionJobState.Running or ConversionJobState.NeedsAttention).ToList())
        {
            active.Session.Stop();
        }
        if (QueueItems.Count == 0)
        {
            CancelConversion();
        }
        RefreshQueueUiState();
    }

    private void TryRemoveQueuedItem(ConversionJobItemViewModel queued)
    {
        if (_queue.Remove(queued.Id))
        {
            QueueItems.Remove(queued);
        }
    }

    private const string PrintPdfCommand = "print-pdf";

    public ConvertViewModel(
        ConversionExecutionSession? sharedExecution = null,
        Action<TimeSpan, Action>? scheduleAutoDismiss = null,
        Func<IConversionExecutionBackend>? createExecutionBackend = null,
        DesktopServices? services = null)
        : base((services ?? DesktopServices.Default).External)
    {
        _services = services ?? DesktopServices.Default;
        Options = new ActionOptionsViewModel(_services.Printers);
        _scheduleAutoDismiss = scheduleAutoDismiss ?? ((delay, callback) => DispatcherTimer.RunOnce(callback, delay));
        _createExecutionBackend = createExecutionBackend;
        IsBusy = () => false;
        SetActiveSession(sharedExecution ?? new ConversionExecutionSession(_createExecutionBackend));
        Options.PropertyChanged += OnOptionsPropertyChanged;
        PrintPreview.PropertyChanged += OnPrintPreviewPropertyChanged;
        Split.Zoom.PropertyChanged += OnZoomPropertyChanged;
        PrintPreview.Zoom.PropertyChanged += OnZoomPropertyChanged;
        Split.PropertyChanged += OnSplitPropertyChanged;
        Crop.PropertyChanged += OnCropPropertyChanged;
        Order.PropertyChanged += OnOrderPropertyChanged;
        Rename.PropertyChanged += OnRenamePropertyChanged;
        RefreshRecentHistory();
    }

    private void SetActiveSession(ConversionExecutionSession session)
    {
        if (ReferenceEquals(_execution, session)) return;

        if (_execution is not null)
        {
            _execution.Changed -= OnSessionChanged;
            _execution.Finished -= OnSessionFinished;
            _execution.PropertyChanged -= OnSessionPropertyChanged;
        }

        _execution = session;
        _execution.Changed += OnSessionChanged;
        _execution.Finished += OnSessionFinished;
        _execution.PropertyChanged += OnSessionPropertyChanged;

        NotifyActiveSessionChanged();
    }

    private void OnSessionChanged(object? sender, EventArgs e) => Changed?.Invoke(this, e);

    private void OnSessionFinished(object? sender, EventArgs e)
    {
        if (!HasActiveQueueJobs)
        {
            Finished?.Invoke(this, e);
        }
    }

    private void OnSessionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ConversionExecutionSession.ProgressPercent)
            or nameof(ConversionExecutionSession.ProgressMessage)
            or nameof(ConversionExecutionSession.ResultSummary)
            or nameof(ConversionExecutionSession.ResultDetail)
            or nameof(ConversionExecutionSession.HasResultDetail)
            or nameof(ConversionExecutionSession.HasSkippedResults))
        {
            OnPropertyChanged(e.PropertyName);
        }
    }

    private void NotifyActiveSessionChanged()
    {
        OnPropertyChanged(nameof(Execution));
        OnPropertyChanged(nameof(ResultItems));
        OnPropertyChanged(nameof(TaskId));
        OnPropertyChanged(nameof(FileIndex));
        OnPropertyChanged(nameof(FileCount));
        OnPropertyChanged(nameof(Percent));
        OnPropertyChanged(nameof(RemainingCount));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ProgressMessage));
        OnPropertyChanged(nameof(ResultSummary));
        OnPropertyChanged(nameof(ResultDetail));
        OnPropertyChanged(nameof(HasResultDetail));
        OnPropertyChanged(nameof(HasSkippedResults));
    }

    private void OnOptionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsPrintAction && IsPreviewAffectingProperty(e.PropertyName))
        {
            PrintPreview.Update(SelectedFiles.Select(f => f.Path).ToList(), Options);
        }
        if (e.PropertyName is "" or nameof(ActionOptionsViewModel.IsReady) or nameof(ActionOptionsViewModel.BlockingText)
            or nameof(ActionOptionsViewModel.TurnIndex))
        {
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(StartButtonText));
        }
    }

    private void OnPrintPreviewPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is "" or nameof(PrintPreviewViewModel.CanPrint) or nameof(PrintPreviewViewModel.BlockingText))
        {
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(StartButtonText));
        }
    }

    private void OnZoomPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ZoomPreviewViewModel.IsOpen))
        {
            OnPropertyChanged(nameof(IsZoomPreviewOpen));
            OnPropertyChanged(nameof(ActiveZoomPreview));
        }
    }

    private void OnSplitPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is "" or nameof(SplitWorkspaceViewModel.IsReady) or nameof(SplitWorkspaceViewModel.StartText))
        {
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(StartButtonText));
        }
    }

    private void OnCropPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is "" or nameof(CropWorkspaceViewModel.IsReady) or nameof(CropWorkspaceViewModel.StartText))
        {
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(StartButtonText));
        }
    }

    private void OnOrderPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OrderWorkspaceViewModel.HasOutputName))
        {
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(StartButtonText));
        }
    }

    private void OnRenamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RenameWorkspaceViewModel.CanRename) or nameof(RenameWorkspaceViewModel.RenameButtonText))
        {
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(StartButtonText));
        }
    }

    private static bool IsPreviewAffectingProperty(string? propertyName) =>
        propertyName is ""
            or nameof(ActionOptionsViewModel.IsLoadingPrinters)
            or nameof(ActionOptionsViewModel.PrintPages)
            or nameof(ActionOptionsViewModel.Copies)
            or nameof(ActionOptionsViewModel.PaperIndex)
            or nameof(ActionOptionsViewModel.OrientationIndex)
            or nameof(ActionOptionsViewModel.DuplexIndex)
            or nameof(ActionOptionsViewModel.CanDuplex)
            or nameof(ActionOptionsViewModel.PagesPerSheetIndex)
            or nameof(ActionOptionsViewModel.PagesPerSheet)
            or nameof(ActionOptionsViewModel.PageOrderIndex)
            or nameof(ActionOptionsViewModel.PageOrder)
            or nameof(ActionOptionsViewModel.PageBorder)
            or nameof(ActionOptionsViewModel.ScaleModeIndex)
            or nameof(ActionOptionsViewModel.ScaleMode)
            or nameof(ActionOptionsViewModel.ScalePercent)
            or nameof(ActionOptionsViewModel.ColorModeIndex)
            or nameof(ActionOptionsViewModel.Grayscale)
            or nameof(ActionOptionsViewModel.DarkenText)
            or nameof(ActionOptionsViewModel.Collate);

    public ConvertWorkflowState State
    {
        get => _state;
        private set
        {
            if (_state == value) return;
            _state = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDropZone));
            OnPropertyChanged(nameof(HasFiles));
            OnPropertyChanged(nameof(IsActionCatalog));
            OnPropertyChanged(nameof(IsActionPage));
            OnPropertyChanged(nameof(IsManagingFiles));
            OnPropertyChanged(nameof(IsExecuting));
            OnPropertyChanged(nameof(IsCompleted));
            OnPropertyChanged(nameof(CanStart));
        }
    }

    public bool IsDropZone => State == ConvertWorkflowState.DropZone;
    public bool HasFiles => State != ConvertWorkflowState.DropZone;
    public bool IsActionCatalog => State == ConvertWorkflowState.ActionCatalog;
    public bool IsActionPage => State == ConvertWorkflowState.ActionPage;
    public bool IsManagingFiles => State == ConvertWorkflowState.ManagingFiles;
    public bool IsExecuting => State == ConvertWorkflowState.Executing;
    public bool IsCompleted => State == ConvertWorkflowState.Completed;

    public ActionItemViewModel? SelectedAction
    {
        get => _selectedAction;
        set
        {
            if (ReferenceEquals(_selectedAction, value)) return;
            _selectedAction = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StartButtonText));
            OnPropertyChanged(nameof(IsRenameAction));
            OnPropertyChanged(nameof(IsOptionsAction));
            OnPropertyChanged(nameof(IsNonPrintOptionsAction));
            OnPropertyChanged(nameof(IsOrderAction));
            OnPropertyChanged(nameof(IsSplitAction));
            OnPropertyChanged(nameof(IsCropAction));
            OnPropertyChanged(nameof(ShowsOutputLocation));
            OnPropertyChanged(nameof(CanStart));
        }
    }

    public string StartButtonText => GetStartButtonText();

    private string GetStartButtonText()
    {
        if (IsRenameAction) return Rename.RenameButtonText;
        if (IsOrderAction && !Order.HasOutputName) return Strings.T("ui_start_bar_enter_a_file_name_first");
        if (IsSplitAction)
        {
            return Split.BlockingText.Length > 0 ? Split.BlockingText : Split.StartText;
        }
        if (IsCropAction) return Crop.StartText;
        if (Options.IsTurn && SelectedAction is { } turn) return Strings.T(ConvertCommandRegistry.GetLabelKey(Options.ResolveCommand(turn.Command)));
        if (Options.BlockingText.Length > 0) return Options.BlockingText;
        if (IsPrintAction && !PrintPreview.CanPrint && !string.IsNullOrEmpty(PrintPreview.BlockingText)) return PrintPreview.BlockingText;
        return SelectedAction is not null ? Strings.F("ui_start_bar_start_action", ("action", SelectedAction.Name)) : Strings.T("ui_start_bar_start");
    }

    /// <summary>The options card of the open action (spec 4.9).</summary>
    public ActionOptionsViewModel Options { get; }
    ActionOptionsViewModel? IPrintOptionsHost.Options => Options;

    /// <summary>Print preview layout and sheet planning (spec 4.9, print_preview_plan.md).</summary>
    public PrintPreviewViewModel PrintPreview { get; } = new();
    public bool IsPrintAction => string.Equals(SelectedAction?.Command, PrintPdfCommand, StringComparison.OrdinalIgnoreCase);

    public bool IsZoomPreviewOpen => (IsSplitAction && Split.IsPreviewOpen) || (IsPrintAction && PrintPreview.IsPreviewOpen);
    public ZoomPreviewViewModel? ActiveZoomPreview
    {
        get
        {
            if (IsSplitAction && Split.IsPreviewOpen)
            {
                return Split.Zoom;
            }
            if (IsPrintAction && PrintPreview.IsPreviewOpen)
            {
                return PrintPreview.Zoom;
            }
            return null;
        }
    }

    public bool CanStart => SelectedAction is not null && _workspace.CanStart &&
                            (!IsRenameAction || Rename.CanRename) && (!IsOrderAction || Order.HasOutputName) && (!IsSplitAction || Split.IsReady) &&
                            (!IsCropAction || Crop.IsReady) && Options.IsReady &&
                            (!IsPrintAction || PrintPreview.CanPrint);

    /// <summary>批次重新命名 has its own workspace instead of an options card (spec 4.6).</summary>
    public RenameWorkspaceViewModel Rename { get; } = new();
    public bool IsRenameAction => string.Equals(SelectedAction?.Command, ConvertWorkspaceController.BatchRenameCommand, StringComparison.OrdinalIgnoreCase);
    public bool IsOptionsAction => SelectedAction is not null && !IsRenameAction && !IsOrderAction && !IsSplitAction && !IsCropAction;
    public bool IsNonPrintOptionsAction => IsOptionsAction && !Options.IsPrint;

    /// <summary>PDF 分割: page thumbnails and cut points (spec 4.6).</summary>
    public SplitWorkspaceViewModel Split { get; } = new();
    public bool IsSplitAction => SelectedAction?.Command == "split-pdf";

    /// <summary>裁切圖片: the picture with a frame around the part to keep.</summary>
    public CropWorkspaceViewModel Crop { get; } = new();
    public bool IsCropAction => SelectedAction?.Command == ImageCropUseCase.CommandName;
    /// <summary>Printing and renaming produce no new file, so the page has no 「存到…」 line.</summary>
    public bool ShowsOutputLocation => SelectedAction is not null && !IsRenameAction && SelectedAction.Command != PrintPdfCommand;

    /// <summary>合併與拼接: the order list workspace (spec 4.6).</summary>
    public OrderWorkspaceViewModel Order { get; } = new();
    public bool IsOrderAction => SelectedAction?.Command is "merge-pdf" or "img-merge" or "img-stitch";

    public string FileSummaryHeader => BuildFileSummaryHeader();

    private string BuildFileSummaryHeader()
    {
        int count = SelectedFiles.Count;
        if (count == 0) return "";
        if (SelectedFiles.Any(f => f.IsFolder)) return RenameWording.Selected(SelectedFiles.Select(f => f.Path).ToList());
        string? key = PrimaryDomain switch
        {
            "pdf" => "ui_files_count_pdf",
            "word" => "ui_files_count_word",
            "excel" => "ui_files_count_excel",
            "ppt" => "ui_files_count_ppt",
            "markdown" => "ui_files_count_markdown",
            ImageDomain => "ui_files_count_images",
            TextDomain => "ui_files_count_text",
            _ => null
        };
        if (key is not null) return Strings.Count(key, count);
        // 「2 個影片」 when every file is one kind Clickra knows by name, else 「3 個檔案」.
        var kinds = SelectedFiles.Select(f => KindOf(f.Extension)).Distinct().ToList();
        return kinds.Count == 1 && kinds[0] is not null
            ? Strings.Count("ui_files_count_kind", count, ("kind", kinds[0]!))
            : Strings.Count("ui_files_count_files", count);
    }

    public string FileSummarySubtext
    {
        get
        {
            if (SelectedFiles.Count == 0) return "";
            if (SelectedFiles.Count == 1) return SelectedFiles[0].Name;
            return SelectedFiles.Count > 3
                ? Strings.F("ui_list_and_more", ("names", Strings.List(SelectedFiles.Take(3).Select(f => f.Name))))
                : Strings.List(SelectedFiles.Select(f => f.Name));
        }
    }

    public string PrimaryDomain
    {
        get
        {
            if (SelectedFiles.Count == 0) return "file";
            // Mixed types (PDF + 圖片) are just 「N 個檔案」, not named after the first file.
            string? firstDomain = null;
            foreach (var f in SelectedFiles)
            {
                var domain = DomainOf(f.Extension);
                if (firstDomain is null)
                {
                    firstDomain = domain;
                }
                else if (firstDomain != domain)
                {
                    return "file";
                }
            }
            return firstDomain ?? "file";
        }
    }

    private static string DomainOf(string ext) => ext switch
    {
        ".pdf" => "pdf",
        ".doc" or ".docx" => "word",
        ".xls" or ".xlsx" => "excel",
        ".ppt" or ".pptx" => "ppt",
        ".md" or ".markdown" => "markdown",
        ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" => ImageDomain,
        ".heic" or ".heif" or ".hif" or ".tiff" or ".tif" =>
            Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform() ==
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows
                ? ImageDomain
                : "file",
        _ when ConvertCommandMetadata.GetAllowedExtensionsByType(TextDomain).Contains(ext) => TextDomain,
        _ => "file",
    };

    public string PrimaryDomainColor => PrimaryDomain switch
    {
        "word" => "#0078D4",
        "excel" => "#107C41",
        "ppt" => "#D83B01",
        "markdown" => "#6048A4",
        ImageDomain => "#00828C",
        "pdf" => "#475569",
        _ => "#5C5C5C"
    };

    public double ProgressPercent
    {
        get => Execution.ProgressPercent;
        set => Execution.ProgressPercent = value;
    }

    public string ProgressMessage
    {
        get => Execution.ProgressMessage;
        set => Execution.ProgressMessage = value;
    }

    public string ResultSummary
    {
        get => Execution.ResultSummary;
        set => Execution.ResultSummary = value;
    }

    public string ResultDetail => Execution.ResultDetail;
    public bool HasResultDetail => Execution.HasResultDetail;
    public bool HasSkippedResults => Execution.HasSkippedResults;



    public string CustomOutputPath
    {
        get => _customOutputPath;
        set
        {
            _customOutputPath = value;
            _isCustomOutput = !string.IsNullOrWhiteSpace(value);
            OnPropertyChanged();
        }
    }



    public string OutputSummaryText
    {
        get
        {
            if (_isCustomOutput && !string.IsNullOrWhiteSpace(_customOutputPath))
                return Strings.F("ui_start_bar_save_this_time", ("path", TruncatePath(_customOutputPath)));

            var pref = SettingsController.OutputDirectory;
            return pref.Kind switch
            {
                OutputDirectoryKind.Desktop => Strings.T("ui_start_bar_save_to_desktop"),
                OutputDirectoryKind.Downloads => Strings.T("ui_start_bar_save_to_downloads"),
                OutputDirectoryKind.Custom when !string.IsNullOrWhiteSpace(pref.CustomPath) => Strings.F("ui_start_bar_save_to_path", ("path", TruncatePath(pref.CustomPath))),
                _ => Strings.T("ui_start_bar_save_to_the_original_folder")
            };
        }
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        var nonEmpty = paths.Where(p => !string.IsNullOrWhiteSpace(p));
        AddItems(ExpandFolders(nonEmpty).ToList());
    }

    /// <summary>Adds paths as they are. Only renaming takes a folder; it then stands for itself.</summary>
    private void AddItems(IReadOnlyList<string> validPaths)
    {
        if (validPaths.Count == 0) return;

        if (State is ConvertWorkflowState.Executing or ConvertWorkflowState.Completed)
        {
            ClearInputWorkspace();
        }

        _workspace.AddFiles(validPaths);
        SyncFilesFromWorkspace();
        UpdateAvailableActions();
        State = ConvertWorkflowState.ActionCatalog;
        RefreshProtection();
        _services.Printers.WarmUp();
    }

    public void RemoveFile(string path)
    {
        var remaining = SelectedFiles.Where(f => !string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)).Select(f => f.Path).ToList();
        _workspace.ReplaceFiles(remaining);
        SyncFilesFromWorkspace();
        if (SelectedFiles.Count == 0)
        {
            ResetToStart();
        }
        else
        {
            UpdateAvailableActions();
        }
    }

    public void ToggleManageFiles()
    {
        if (State == ConvertWorkflowState.ManagingFiles)
        {
            State = SelectedAction is not null ? ConvertWorkflowState.ActionPage : ConvertWorkflowState.ActionCatalog;
        }
        else if (HasFiles && !IsExecuting && !IsCompleted)
        {
            State = ConvertWorkflowState.ManagingFiles;
        }
    }

    public void SelectAction(ActionItemViewModel action)
    {
        if (!action.IsEnabled) return;

        // 轉換格式 is one card for the five img-to-* commands: select one that fits these files (a PNG
        // cannot be converted to PNG); the options card picks the real target.
        string selectCommand = action.Command.StartsWith(ImageFormatPrefix, StringComparison.OrdinalIgnoreCase)
            ? Clickra.Shared.ContextMenuVisibility.ImageFormatCommands.FirstOrDefault(_workspace.IsCommandCompatible) ?? action.Command
            : action.Command;
        if (!_workspace.TrySelectCommand(selectCommand)) return;

        // Transition immediately so user experiences zero perceived navigation latency
        SelectedAction = action;
        State = ConvertWorkflowState.ActionPage;

        if (string.Equals(action.Command, ConvertWorkspaceController.BatchRenameCommand, StringComparison.OrdinalIgnoreCase))
            Rename.SetFiles(SelectedFiles.Select(f => f.Path));
        Options.Reset(action.Command);
        if (action.Command == DecryptCommand)
        {
            Options.DecryptNeedsPassword = ProtectedNeedsPassword;
            Options.DecryptSingleFile = (HasProtectedPdf ? GetProtectedFiles().Count : SelectedFiles.Count) <= 1;
        }
        if (action.Command is "merge-pdf" or "img-merge" or "img-stitch")
            Order.SetFiles(action.Command, SelectedFiles.Select(f => f.Path));
        if (action.Command == "split-pdf")
            Split.SetFiles(SelectedFiles.Select(f => f.Path).ToList());
        if (action.Command == ImageCropUseCase.CommandName)
            Crop.SetFiles(SelectedFiles.Select(f => f.Path).ToList());
        Options.CanFlip = CanFlipFiles;
        if (action.Command == PrintPdfCommand)
            PrintPreview.Update(SelectedFiles.Select(f => f.Path).ToList(), Options);
        Options.SetAllowedImageFormats(_workspace.IsCommandCompatible);
    }

    public void BackToCatalog()
    {
        SelectedAction = null;
        State = ConvertWorkflowState.ActionCatalog;
    }

    private void ClearInputWorkspace()
    {
        if (_inspectedJobId is { } id)
        {
            ConversionJobItemViewModel? item = QueueItems.FirstOrDefault(j => j.Id == id);
            if (item is not null && item.IsCompleted)
            {
                QueueItems.Remove(item);
                _queue.RemoveCompleted(id);
            }
        }
        Crop.Close();
        _workspace.ClearFiles();
        _protectionCts?.Cancel();
        _protection.Clear();
        SelectedFiles.Clear();
        AvailableActions.Clear();
        SelectedAction = null;
        _inspectedJobId = null;
    }

    public void ReturnToHomeFromDetail()
    {
        ClearInputWorkspace();
        State = ConvertWorkflowState.DropZone;
        RefreshQueueUiState();
        RefreshRecentHistory();
    }

    public void ResetToStart()
    {
        if (_inspectedJobId is { } id)
        {
            ConversionJobItemViewModel? item = QueueItems.FirstOrDefault(j => j.Id == id);
            if (item is not null && item.IsCompleted)
            {
                QueueItems.Remove(item);
                _queue.RemoveCompleted(id);
            }
        }
        ClearInputWorkspace();
        if (!HasActiveQueueJobs)
        {
            Execution.Reset();
        }
        State = ConvertWorkflowState.DropZone;
        RefreshQueueUiState();
        RefreshRecentHistory();
    }

    public void InspectQueueItem(ConversionJobItemViewModel item)
    {
        _inspectedJobId = item.Id;
        _workspace.ReplaceFiles(item.Entry.Spec.Files);
        SelectedFiles.Clear();
        foreach (FileItemViewModel step in item.FileSteps)
        {
            SelectedFiles.Add(step);
        }
        SelectedAction = item.Action;
        SetActiveSession(item.Session);
        OnPropertyChanged(nameof(FileSummaryHeader));
        OnPropertyChanged(nameof(FileSummarySubtext));
        OnPropertyChanged(nameof(PrimaryDomain));
        OnPropertyChanged(nameof(PrimaryDomainColor));
        State = item.IsCompleted ? ConvertWorkflowState.Completed : ConvertWorkflowState.Executing;
        RefreshQueueUiState();
    }

    /// <summary>Enter in the 解密 PDF password box: the same as 開始, which does nothing while it is not ready.</summary>
    public Task StartFromPasswordAsync() => StartConversionAsync();

    private IEnumerable<string> GetFilesToRun()
    {
        if (IsOrderAction) return Order.GetOrderedFiles();
        return IsCropAction ? Crop.GetFiles() : SelectedFiles.Select(f => f.Path);
    }

    /// <summary>
    /// Runs the selected action. <paramref name="existingTaskId"/> and <paramref name="resumeStartIndex"/>
    /// continue a parked task (▶ 繼續) from the first file that was not done.
    /// </summary>
    public async Task StartConversionAsync(string? existingTaskId = null, int resumeStartIndex = 0)
    {
        if (SelectedAction is null || !CanStart) return;

        var files = GetFilesToRun().ToArray();
        var (command, options, renamed) = ResolveExecutionParameters(SelectedAction.Command);
        ActionItemViewModel action = SelectedAction;
        var fileSteps = files.Select(f => new FileItemViewModel(f)).ToList();
        string header = FileSummaryHeader;
        string subtext = FileSummarySubtext;
        string domainColor = PrimaryDomainColor;
        string outputDir = ResolveOutputDirectory();

        var toolKinds = Clickra.Core.Application.ConvertCommandRegistry.ResolveEffectiveToolKinds(
            command,
            files,
            SettingsController.OfficeEngine.ToString(),
            SettingsController.LibreOfficeRemovalPendingRestart,
            SettingsController.LibreOfficePath);

        string filesSummary = files.Length == 1
            ? Path.GetFileName(files[0])
            : Strings.F("ui_queue_files_summary", ("name", Path.GetFileName(files[0])), ("count", files.Length));

        var spec = new ConversionJobSpec(command, filesSummary, files, options, renamed, toolKinds, outputDir);
        var session = new ConversionExecutionSession(_createExecutionBackend);
        ConversionJobEntry entry = _queue.Enqueue(spec);
        entry.NextFileIndex = resumeStartIndex;

        HashSet<string> openPasswordFiles = files
            .Where(f => ProtectionOf(f) == PdfProtection.OpenPassword)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var jobItem = new ConversionJobItemViewModel(
            entry,
            session,
            new ConversionJobItemPresentation(action, fileSteps, header, subtext, domainColor),
            new ConversionJobItemCallbacks(
                InspectQueueItem,
                StopQueueItem,
                _ => OpenJobOutputDirectory(outputDir),
                PrioritizeQueueItem,
                RemoveQueueItem))
        {
            PreservedTaskId = existingTaskId,
            OpenPasswordFiles = openPasswordFiles,
        };

        session.Changed += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            jobItem.Refresh();
            RefreshQueueUiState();
        });
        session.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(jobItem.Refresh);

        QueueItems.Add(jobItem);

        int activeCount = _queue.Jobs.Count(j =>
            j.State is ConversionJobState.Running or ConversionJobState.Queued or ConversionJobState.PausedYielded or ConversionJobState.NeedsAttention);

        if (activeCount <= 1)
        {
            _inspectedJobId = entry.Id;
            SelectedFiles.Clear();
            foreach (FileItemViewModel step in fileSteps) SelectedFiles.Add(step);
            SetActiveSession(session);
            State = ConvertWorkflowState.Executing;
            MarkFileSteps(fileSteps, files, resumeStartIndex);
        }
        else
        {
            ReturnToHomeFromDetail();
        }

        _services.NewFeatures.MarkUsed(action.Command);
        ShowNewMarks();
        RefreshQueueUiState();
        StartScheduledJobs(entry.Id, existingTaskId, resumeStartIndex);
        await Task.CompletedTask;
    }

    private void StartScheduledJobs(Guid? initialJobId = null, string? initialTaskId = null, int initialResumeIndex = 0)
    {
        foreach (ConversionJobEntry entry in _queue.Jobs.Where(j => j.State == ConversionJobState.Running).ToList())
        {
            if (_runningJobTasks.ContainsKey(entry.Id)) continue;
            ConversionJobItemViewModel? item = QueueItems.FirstOrDefault(q => q.Id == entry.Id);
            if (item is null) continue;

            string? taskId = entry.Id == initialJobId ? initialTaskId : item.PreservedTaskId;
            int resumeIndex = entry.Id == initialJobId ? initialResumeIndex : entry.NextFileIndex;
            Task runTask = RunJobAsync(item, taskId, resumeIndex);
            _runningJobTasks[entry.Id] = runTask;
        }
        RefreshQueueUiState();
    }

    private async Task RunJobAsync(ConversionJobItemViewModel item, string? existingTaskId, int resumeStartIndex)
    {
        string[] files = item.Entry.Spec.Files as string[] ?? item.Entry.Spec.Files.ToArray();
        try
        {
            MarkFileSteps(item.FileSteps, files, resumeStartIndex);
            ConversionExecutionOutcome outcome = await item.Session.RunAsync(
                item.Entry.Spec.Command,
                files,
                item.Entry.Spec.Options,
                (idx, file, isWrong, ct) => PromptJobPasswordResultAsync(item, idx, file, isWrong, ct),
                new ConversionRunOptions(
                    OnFileStarting: index =>
                    {
                        item.Entry.NextFileIndex = index;
                        MarkFileSteps(item.FileSteps, files, index);
                        item.Refresh();
                    },
                    HadOpenPassword: file => item.OpenPasswordFiles.Contains(file),
                    Renamed: item.Entry.Spec.RenamedMap is Dictionary<string, string> dict
                        ? dict
                        : item.Entry.Spec.RenamedMap?.ToDictionary(k => k.Key, v => v.Value, StringComparer.OrdinalIgnoreCase),
                    ExistingTaskId: existingTaskId,
                    ResumeStartIndex: resumeStartIndex,
                    OutputOverride: item.Entry.Spec.OutputDirectory));

            if (outcome == ConversionExecutionOutcome.Parked)
            {
                item.PreservedTaskId = item.Session.TaskId ?? item.PreservedTaskId;
                _queue.MarkYielded(item.Id, item.Session.ParkedAt);
            }
            else if (outcome == ConversionExecutionOutcome.Stopped)
            {
                _queue.MarkStopped(item.Id);
            }
            else
            {
                _queue.MarkCompleted(item.Id, outcome == ConversionExecutionOutcome.Succeeded);
                if (outcome == ConversionExecutionOutcome.Succeeded)
                {
                    _scheduleAutoDismiss(TimeSpan.FromSeconds(10), () => DismissCompletedQueueItem(item.Id));
                }
            }

            if (_inspectedJobId == item.Id && State == ConvertWorkflowState.Executing && item.IsCompleted)
            {
                State = ConvertWorkflowState.Completed;
            }
        }
        finally
        {
            _runningJobTasks.Remove(item.Id);
            foreach (ConversionJobItemViewModel q in QueueItems) q.Refresh();
            RefreshQueueUiState();
            RefreshRecentHistory();
            StartScheduledJobs();
            if (!HasActiveQueueJobs)
            {
                Finished?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void DismissCompletedQueueItem(Guid jobId)
    {
        ConversionJobItemViewModel? item = QueueItems.FirstOrDefault(j => j.Id == jobId);
        if (item is null || !item.IsCompleted || !item.Entry.Succeeded || item.Entry.StoppedByUser) return;
        QueueItems.Remove(item);
        _queue.RemoveCompleted(jobId);
        RefreshQueueUiState();
        RefreshRecentHistory();
    }

    private void PrioritizeQueueItem(ConversionJobItemViewModel item)
    {
        if (!_queue.Prioritize(item.Id)) return;

        foreach (ConversionJobItemViewModel running in QueueItems)
        {
            if (running.Entry.State == ConversionJobState.Running && running.Entry.PauseForYieldRequested)
            {
                running.Session.RequestPause();
            }
            running.Refresh();
        }
        RefreshQueueUiState();
        StartScheduledJobs();
    }

    private void RemoveQueueItem(ConversionJobItemViewModel item)
    {
        if (!_queue.Remove(item.Id)) return;
        QueueItems.Remove(item);
        if (!string.IsNullOrEmpty(item.PreservedTaskId))
        {
            try
            {
                new HistoryPresentationController().ReturnToParked(
                    item.PreservedTaskId,
                    Strings.T("ui_history_parked_cannot_run_here"),
                    item.Entry.NextFileIndex);
            }
            catch
            {
                // Best-effort restore to parked history; do not block queue removal.
            }
            RefreshRecentHistory();
        }
        foreach (ConversionJobItemViewModel q in QueueItems) q.Refresh();
        RefreshQueueUiState();
    }

    private void StopQueueItem(ConversionJobItemViewModel item)
    {
        if (item.Entry.State == ConversionJobState.PausedYielded)
        {
            string[] files = item.Entry.Spec.Files as string[] ?? item.Entry.Spec.Files.ToArray();
            _queue.MarkStopped(item.Id);
            item.Session.ApplyStoppedOutcome(files, item.Entry.NextFileIndex);
            foreach (ConversionJobItemViewModel q in QueueItems) q.Refresh();
            RefreshQueueUiState();
            RefreshRecentHistory();
            StartScheduledJobs();
            return;
        }
        item.Session.Stop();
    }

    private void OpenJobOutputDirectory(string dir)
    {
        if (Directory.Exists(dir))
        {
            External.Open(dir);
        }
    }

    private void RefreshQueueUiState()
    {
        OnPropertyChanged(nameof(HasQueueItems));
        OnPropertyChanged(nameof(HasActiveQueueJobs));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(DropZoneTitle));
        OnPropertyChanged(nameof(QueueSectionTitle));
        OnPropertyChanged(nameof(QueueHeaderSummary));
        OnPropertyChanged(nameof(HasOtherActiveJobs));
        OnPropertyChanged(nameof(OtherActiveJobsSummary));
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    private (string command, Dictionary<string, object> options, Dictionary<string, string>? renamed)
        ResolveExecutionParameters(string initialCommand)
    {
        if (IsRenameAction)
        {
            return (
                initialCommand,
                Rename.BuildExecutionOptions(),
                Rename.Preview.Where(r => r.IsChanged).ToDictionary(r => r.NewPath, r => r.OldName, StringComparer.OrdinalIgnoreCase)
            );
        }
        if (IsOrderAction)
        {
            return (initialCommand, Order.BuildOptions(), null);
        }
        if (IsSplitAction)
        {
            return (initialCommand, Split.BuildOptions(), null);
        }
        if (IsCropAction)
        {
            return (initialCommand, Crop.BuildOptions(), null);
        }
        return (Options.ResolveCommand(initialCommand), Options.Build(), null);
    }

    internal Task<PasswordPromptResult> PromptPasswordResultAsync(int index, string file, bool isWrong, CancellationToken ct)
        => PromptJobPasswordResultAsync(null, index, file, isWrong, ct);

    private async Task<PasswordPromptResult> PromptJobPasswordResultAsync(
        ConversionJobItemViewModel? jobItem,
        int index,
        string file,
        bool isWrong,
        CancellationToken ct)
    {
        if (jobItem is not null)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _queue.MarkNeedsAttention(jobItem.Id);
                jobItem.Refresh();
                RefreshQueueUiState();
                StartScheduledJobs();
            });
        }

        IReadOnlyList<FileItemViewModel> steps = jobItem?.FileSteps ?? SelectedFiles;
        ActionItemViewModel? action = jobItem?.Action ?? SelectedAction;
        string unlock = action is null
            ? Strings.T("ui_password_unlock_and_continue")
            : Strings.F("ui_password_unlock_and_action", ("action", action.Name));
        using (ct.Register(() => Dispatcher.UIThread.Post(() =>
        {
            foreach (FileItemViewModel f in steps.Where(f => f.NeedsPassword)) f.CancelAll();
        })))
        {
            PasswordPromptResult promptResult = await Dispatcher.UIThread.InvokeAsync(() =>
            {
                FileItemViewModel? row = steps.FirstOrDefault(f => string.Equals(f.Path, file, StringComparison.OrdinalIgnoreCase))
                                         ?? (index >= 0 && index < steps.Count ? steps[index] : null);
                return row is null ? Task.FromResult(PasswordPromptResult.Skip) : row.AskPasswordAsync(isWrong, unlock);
            });
            return promptResult;
        }
    }

    /// <summary>Shows each row's step by its place in the run (merge runs in the workspace order, 解密 skips files
    /// without protection), not by its place in the file list.</summary>
    private void MarkFileSteps(IReadOnlyList<string> runFiles, int current) =>
        MarkFileSteps(SelectedFiles, runFiles, current);

    private static void MarkFileSteps(IReadOnlyList<FileItemViewModel> steps, IReadOnlyList<string> runFiles, int current)
    {
        foreach (FileItemViewModel row in steps)
        {
            if (row.NeedsPassword) continue;
            int at = -1;
            for (int i = 0; i < runFiles.Count; i++)
                if (string.Equals(runFiles[i], row.Path, StringComparison.OrdinalIgnoreCase)) { at = i; break; }
            if (at < 0) row.StatusText = Strings.T("ui_run_will_be_skipped");
            else if (at < current) row.StatusText = Strings.T("ui_result_done_2");
            else if (at == current) row.StatusText = Strings.T("ui_run_processing");
            else row.StatusText = Strings.T("ui_run_waiting");
        }
    }

    /// <summary>再處理一次: the same action on these files, opened on its action page; the user presses 開始.</summary>
    /// <summary>Attaches an already-running or completed context-menu execution to the full window without restarting.</summary>
    public void AttachSharedExecution(string command, IReadOnlyList<string> files, bool isRunning)
    {
        _workspace.ReplaceFiles(files);
        SyncFilesFromWorkspace();
        UpdateAvailableActions();
        SelectedAction = FindAction(command);
        State = isRunning ? ConvertWorkflowState.Executing : ConvertWorkflowState.Completed;
        if (isRunning)
        {
            string[] fileArray = files.ToArray();
            MarkFileSteps(fileArray, Execution.FileIndex);
            void OnProgressPropertyChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(ConversionExecutionSession.FileIndex))
                {
                    MarkFileSteps(fileArray, Execution.FileIndex);
                }
            }
            void OnExecutionFinished(object? s, EventArgs e)
            {
                Execution.PropertyChanged -= OnProgressPropertyChanged;
                Execution.Finished -= OnExecutionFinished;
                State = ConvertWorkflowState.Completed;
                RefreshRecentHistory();
            }
            Execution.PropertyChanged += OnProgressPropertyChanged;
            Execution.Finished += OnExecutionFinished;
        }
        else
        {
            RefreshRecentHistory();
        }
    }

    public bool PrepareRerun(string command, IReadOnlyList<string> files)
    {
        ClearInputWorkspace();
        if (string.Equals(command, ConvertWorkspaceController.BatchRenameCommand, StringComparison.OrdinalIgnoreCase))
            AddItems(files.Where(Path.Exists).ToList());
        else
            AddFiles(files);
        if (SelectedFiles.Count == 0) return false;
        ActionItemViewModel? action = FindAction(command);
        if (action is null) return true; // the catalog is shown instead
        SelectAction(action);
        Options.SetTargetFromCommand(command); // after SelectAction, which loads the defaults
        return true;
    }

    public void RerunSkipped()
    {
        if (SelectedAction is null) return;
        List<string> rerunFiles = ResultItems.Where(r => r.IsSkipped).Select(r => r.FullPath).Distinct().ToList();
        if (rerunFiles.Count > 0)
        {
            PrepareRerun(SelectedAction.Command, rerunFiles);
        }
    }

    /// <summary>▶ 繼續: runs a parked task again from the first file that was not done.</summary>
    public async Task ResumeParkedAsync(ParkedTaskResumePresentation task)
    {
        ClearInputWorkspace();
        _workspace.AddFiles(task.Files);
        SyncFilesFromWorkspace();
        UpdateAvailableActions();
        State = ConvertWorkflowState.ActionCatalog;
        ActionItemViewModel? action = FindAction(task.Command);
        if (action is null || !action.IsEnabled)
        {
            // The task is already out of 待繼續; put it back rather than lose it silently.
            ReturnToHomeFromDetail();
            try { new HistoryPresentationController().ReturnToParked(task.TaskId, Strings.T("ui_history_parked_cannot_run_here"), task.StartIndex); }
            catch { /* best effort: the history page shows whatever storage holds */ }
            return;
        }
        SelectAction(action);
        Options.SetTargetFromCommand(task.Command); // after SelectAction, which loads the defaults
        if (IsCropAction)
        {
            // The frames are not stored with the task: show what is left, so they can be drawn again.
            PrepareRerun(task.Command, task.Files.Skip(task.StartIndex).ToList());
            return;
        }
        await StartConversionAsync(task.TaskId, task.StartIndex);
    }

    private ActionItemViewModel? FindAction(string command)
    {
        command = ConvertActionCatalog.GetCardCommand(command);
        return AvailableActions.FirstOrDefault(a => string.Equals(a.Command, command, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A 最近處理 row was pressed: show it expanded on the History page.</summary>
    public override void ToggleExpand(HistoryRowViewModel row)
    {
        DismissNoticeExcept(row);
        ShowTaskRequested?.Invoke(this, new ShowTaskEventArgs(row.Id));
    }

    public void CancelConversion()
    {
        Execution.Stop();
    }

    public void RefreshRecent()
    {
        RefreshRecentHistory();
        _services.NewFeatures.Refresh();
        if (State == ConvertWorkflowState.ActionCatalog && HasFiles)
            UpdateAvailableActions();
    }

    public void OpenOutputDirectory()
    {
        string dir = ResolveOutputDirectory();
        if (Directory.Exists(dir))
        {
            External.Open(dir);
        }
    }

    private void SyncFilesFromWorkspace()
    {
        SelectedFiles.Clear();
        foreach (string file in _workspace.SelectedFiles)
        {
            SelectedFiles.Add(new FileItemViewModel(file));
        }
        OnPropertyChanged(nameof(FileSummaryHeader));
        OnPropertyChanged(nameof(FileSummarySubtext));
        OnPropertyChanged(nameof(PrimaryDomain));
        OnPropertyChanged(nameof(PrimaryDomainColor));
        if (IsPrintAction)
        {
            PrintPreview.Update(SelectedFiles.Select(f => f.Path).ToList(), Options);
        }
    }

    private bool CanFlipFiles => _workspace.IsCommandCompatible(ContextMenuVisibility.FlipCommands[0]);

    /// <summary>Puts the "new" marks on the cards, or takes them off.</summary>
    public void ShowNewMarks()
    {
        IReadOnlyCollection<string> marked = _services.NewFeatures.GetMarked();
        foreach (ActionItemViewModel action in AvailableActions)
            action.IsNew = marked.Contains(action.Command, StringComparer.OrdinalIgnoreCase);
    }

    private void UpdateAvailableActions()
    {
        AvailableActions.Clear();
        if (SelectedFiles.Count == 0) return;

        var catalog = ConvertActionCatalog.GetActions(canFlip: CanFlipFiles);
        foreach (var action in catalog.Where(action => IsActionCompatible(action.Command)))
        {
            AvailableActions.Add(action);
        }
        ShowNewMarks();

        // Section 4.1 rule: 重新命名 (batch-rename) 永遠排在最後一張
        var renameAction = AvailableActions.FirstOrDefault(a => a.Command == ConvertWorkspaceController.BatchRenameCommand);
        if (renameAction is not null)
        {
            AvailableActions.Remove(renameAction);
            AvailableActions.Add(renameAction);
        }

        // 解密 depends on the files themselves (spec 4.1): hidden when none is protected (Core refuses unprotected
        // files), first and outlined when some are; the actions Core refuses for protected files stay, disabled.
        var decrypt = AvailableActions.FirstOrDefault(a => a.Command == DecryptCommand);
        if (decrypt is not null)
        {
            AvailableActions.Remove(decrypt);
            if (HasProtectedPdf)
            {
                decrypt.IsSuggested = true;
                AvailableActions.Insert(0, decrypt);
            }
        }

        OnPropertyChanged(nameof(OnlyRename));
        OnPropertyChanged(nameof(OnlyRenameText));
        OnPropertyChanged(nameof(HasProtectedPdf));
        OnPropertyChanged(nameof(HasProtectedPdfNotice));
        OnPropertyChanged(nameof(ProtectedPdfText));
    }

    // ----- 有密碼或使用限制的 PDF (spec 4.1) -----

    private const string DecryptCommand = "decrypt-pdf";
    private enum PdfProtection { None, Restricted, OpenPassword }
    private readonly Dictionary<string, PdfProtection> _protection = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _protectionCts;

    private PdfProtection ProtectionOf(string path) =>
        _protection.TryGetValue(path, out PdfProtection value) ? value : PdfProtection.None;

    private List<FileItemViewModel> GetProtectedFiles() =>
        SelectedFiles.Where(f => ProtectionOf(f.Path) != PdfProtection.None).ToList();

    public bool HasProtectedPdf => SelectedFiles.Any(f => ProtectionOf(f.Path) != PdfProtection.None);

    /// <summary>Some files need their open password typed on the decrypt card; restricted ones need none.</summary>
    public bool ProtectedNeedsPassword => SelectedFiles.Any(f => ProtectionOf(f.Path) == PdfProtection.OpenPassword);

    public bool HasProtectedPdfNotice => ProtectedPdfText.Length > 0;

    /// <summary>One sentence above the cards: what is protected.</summary>
    public string ProtectedPdfText => BuildProtectedPdfText();

    private string BuildProtectedPdfText()
    {
        var openFiles = SelectedFiles.Where(f => ProtectionOf(f.Path) == PdfProtection.OpenPassword).ToList();
        if (openFiles.Count == 0) return "";
        if (openFiles.Count == 1)
        {
            return Strings.T("ui_notice_protected_one_password");
        }
        return Strings.F("ui_notice_protected_some",
            ("count", openFiles.Count),
            ("names", Strings.ShortList(openFiles.Select(f => f.Name).ToList())));
    }

    /// <summary>「先解密」 in the note above the cards.</summary>
    public void DecryptFirst()
    {
        ActionItemViewModel? decrypt = AvailableActions.FirstOrDefault(a => a.Command == DecryptCommand);
        if (decrypt is not null) SelectAction(decrypt);
    }

    /// <summary>
    /// Checks the PDFs in the background (each is opened once); until a file is checked it counts as unprotected,
    /// so the cards show at once and are updated when the answer comes.
    /// </summary>
    private void RefreshProtection()
    {
        _protectionCts?.Cancel();
        List<string> pending = SelectedFiles
            .Where(f => f.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) && !_protection.ContainsKey(f.Path))
            .Select(f => f.Path)
            .ToList();
        if (pending.Count == 0) return;
        var cts = new CancellationTokenSource();
        _protectionCts = cts;
        _ = Task.Run(() => ScanPendingProtections(pending, cts), cts.Token);
    }

    private void ScanPendingProtections(List<string> pending, CancellationTokenSource cts)
    {
        var found = new Dictionary<string, PdfProtection>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in pending)
        {
            if (cts.IsCancellationRequested) return;
            found[path] = ClassifyPdfProtection(path);
        }
        Dispatcher.UIThread.Post(() => ApplyScannedProtections(found, cts));
    }

    private void ApplyScannedProtections(Dictionary<string, PdfProtection> found, CancellationTokenSource cts)
    {
        if (cts.IsCancellationRequested) return;
        foreach (var (path, protection) in found) _protection[path] = protection;
        if (found.Values.Any(p => p != PdfProtection.None))
        {
            UpdateAvailableActions();
            if (SelectedAction?.Command == DecryptCommand) Options.DecryptNeedsPassword = ProtectedNeedsPassword;
        }
    }

    private static PdfProtection ClassifyPdfProtection(string path)
    {
        try
        {
            if (!PdfEncryptionQuery.IsEncrypted(path))
            {
                return PdfProtection.None;
            }
            if (PdfEncryptionQuery.NeedsOpenPassword(path))
            {
                return PdfProtection.OpenPassword;
            }
            return PdfProtection.Restricted;
        }
        catch (Exception) // skipcq: CS-R1008
        {
            return PdfProtection.None;
        }
    }

    /// <summary>
    /// A dropped folder adds the files directly inside it (not its subfolders), sorted by name (spec 4.1). The
    /// right-click menu takes the same files from a folder.
    /// </summary>
    public static IEnumerable<string> ExpandFolders(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                yield return path;
            }
            else if (Directory.Exists(path))
            {
                foreach (string file in ConvertCommandRegistry.ListFolder(path)) yield return file;
            }
        }
    }

    // ----- 檔案沒有想要的功能時 (spec 4.1) -----

    /// <summary>Renaming works on every file, so this is the case where nothing else can be done with them.</summary>
    public bool OnlyRename => AvailableActions.Count == 1 && AvailableActions[0].Command == ConvertWorkspaceController.BatchRenameCommand;

    /// <summary>One plain sentence above the lone 重新命名 card, naming the kind of file rather than its extension.</summary>
    public string OnlyRenameText => GetOnlyRenameText();

    private string GetOnlyRenameText()
    {
        if (!OnlyRename) return "";
        if (SelectedFiles.All(f => f.IsFolder)) return Strings.T("ui_notice_folders_only_rename");
        List<string> unknown = SelectedFiles.Select(f => f.Extension).Where(e => DomainOf(e) == "file").Distinct().ToList();
        if (unknown.Count == 0)
            return Strings.T("ui_notice_these_files_are_different_types");
        string kind = KindName(unknown);
        bool mixed = unknown.Count < SelectedFiles.Select(f => f.Extension).Distinct().Count();
        var platform = Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform();
        if (platform != Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows
            && unknown.All(e => !Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.IsInputExtensionSupported(e, platform)))
        {
            return Strings.F(mixed ? "ui_notice_some_windows_only" : "ui_notice_all_windows_only", ("kind", kind));
        }
        return Strings.F(mixed ? "ui_notice_some_unsupported" : "ui_notice_all_unsupported", ("kind", kind));
    }

    /// <summary>影片／音訊／壓縮檔 when all unknown extensions are one such kind; otherwise 「這種檔案（.xyz）」.</summary>
    public static string KindName(IReadOnlyCollection<string> extensions)
    {
        var kinds = extensions.Select(KindOf).Distinct().ToList();
        if (kinds.Count == 1 && kinds[0] is not null) return kinds[0]!;
        return extensions.Count == 1
            ? Strings.F("ui_notice_kind_single", ("ext", extensions.First()))
            : Strings.F("ui_notice_kind_many", ("exts", Strings.List(extensions)));
    }

    private static string? KindOf(string ext) => ext.ToLowerInvariant() switch
    {
        ".mp4" or ".mov" or ".avi" or ".mkv" or ".wmv" or ".m4v" or ".webm" or ".flv" => Strings.T("ui_notice_videos"),
        ".mp3" or ".wav" or ".m4a" or ".flac" or ".aac" or ".ogg" or ".wma" => Strings.T("ui_notice_audio"),
        ".zip" or ".rar" or ".7z" or ".tar" or ".gz" => Strings.T("ui_notice_archives"),
        _ => null,
    };

    /// <summary>True when Clickra has conversions for this extension (everything else can only be renamed).</summary>
    public static bool HasConversions(string extension) => DomainOf(extension.ToLowerInvariant()) != "file";

    /// <summary>
    /// 建議新功能: a mail with the file types and the version filled in. Only extensions go along, never file
    /// names, which may be personal and say nothing about the feature.
    /// </summary>
    public void SuggestFeature()
    {
        // Only the kinds of file; how many of each says nothing about the feature (2026-11-20).
        var groups = SelectedFiles.Select(f => f.Extension.Length > 0 ? f.Extension : Strings.T("ui_suggest_no_extension"))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string types = groups.Count > 0 ? Strings.List(groups) : Strings.T("ui_suggest_no_files");
        var subjectTypes = SelectedFiles.Select(f => f.Extension).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string subject = subjectTypes.Count > 0
            ? Strings.F("ui_suggest_subject_types", ("types", Strings.List(subjectTypes)))
            : Strings.T("ui_suggest_subject");
        string body = Strings.F("ui_suggest_body", ("types", types), ("version", ExternalOpen.AppVersion));
        External.Open(ExternalOpen.BuildMailUrl(subject, body));
    }

    private bool IsActionCompatible(string command) =>
        command.StartsWith("img-to-", StringComparison.OrdinalIgnoreCase)
            ? Clickra.Shared.ContextMenuVisibility.ImageFormatCommands.Any(_workspace.IsCommandCompatible)
            : _workspace.IsCommandCompatible(command);

    private void RefreshRecentHistory()
    {
        RecentItems.Clear();
        try
        {
            var feed = HistoryFeed.Load(Strings.Language, completedLimit: 3);
            foreach (var item in feed.OfKind(HistoryItemKind.Completed).Take(3))
            {
                RecentItems.Add(new HistoryRowViewModel(item, this));
            }
        }
        catch
        {
            // History storage gracefully ignored if unavailable
        }
        OnPropertyChanged(nameof(HasRecentHistory));
    }

    public bool HasRecentHistory => RecentItems.Count > 0;

    public static bool IsWindowsContextMenu =>
        Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform() ==
        Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows;

    public static string MenuIntroEntryText =>
        IsWindowsContextMenu ? Strings.T("ui_app_name") : Strings.T("ui_context_menu_entry");

    public static string MenuIntroLinkText =>
        Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform() switch
        {
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows => Strings.T("ui_menu_intro_choose_what_the_right_click"),
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.MacOS => Strings.T("ui_menu_intro_open_settings_macos"),
            _ => Strings.T("ui_menu_intro_open_settings_linux"),
        };

    public static bool IsContextMenuSupported =>
        Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform() is
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows or
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.MacOS or
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Linux;

    public static string MenuIntroPropertiesText =>
        Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform() switch
        {
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows => Strings.T("ui_menu_intro_properties"),
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.MacOS => Strings.T("ui_menu_intro_properties_macos"),
            _ => Strings.T("ui_menu_intro_properties_linux"),
        };

    public static string MenuIntroTitleText =>
        Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform() switch
        {
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows => Strings.T("ui_menu_intro_also_works_in_file_explorer"),
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.MacOS => Strings.T("ui_menu_intro_finder_title"),
            _ => Strings.T("ui_menu_intro_file_manager_title"),
        };

    public static string MenuIntroBodyText =>
        Clickra.Core.Modules.Sys.Settings.Application.PlatformCapabilityCatalog.GetCurrentPlatform() switch
        {
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Windows => Strings.T("ui_menu_intro_right_click_a_file_and"),
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.MacOS => Strings.T("ui_menu_intro_macos_body"),
            Clickra.Core.Modules.Sys.Settings.Application.DesktopPlatform.Linux =>
                Clickra.Core.Modules.Sys.Settings.Application.LinuxContextMenuService.IsInstalled()
                    ? Strings.F("ui_menu_intro_linux_on", ("name", Clickra.Core.Modules.Sys.Settings.Application.LinuxContextMenuService.GetInstalledNautilusScriptName() ?? Strings.T("ui_context_menu_entry")))
                    : Strings.T("ui_menu_intro_linux_off"),
            _ => Strings.T("ui_menu_intro_coming_soon"),
        };

    private string ResolveOutputDirectory() =>
        ConversionExecutionSession.ResolveOutputDirectory(
            _customOutputPath,
            _isCustomOutput,
            SelectedFiles.Count > 0 ? SelectedFiles[0].Path : null);

    private static string TruncatePath(string path)
    {
        if (path.Length <= 24) return path;
        string dir = System.IO.Path.GetFileName(path.TrimEnd('\\', '/'));
        return string.IsNullOrEmpty(dir) ? path : $"…\\{dir}";
    }
}
