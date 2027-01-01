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
    Options,
    Processing,
    WaitingForEngine,
    NeedsPassword,
    NeedsPasswordSingle,
    NeedsPasswordMultiple,
    Succeeded,
    HasSkipped,
    HasFailed,
    MissingOfficeTool,
}

public sealed class CompactProgressViewModel : ViewModelBase, IConversionSession, IPrintOptionsHost
{
    private const string DefaultEngineName = "PowerPoint";
    private const string EngineParamKey = "engine";
    private const string ResultDoneKey = "ui_result_done";
    private const string BatchRenameCommand = "batch-rename";
    private const string CountParam = "count";

    private CompactWindowState _state = CompactWindowState.Processing;
    private string _currentFileName;
    private string _passwordFileName = "";
    private string _passwordInput = "";
    private string _passwordError = "";
    private bool _canSkipPassword;
    private int _passwordTotalCount;
    private int _passwordPromptIndex;
    private int _doneBeforePassword;
    private string _highlightFileName = "";
    private string _highlightReason = "";
    private string _waitingEngineName = DefaultEngineName;
    private string _waitingMessage = "";
    private double _expandedWidth = 440;
    private double _expandedHeight = 200;
    private string _optionsFileHeader = "";
    private string _optionsFooterText = "";
    private string _optionsStartText = "";
    private bool _canStartOptions = true;
    private Func<Dictionary<string, object>>? _optionsBuilder;
    private RenameWorkspaceViewModel? _rename;
    private ActionOptionsViewModel? _options;
    private SplitWorkspaceViewModel? _split;
    private CropWorkspaceViewModel? _crop;
    private PrintPreviewViewModel? _printPreview;
    private int _splitPartCount;
    private string _renameDoneText = "";
    private bool _isPointerHovered;
    private bool _isStopped;
    private bool _isPreparing;
    private bool _stopRequested;
    private CancellationTokenSource? _prepCts;
    private TaskCompletionSource<PasswordPromptResult>? _passwordWait;
    private bool _started;
    private readonly DesktopServices _services;

    internal Func<int, string, bool, CancellationToken, Task<PasswordPromptResult>>? HandedOffPasswordPrompt { get; set; }

    public CompactProgressViewModel(
        string command,
        IReadOnlyList<string> files,
        DesktopServices? services = null,
        ConversionExecutionSession? execution = null)
    {
        _services = services ?? DesktopServices.Default;
        Command = command;
        var filtered = files.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
        Files = filtered;
        _currentFileName = filtered.Count > 0 ? Path.GetFileName(filtered[0]) : string.Empty;
        FeatureIcon = FeatureIcons.Get(command);
        Execution = execution ?? new ConversionExecutionSession();
        Execution.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ConversionExecutionSession.ProgressPercent))
            {
                OnPropertyChanged(nameof(ProgressPercent));
                OnPropertyChanged(nameof(ProgressText));
            }
            else if (e.PropertyName is nameof(ConversionExecutionSession.IsWaitingForEngine)
                  or nameof(ConversionExecutionSession.WaitingEngineName)
                  or nameof(ConversionExecutionSession.ProgressMessage))
            {
                HandleEngineWaitingChanged();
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
    public event EventHandler? OptionsConfirmed;
    public event EventHandler? OptionsCancelled;

    public CompactWindowState State
    {
        get => _state;
        private set
        {
            if (_state == value) return;
            _state = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOptions));
            OnPropertyChanged(nameof(IsRenameOptions));
            OnPropertyChanged(nameof(IsMarkdownOptions));
            OnPropertyChanged(nameof(IsSplitOptions));
            OnPropertyChanged(nameof(IsCropOptions));
            OnPropertyChanged(nameof(IsPrintOptions));
            OnPropertyChanged(nameof(IsPdfToImageOptions));
            OnPropertyChanged(nameof(IsSplitZoomOpen));
            OnPropertyChanged(nameof(IsZoomOpen));
            OnPropertyChanged(nameof(IsProcessing));
            OnPropertyChanged(nameof(IsWaitingForEngine));
            OnPropertyChanged(nameof(IsNeedsPassword));
            OnPropertyChanged(nameof(IsSucceeded));
            OnPropertyChanged(nameof(IsHasSkipped));
            OnPropertyChanged(nameof(IsHasFailed));
            OnPropertyChanged(nameof(IsMissingOfficeTool));
        }
    }

    public bool IsOptions => State == CompactWindowState.Options;
    public bool IsProcessing => State == CompactWindowState.Processing;
    public bool IsWaitingForEngine => State == CompactWindowState.WaitingForEngine;
    public bool IsNeedsPassword => State is CompactWindowState.NeedsPassword or CompactWindowState.NeedsPasswordSingle or CompactWindowState.NeedsPasswordMultiple;
    public bool IsSucceeded => State == CompactWindowState.Succeeded;
    public bool IsHasSkipped => State == CompactWindowState.HasSkipped;
    public bool IsHasFailed => State == CompactWindowState.HasFailed;
    public bool IsStoppedOutcome => _isStopped;
    public bool IsFailedOutcome => !_isStopped;
    public bool IsMissingOfficeTool => State == CompactWindowState.MissingOfficeTool;

    public bool IsPointerHovered
    {
        get => _isPointerHovered;
        set
        {
            if (_isPointerHovered == value) return;
            _isPointerHovered = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowAutoCloseHint));
        }
    }

    public bool ShowAutoCloseHint => IsSucceeded && !HasFallbackNotice && !IsPointerHovered;
    public string FallbackNoticeText => ConversionExecutionSession.SummarizeNotices(
        Execution.ResultItems.Where(r => r.HasNotice).Select(r => r.DetailText));
    public bool HasFallbackNotice => !string.IsNullOrEmpty(FallbackNoticeText);

    public string CurrentFileName
    {
        get => _currentFileName;
        private set
        {
            if (_currentFileName == value) return;
            _currentFileName = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ProcessingTitleText));
        }
    }

    public string ProcessingTitleText
    {
        get
        {
            string actionName = FeatureTitle;
            if (string.IsNullOrEmpty(CurrentFileName)) return actionName;
            return IsRename
                ? Strings.F("ui_compact_renaming_file", ("name", CurrentFileName))
                : Strings.F("ui_compact_processing_title", (ActionParamKey, actionName), ("name", CurrentFileName));
        }
    }

    public string FileCounterText => Files.Count > 1
        ? Strings.F("ui_compact_file_counter", ("current", Math.Clamp(Execution.FileIndex + 1, 1, Files.Count)), ("total", Files.Count))
        : "";

    public bool ShowFileCounter => Files.Count > 1;
    public double ProgressPercent => Execution.ProgressPercent;
    public string ProgressText => $"{ProgressPercent:0}%";

    public string WaitingMessage
    {
        get => _waitingMessage;
        private set { _waitingMessage = value; OnPropertyChanged(); }
    }

    public string WaitingDetailText
    {
        get
        {
            if (Files.Count > 1)
            {
                return Strings.F("ui_compact_waiting_engine_detail_with_count",
                    (EngineParamKey, _waitingEngineName),
                    ("current", Math.Clamp(Execution.FileIndex + 1, 1, Files.Count)),
                    ("total", Files.Count));
            }
            return Strings.F("ui_compact_waiting_engine_detail", (EngineParamKey, _waitingEngineName));
        }
    }

    public string ResultSummary => Execution.ResultSummary;
    public string SucceededTitleText
    {
        get
        {
            if (IsRename && _renameDoneText.Length > 0)
                return _renameDoneText;
            if (string.Equals(Command, "split-pdf", StringComparison.OrdinalIgnoreCase) && _splitPartCount > 0)
                return Strings.Count("ui_compact_split_done_count", _splitPartCount);
            return ResultSummary;
        }
    }
    public string ResultDetail => Execution.ResultDetail;
    public bool HasResultDetail => Execution.HasResultDetail;

    public string HighlightFileName
    {
        get => _highlightFileName;
        private set
        {
            _highlightFileName = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HighlightFilePrefix));
            OnPropertyChanged(nameof(HasHighlightFile));
            OnPropertyChanged(nameof(ShowStoppedDetail));
        }
    }
    public bool HasHighlightFile => !string.IsNullOrEmpty(_highlightFileName);
    public bool ShowStoppedDetail => !HasHighlightFile && HasResultDetail;
    public string HighlightFilePrefix => Strings.F("ui_compact_file_reason_prefix", ("name", HighlightFileName));
    public string HighlightReason { get => _highlightReason; private set { _highlightReason = value; OnPropertyChanged(); } }

    public int SucceededCount => Execution.ResultItems.Count(r => r.Succeeded);
    public bool HasSucceededOutputs => SucceededCount > 0 || _doneBeforePassword > 0;

    public IReadOnlyList<string> GetSkippedFiles() =>
        Execution.ResultItems.Where(r => r.IsSkipped).Select(r => r.FullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public string OutputLocationFullPath
    {
        get
        {
            if (IsRename) return RenamedInFolder;

            var pref = SettingsController.OutputDirectory;
            return pref.Kind switch
            {
                OutputDirectoryKind.Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                OutputDirectoryKind.Downloads => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                OutputDirectoryKind.Custom when !string.IsNullOrWhiteSpace(pref.CustomPath) => pref.CustomPath,
                _ => Path.GetDirectoryName(Files.FirstOrDefault() ?? "") ?? string.Empty
            };
        }
    }

    public string OutputLocationDisplay
    {
        get
        {
            if (IsRename) return RenamedInFolder.Length > 0 ? FormatInLocation(RenamedInFolder) : string.Empty;

            var pref = SettingsController.OutputDirectory;
            return pref.Kind switch
            {
                OutputDirectoryKind.Desktop => Strings.T("ui_start_bar_save_to_desktop"),
                OutputDirectoryKind.Downloads => Strings.T("ui_start_bar_save_to_downloads"),
                OutputDirectoryKind.Custom when !string.IsNullOrWhiteSpace(pref.CustomPath) =>
                    FormatSavedLocation(pref.CustomPath, othersCount: null),
                _ => Path.GetDirectoryName(Files.FirstOrDefault() ?? "") is { Length: > 0 } dir
                    ? FormatSavedLocation(dir, othersCount: null)
                    : Strings.F("ui_compact_saved_in_path", ("path", Strings.T("ui_start_bar_save_to_the_original_folder")))
            };
        }
    }

    private bool IsRename => string.Equals(Command, BatchRenameCommand, StringComparison.OrdinalIgnoreCase);

    /// <summary>Renaming leaves everything where it is, whatever folder converted files are saved to.</summary>
    private string RenamedInFolder => Path.GetDirectoryName(Files.FirstOrDefault() ?? "") ?? "";

    private static string FormatInLocation(string dirPath)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(dirPath);
        string? root = Path.GetPathRoot(dirPath);
        bool isRoot = !string.IsNullOrEmpty(root) &&
            (string.Equals(dirPath, root, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(trimmed + Path.DirectorySeparatorChar, root, StringComparison.OrdinalIgnoreCase) ||
             string.IsNullOrEmpty(Path.GetFileName(trimmed)));

        return isRoot
            ? Strings.F("ui_compact_in_path", ("path", root!))
            : Strings.F("ui_compact_in_folder", ("folder", Path.GetFileName(trimmed)));
    }

    public string OthersSavedText
    {
        get
        {
            int count = SucceededCount;
            if (count <= 0) return "";
            string dir = ConversionExecutionSession.ResolveOutputDirectory(null, false, Files.FirstOrDefault());
            return FormatSavedLocation(dir, othersCount: count);
        }
    }

    internal static string FormatSavedLocation(string dirPath, int? othersCount)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(dirPath);
        string? root = Path.GetPathRoot(dirPath);
        bool isRoot = !string.IsNullOrEmpty(root) &&
            (string.Equals(dirPath, root, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(trimmed + Path.DirectorySeparatorChar, root, StringComparison.OrdinalIgnoreCase) ||
             string.IsNullOrEmpty(Path.GetFileName(trimmed)));

        if (isRoot)
        {
            string rootDisplay = root!;
            return othersCount.HasValue
                ? Strings.F("ui_compact_others_saved_in_path", (CountParam, othersCount.Value), ("path", rootDisplay))
                : Strings.F("ui_compact_saved_in_path", ("path", rootDisplay));
        }

        string folderName = Path.GetFileName(trimmed);
        return othersCount.HasValue
            ? Strings.F("ui_compact_others_saved_in_folder", (CountParam, othersCount.Value), ("folder", folderName))
            : Strings.F("ui_compact_saved_in_folder", ("folder", folderName));
    }

    public string MissingOfficeFilesText
    {
        get
        {
            if (Files.Count == 0) return "";
            string first = Path.GetFileName(Files[0]);
            return Files.Count > 1
                ? Strings.F("ui_compact_missing_office_files", ("name", first), (CountParam, Files.Count))
                : first;
        }
    }

    public string PasswordTitleText => _doneBeforePassword > 0
        ? Strings.F("ui_compact_password_summary", ("done", _doneBeforePassword), (CountParam, Math.Max(1, _passwordTotalCount)))
        : Strings.Count("ui_compact_password_summary_none_done", Math.Max(1, _passwordTotalCount));

    public string PasswordSubtitleText
    {
        get
        {
            if (_passwordTotalCount > 1)
            {
                return Strings.F("ui_compact_password_subtitle_multi",
                    ("name", PasswordFileName),
                    ("current", _passwordPromptIndex),
                    ("remaining", Math.Max(0, _passwordTotalCount - _passwordPromptIndex)));
            }
            return Strings.F("ui_compact_password_subtitle_single", ("name", PasswordFileName));
        }
    }

    public double ExpandedWidth => _expandedWidth;
    public double ExpandedHeight => _expandedHeight;
    public string FeatureTitle => Command.ToLowerInvariant() switch
    {
        BatchRenameCommand => Strings.T("ui_feature_batch_rename"),
        "split-pdf" => Strings.T("ui_feature_split_pdf"),
        "print-pdf" => Strings.T("ui_feature_print_pdf"),
        "md2pdf" or "md-to-pdf" => "MD → PDF",
        "md2word" or "md-to-docx" => "MD → Word",
        _ => Strings.T(ConvertCommandRegistry.GetLabelKey(Command)),
    };
    public string OptionsFileHeader { get => _optionsFileHeader; private set { _optionsFileHeader = value; OnPropertyChanged(); } }
    public string OptionsFooterText { get => _optionsFooterText; private set { _optionsFooterText = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasOptionsFooter)); } }
    public bool HasOptionsFooter => _optionsFooterText.Length > 0;
    public string OptionsStartText { get => _optionsStartText; private set { _optionsStartText = value; OnPropertyChanged(); } }
    public bool CanStartOptions { get => _canStartOptions; private set { _canStartOptions = value; OnPropertyChanged(); } }
    public RenameWorkspaceViewModel? Rename { get => _rename; private set { _rename = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsRenameOptions)); } }
    public bool IsRenameOptions => IsOptions && _rename is not null;
    public ActionOptionsViewModel? Options { get => _options; private set { _options = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsMarkdownOptions)); OnPropertyChanged(nameof(IsPdfToImageOptions)); } }
    public bool IsMarkdownOptions => IsOptions && _options is { IsMarkdown: true };
    public bool IsPdfToImageOptions => IsOptions && _options is { IsPdfToImage: true };
    public SplitWorkspaceViewModel? Split { get => _split; private set { _split = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsSplitOptions)); OnPropertyChanged(nameof(IsSplitZoomOpen)); OnPropertyChanged(nameof(IsZoomOpen)); OnPropertyChanged(nameof(ActiveZoomPreview)); } }
    public bool IsSplitOptions => IsOptions && _split is not null;
    public CropWorkspaceViewModel? Crop { get => _crop; private set { _crop = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsCropOptions)); } }
    public bool IsCropOptions => IsOptions && _crop is not null;
    public bool IsPrintOptions => IsOptions && _options is { IsPrint: true };
    public PrintPreviewViewModel PrintPreview => _printPreview ??= new();
    public bool IsSplitZoomOpen => IsSplitOptions && _split is { IsPreviewOpen: true };
    public bool IsZoomOpen => IsSplitZoomOpen || (IsPrintOptions && _printPreview is { IsPreviewOpen: true });
    public ZoomPreviewViewModel? ActiveZoomPreview =>
        IsPrintOptions && _printPreview is { IsPreviewOpen: true } ? _printPreview.Zoom : _split?.Zoom;

    public void PreparePrintOptions()
    {
        var options = new ActionOptionsViewModel(_services.Printers);
        options.Reset("print-pdf");
        var preview = PrintPreview;
        preview.Update(Files, options);

        string GetStartText() => GetPrintStartText(options, preview);

        bool CanStart() => options.IsReady && preview.CanPrint;

        string GetFileHeader() => FormatFileHeader(preview.CurrentFile?.TotalPages ?? 0);

        preview.Zoom.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ZoomPreviewViewModel.IsOpen))
            {
                OnPropertyChanged(nameof(IsZoomOpen));
                OnPropertyChanged(nameof(ActiveZoomPreview));
            }
        };
        preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is "" or nameof(PrintPreviewViewModel.SummaryText))
            {
                OptionsFooterText = preview.SummaryText;
            }
            if (e.PropertyName is "" or nameof(PrintPreviewViewModel.CanPrint) or nameof(PrintPreviewViewModel.BlockingText))
            {
                UpdateOptionsActionState(GetStartText(), CanStart());
            }
        };
        options.PropertyChanged += (_, e) =>
        {
            if (IsPrintPreviewAffectingOption(e.PropertyName))
            {
                preview.Update(Files, options);
                OptionsFileHeader = GetFileHeader();
            }
            UpdateOptionsActionState(GetStartText(), CanStart());
        };

        Options = options;
        EnterOptions(
            760,
            620,
            GetFileHeader(),
            preview.SummaryText,
            GetStartText(),
            CanStart(),
            () =>
            {
                Dictionary<string, object> built = options.Build();
                preview.Zoom.Close();
                Options = null;
                return built;
            });
    }

    private static string GetPrintStartText(ActionOptionsViewModel options, PrintPreviewViewModel preview)
    {
        if (options.BlockingText.Length > 0) return options.BlockingText;
        if (!preview.CanPrint && !string.IsNullOrEmpty(preview.BlockingText)) return preview.BlockingText;
        return Strings.F("ui_start_bar_start_action", (ActionParamKey, Strings.T("ui_catalog_print")));
    }

    private static bool IsPrintPreviewAffectingOption(string? propertyName) =>
        propertyName is nameof(ActionOptionsViewModel.IsLoadingPrinters)
            or nameof(ActionOptionsViewModel.PrintPages)
            or nameof(ActionOptionsViewModel.PaperIndex)
            or nameof(ActionOptionsViewModel.OrientationIndex)
            or nameof(ActionOptionsViewModel.PagesPerSheetIndex)
            or nameof(ActionOptionsViewModel.PageOrderIndex)
            or nameof(ActionOptionsViewModel.PageBorder)
            or nameof(ActionOptionsViewModel.ScaleModeIndex)
            or nameof(ActionOptionsViewModel.ScalePercent)
            or nameof(ActionOptionsViewModel.ColorModeIndex)
            or nameof(ActionOptionsViewModel.DarkenText)
            or nameof(ActionOptionsViewModel.PrinterIndex);

    public void PrepareSplitOptions()
    {
        var split = new SplitWorkspaceViewModel();
        split.SetFiles(Files);

        string GetFileHeader() => FormatFileHeader(split.TotalPages);

        string GetStartText() => split.BlockingText.Length > 0 ? split.BlockingText : split.StartText;

        split.Zoom.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ZoomPreviewViewModel.IsOpen))
            {
                OnPropertyChanged(nameof(IsSplitZoomOpen));
                OnPropertyChanged(nameof(IsZoomOpen));
                OnPropertyChanged(nameof(ActiveZoomPreview));
            }
        };
        split.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is "" or nameof(SplitWorkspaceViewModel.TotalPages))
            {
                OptionsFileHeader = GetFileHeader();
            }
            if (e.PropertyName is "" or nameof(SplitWorkspaceViewModel.IsReady) or nameof(SplitWorkspaceViewModel.StartText) or nameof(SplitWorkspaceViewModel.BlockingText))
            {
                UpdateOptionsActionState(GetStartText(), split.IsReady);
            }
        };

        Split = split;
        EnterOptions(
            680,
            480,
            GetFileHeader(),
            GetCompactOutputSummaryText(),
            GetStartText(),
            split.IsReady,
            () =>
            {
                Dictionary<string, object> built = split.BuildOptions();
                _splitPartCount = split.PartCount;
                split.DisposeThumbnails();
                Split = null;
                return built;
            });
    }

    public void PrepareCropOptions()
    {
        var crop = new CropWorkspaceViewModel();
        crop.SetFiles(Files);
        crop.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is "" or nameof(CropWorkspaceViewModel.IsReady) or nameof(CropWorkspaceViewModel.StartText))
            {
                UpdateOptionsActionState(crop.StartText, crop.IsReady);
            }
        };
        Crop = crop;
        EnterOptions(
            760,
            620,
            Files.Count == 1 ? Path.GetFileName(Files[0]) : Strings.Count("ui_files_count_images", Files.Count),
            GetCompactOutputSummaryText(),
            crop.StartText,
            crop.IsReady,
            () =>
            {
                Dictionary<string, object> built = crop.BuildOptions();
                Files = crop.GetFiles();
                OnPropertyChanged(nameof(ShowFileCounter));
                OnPropertyChanged(nameof(FileCounterText));
                CurrentFileName = Path.GetFileName(Files[0]);
                Crop = null;
                crop.Close();
                return built;
            });
    }

    private const string ActionParamKey = "action";
    private const string FilesCountKey = "ui_files_count_files";

    private string FormatFileHeader(int totalPages)
    {
        if (Files.Count != 1)
        {
            return Strings.Count(FilesCountKey, Files.Count);
        }
        string fileName = Path.GetFileName(Files[0]);
        if (totalPages > 0)
        {
            return $"{fileName}  {Strings.Count("ui_order_pages", totalPages)}";
        }
        return fileName;
    }

    public void PrepareMarkdownOptions()
    {
        string optCmd = Command.ToLowerInvariant() switch
        {
            "md-to-pdf" => "md2pdf",
            "md-to-docx" => "md2word",
            _ => Command.ToLowerInvariant(),
        };
        EnterActionOptions(
            optCmd,
            optCmd == "md2word" ? "ui_catalog_convert_to_word" : "ui_catalog_convert_to_pdf",
            720,
            500);
    }

    public void PreparePdfToImageOptions()
    {
        EnterActionOptions(
            "pdf2img",
            "ui_catalog_convert_to_images",
            620,
            420,
            static options => options.SavePdfImageDefault());
    }

    private void EnterActionOptions(
        string command,
        string actionNameKey,
        int width,
        int height,
        Action<ActionOptionsViewModel>? beforeBuild = null)
    {
        var options = new ActionOptionsViewModel(_services.Printers);
        options.Reset(command);
        string actionName = Strings.T(actionNameKey);
        string GetStartText() => options.BlockingText.Length > 0
            ? options.BlockingText
            : Strings.F("ui_start_bar_start_action", (ActionParamKey, actionName));

        options.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ActionOptionsViewModel.IsReady) or nameof(ActionOptionsViewModel.BlockingText))
            {
                UpdateOptionsActionState(GetStartText(), options.IsReady);
            }
        };
        Options = options;
        string fileHeader = Files.Count == 1
            ? Path.GetFileName(Files[0])
            : Strings.Count(FilesCountKey, Files.Count);
        EnterOptions(
            width,
            height,
            fileHeader,
            GetCompactOutputSummaryText(),
            GetStartText(),
            options.IsReady,
            () =>
            {
                beforeBuild?.Invoke(options);
                Dictionary<string, object> built = options.Build();
                Options = null;
                return built;
            });
    }

    private static string GetCompactOutputSummaryText()
    {
        var pref = SettingsController.OutputDirectory;
        return pref.Kind switch
        {
            OutputDirectoryKind.Desktop => Strings.T("ui_start_bar_save_to_desktop"),
            OutputDirectoryKind.Downloads => Strings.T("ui_start_bar_save_to_downloads"),
            OutputDirectoryKind.Custom when !string.IsNullOrWhiteSpace(pref.CustomPath) =>
                Strings.F("ui_start_bar_save_to_path", ("path", pref.CustomPath)),
            _ => Strings.T("ui_start_bar_save_to_the_original_folder"),
        };
    }

    public void PrepareBatchRenameOptions()
    {
        var rename = new RenameWorkspaceViewModel();
        rename.SetFiles(Files);
        rename.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(RenameWorkspaceViewModel.RenameButtonText) or nameof(RenameWorkspaceViewModel.CanRename))
            {
                UpdateOptionsActionState(rename.RenameButtonText, rename.CanRename);
            }
        };
        Rename = rename;
        EnterOptions(
            720,
            520,
            rename.SelectionText,
            Strings.T("ui_rename_files_are_renamed_in_place"),
            rename.RenameButtonText,
            rename.CanRename,
            () =>
            {
                Dictionary<string, object> options = rename.BuildExecutionOptions();
                _renameDoneText = rename.CompactDoneText;
                Rename = null;
                return options;
            });
    }

    public void EnterOptions(
        double width,
        double height,
        string fileHeader,
        string footerText,
        string startText,
        bool canStart = true,
        Func<Dictionary<string, object>>? optionsBuilder = null)
    {
        _expandedWidth = width;
        _expandedHeight = height;
        OptionsFileHeader = fileHeader;
        OptionsFooterText = footerText;
        OptionsStartText = startText;
        CanStartOptions = canStart;
        _optionsBuilder = optionsBuilder;
        State = CompactWindowState.Options;
    }

    public void UpdateOptionsActionState(string startText, bool canStart)
    {
        OptionsStartText = startText;
        CanStartOptions = canStart;
    }

    public void ConfirmOptions()
    {
        if (!IsOptions || !CanStartOptions) return;
        Dictionary<string, object>? explicitOptions = _optionsBuilder?.Invoke();
        State = CompactWindowState.Processing;
        OptionsConfirmed?.Invoke(this, EventArgs.Empty);
        _ = StartAsync(explicitOptions);
    }

    public void CancelOptions()
    {
        if (!IsOptions) return;
        OptionsCancelled?.Invoke(this, EventArgs.Empty);
    }

    public string PasswordFileName { get => _passwordFileName; private set { _passwordFileName = value; OnPropertyChanged(); OnPropertyChanged(nameof(PasswordSubtitleText)); } }
    public string PasswordInput { get => _passwordInput; set { _passwordInput = value ?? ""; OnPropertyChanged(); } }
    public string PasswordError { get => _passwordError; private set { _passwordError = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasPasswordError)); } }
    public bool HasPasswordError => _passwordError.Length > 0;
    public bool CanSkipPassword { get => _canSkipPassword; private set { _canSkipPassword = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowCloseSkipsHint)); } }
    public bool ShowCloseSkipsHint => !CanSkipPassword;

    public Task StartAsync() => StartAsync(explicitOptions: null);

    public async Task StartAsync(Dictionary<string, object>? explicitOptions)
    {
        if (_started) return;
        if (Files.Count == 0)
        {
            _started = true;
            Execution.ResultDetail = Strings.T("ui_history_no_file_received");
            State = CompactWindowState.HasFailed;
            return;
        }
        _started = true;

        var prepared = await PrepareRunAsync();
        if (prepared is null) return;

        var (orderedFiles, openProtectedCount) = prepared.Value;

        Files = orderedFiles;
        _passwordTotalCount = openProtectedCount;
        _passwordPromptIndex = 0;
        _doneBeforePassword = 0;
        CanSkipPassword = !string.Equals(Command, "merge-pdf", StringComparison.OrdinalIgnoreCase) && openProtectedCount >= 2;

        var options = explicitOptions ?? BuildDefaultOptions(Command);
        ConversionExecutionOutcome outcome = await Execution.RunAsync(
            Command,
            orderedFiles,
            options,
            PromptPasswordAsync,
            new ConversionRunOptions(OnFileStarting: index =>
            {
                if (index >= 0 && index < orderedFiles.Length)
                {
                    CurrentFileName = Path.GetFileName(orderedFiles[index]);
                }
                OnPropertyChanged(nameof(FileCounterText));
                OnPropertyChanged(nameof(WaitingDetailText));
                if (State == CompactWindowState.WaitingForEngine)
                {
                    State = CompactWindowState.Processing;
                }
            }));

        ApplyCompletedOutcome(outcome);
    }

    private async Task<(string[] OrderedFiles, int OpenProtectedCount)?> PrepareRunAsync()
    {
        _isPreparing = true;
        using var prepCts = new CancellationTokenSource();
        _prepCts = prepCts;
        try
        {
            if (IsOfficeCommand(Command))
            {
                bool hasEngine = await Task.Run(() => LibreOfficeSettingsController.HasEngineFor(Command, _services.OfficeEngines), prepCts.Token);
                if (_stopRequested)
                {
                    ApplyPreparationStopped();
                    return null;
                }
                if (!hasEngine)
                {
                    State = CompactWindowState.MissingOfficeTool;
                    return null;
                }
            }

            // Option B: finish unprotected files first, then ask passwords at the end (except merge-pdf where order matters).
            var result = await Task.Run(() => OrderAndCountProtectedFiles(Command, Files), prepCts.Token);
            if (_stopRequested)
            {
                ApplyPreparationStopped();
                return null;
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            ApplyPreparationStopped();
            return null;
        }
        finally
        {
            _isPreparing = false;
            _prepCts = null;
        }
    }

    private static (string[] OrderedFiles, int OpenProtectedCount) OrderAndCountProtectedFiles(string command, IReadOnlyList<string> files)
    {
        if (files.All(f => !f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)))
        {
            return (files.ToArray(), 0);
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

            if (needsOpenPwd) protectedFiles.Add(file);
            else unprotected.Add(file);
        }

        if (string.Equals(command, "merge-pdf", StringComparison.OrdinalIgnoreCase) || protectedFiles.Count == 0)
        {
            return (files.ToArray(), protectedFiles.Count);
        }

        unprotected.AddRange(protectedFiles);
        return (unprotected.ToArray(), protectedFiles.Count);
    }

    private void HandleEngineWaitingChanged()
    {
        if (Execution.IsWaitingForEngine)
        {
            _waitingEngineName = string.IsNullOrWhiteSpace(Execution.WaitingEngineName) ? DefaultEngineName : Execution.WaitingEngineName;
            WaitingMessage = string.IsNullOrWhiteSpace(Execution.ProgressMessage)
                ? Localization.Format("status_office_waiting_engine", Strings.Language, (EngineParamKey, _waitingEngineName))
                : Execution.ProgressMessage;
            OnPropertyChanged(nameof(WaitingDetailText));
            if (!IsNeedsPassword)
            {
                State = CompactWindowState.WaitingForEngine;
            }
        }
        else if (State == CompactWindowState.WaitingForEngine)
        {
            State = CompactWindowState.Processing;
        }
    }

    private Task<PasswordPromptResult> PromptPasswordAsync(int index, string file, bool isWrong, CancellationToken ct)
    {
        if (HandedOffPasswordPrompt is { } handedOff)
        {
            return handedOff(index, file, isWrong, ct);
        }

        var tcs = new TaskCompletionSource<PasswordPromptResult>();
        ct.Register(() => Dispatcher.UIThread.Post(() => tcs.TrySetResult(PasswordPromptResult.Cancel)));
        Dispatcher.UIThread.Post(() =>
        {
            _passwordWait = tcs;
            if (!isWrong)
            {
                _passwordPromptIndex++;
                if (_passwordTotalCount == 0) _passwordTotalCount = 1;
                _doneBeforePassword = Math.Max(0, index);
            }
            PasswordFileName = Path.GetFileName(file);
            PasswordError = isWrong ? Strings.T("ui_password_wrong_password_try_again") : "";
            PasswordInput = "";
            OnPropertyChanged(nameof(PasswordTitleText));
            OnPropertyChanged(nameof(PasswordSubtitleText));
            OnPropertyChanged(nameof(HasSucceededOutputs));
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
        _stopRequested = true;
        _prepCts?.Cancel();
        _passwordWait?.TrySetResult(PasswordPromptResult.Cancel);
        Execution.Stop();
    }

    private void ApplyPreparationStopped()
    {
        _isStopped = true;
        Execution.ResultSummary = Strings.T("ui_run_stopped");
        Execution.ResultDetail = Files.Count == 1
            ? Strings.T("ui_run_stopped_summary_single")
            : Strings.F("ui_run_stopped_summary_none", ("left", Files.Count));
        HighlightFileName = "";
        HighlightReason = "";
        OnPropertyChanged(nameof(IsStoppedOutcome));
        OnPropertyChanged(nameof(IsFailedOutcome));
        OnPropertyChanged(nameof(ShowStoppedDetail));
        State = CompactWindowState.HasFailed;
    }

    public void OpenFullWindow() => OpenFullWindowRequested?.Invoke(this, EventArgs.Empty);

    public void OpenOutputFolder()
    {
        string dir = IsRename
            ? RenamedInFolder
            : ConversionExecutionSession.ResolveOutputDirectory(null, false, Files.FirstOrDefault());
        if (Directory.Exists(dir))
        {
            _services.External.Open(dir);
        }
    }

    private void ApplyCompletedOutcome(ConversionExecutionOutcome outcome)
    {
        OnPropertyChanged(nameof(HasSucceededOutputs));
        OnPropertyChanged(nameof(OthersSavedText));
        if (outcome == ConversionExecutionOutcome.Succeeded)
        {
            State = CompactWindowState.Succeeded;
            OnPropertyChanged(nameof(SucceededTitleText));
            OnPropertyChanged(nameof(FallbackNoticeText));
            OnPropertyChanged(nameof(HasFallbackNotice));
            OnPropertyChanged(nameof(ShowAutoCloseHint));
            if (!HasFallbackNotice)
            {
                SucceededAutoCloseRequested?.Invoke(this, EventArgs.Empty);
            }
            return;
        }
        if (outcome == ConversionExecutionOutcome.HasSkipped)
        {
            ExecutionResultItemViewModel? firstSkipped = Execution.ResultItems.FirstOrDefault(r => r.IsSkipped);
            HighlightFileName = firstSkipped?.FileName ?? "";
            HighlightReason = firstSkipped?.DetailText ?? Strings.T("ui_result_skipped_needs_password");
            State = CompactWindowState.HasSkipped;
            return;
        }

        _isStopped = outcome == ConversionExecutionOutcome.Stopped;
        OnPropertyChanged(nameof(IsStoppedOutcome));
        OnPropertyChanged(nameof(IsFailedOutcome));

        ExecutionResultItemViewModel? firstFailed = Execution.ResultItems.FirstOrDefault(r => !r.Succeeded && !r.IsSkipped);
        if (outcome == ConversionExecutionOutcome.Failed && IsRename)
        {
            // A rename changes every name or none, and the reason already says which one failed.
            ShowReason(Strings.T("ui_result_not_renamed"), firstFailed?.DetailText ?? "");
            return;
        }
        HighlightFileName = firstFailed?.FileName ?? "";
        HighlightReason = firstFailed?.DetailText ?? "";
        OnPropertyChanged(nameof(HasHighlightFile));
        OnPropertyChanged(nameof(ShowStoppedDetail));
        State = CompactWindowState.HasFailed;
    }

    /// <summary>Ends on the ✕ screen with one sentence that is not about a single file.</summary>
    private void ShowReason(string summary, string detail)
    {
        _started = true;
        HighlightFileName = "";
        HighlightReason = "";
        Execution.ResultSummary = summary;
        Execution.ResultDetail = detail;
        OnPropertyChanged(nameof(ShowStoppedDetail));
        State = CompactWindowState.HasFailed;
    }

    /// <summary>
    /// Folders were selected but hold too few files for the action. The menu normally hides the action then; it
    /// is shown when the files could not be counted in time or changed since.
    /// </summary>
    public bool HasTooFewFilesInFolders { get; private set; }

    /// <summary>Shows that instead of starting, when it is so.</summary>
    public bool ShowTooFewFilesInFolders()
    {
        if (IsRename) return false;
        int needed = ConvertCommandRegistry.GetMinFiles(Command);
        if (Files.Count >= needed) return false;

        (string summary, string detail) = DescribeTooFewFilesInFolders(Command, Files.Count);
        HasTooFewFilesInFolders = true;
        ShowReason(summary, detail);
        return true;
    }

    internal static (string Summary, string Detail) DescribeTooFewFilesInFolders(string command, int count)
    {
        (string, object?) action = (ActionParamKey, Strings.T(ConvertCommandRegistry.GetLabelKey(command)));
        return count == 0
            ? (Strings.T("ui_compact_folder_no_files"), Strings.F("ui_compact_folder_no_files_detail", action))
            : (Strings.T("ui_compact_folder_too_few_files"), Strings.F("ui_compact_folder_too_few_files_detail",
                action, ("min", ConvertCommandRegistry.GetMinFiles(command)), (CountParam, count)));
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
                Execution.ProgressPercent = 54;
                CurrentFileName = sampleName;
                break;
            case CompactWindowState.WaitingForEngine:
                Execution.ProgressPercent = 0;
                _waitingEngineName = DefaultEngineName;
                WaitingMessage = Localization.Format("status_office_waiting_engine", Strings.Language, (EngineParamKey, DefaultEngineName));
                break;
            case CompactWindowState.NeedsPasswordSingle:
                _doneBeforePassword = 2;
                _passwordTotalCount = 1;
                _passwordPromptIndex = 1;
                CanSkipPassword = false;
                PasswordFileName = sampleName;
                PasswordError = "";
                break;
            case CompactWindowState.NeedsPassword:
            case CompactWindowState.NeedsPasswordMultiple:
                _doneBeforePassword = 3;
                _passwordTotalCount = 2;
                _passwordPromptIndex = 1;
                CanSkipPassword = true;
                PasswordFileName = sampleName;
                PasswordError = "";
                break;
            case CompactWindowState.Succeeded:
                Execution.ResultSummary = Strings.Count("ui_result_done_count", Files.Count > 0 ? Files.Count : 3);
                break;
            case CompactWindowState.HasSkipped:
                Execution.ResultSummary = Strings.F("ui_result_summary_done_and_skipped", ("done", 2), ("skipped", 1));
                HighlightFileName = sampleName;
                HighlightReason = Strings.T("ui_result_skipped_needs_password");
                Execution.ResultItems.Clear();
                Execution.ResultItems.Add(new ExecutionResultItemViewModel("a.pdf", true, Strings.T(ResultDoneKey)));
                Execution.ResultItems.Add(new ExecutionResultItemViewModel("b.pdf", true, Strings.T(ResultDoneKey)));
                break;
            case CompactWindowState.HasFailed:
                Execution.ResultSummary = Strings.F("ui_result_done_some_failed", ("done", 2), ("failed", 1));
                HighlightFileName = sampleName;
                HighlightReason = Strings.T("ui_result_not_completed");
                Execution.ResultItems.Clear();
                Execution.ResultItems.Add(new ExecutionResultItemViewModel("a.pdf", true, Strings.T(ResultDoneKey)));
                Execution.ResultItems.Add(new ExecutionResultItemViewModel("b.pdf", true, Strings.T(ResultDoneKey)));
                break;
            case CompactWindowState.MissingOfficeTool:
                break;
            default:
                // No additional preview fields for unknown states.
                break;
        }
        State = previewState;
        OnPropertyChanged(nameof(HasSucceededOutputs));
        OnPropertyChanged(nameof(OthersSavedText));
        OnPropertyChanged(nameof(PasswordTitleText));
        OnPropertyChanged(nameof(PasswordSubtitleText));
        OnPropertyChanged(nameof(FileCounterText));
        OnPropertyChanged(nameof(WaitingDetailText));
        OnPropertyChanged(nameof(ShowAutoCloseHint));
        OnPropertyChanged(nameof(MissingOfficeFilesText));
    }

    // IConversionSession forwarding
    public bool IsRunning => Execution.IsRunning || _isPreparing;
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
