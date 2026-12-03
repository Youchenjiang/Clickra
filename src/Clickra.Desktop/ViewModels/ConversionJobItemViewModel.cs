using System;
using System.Collections.Generic;
using System.IO;
using Clickra.Desktop.L10n;
using Clickra.Shared;

namespace Clickra.Desktop.ViewModels;

/// <summary>Row view model for a job shown in the home screen's "進行中" section.</summary>
public sealed class ConversionJobItemViewModel : ViewModelBase
{
    private readonly Action<ConversionJobItemViewModel> _onInspect;
    private readonly Action<ConversionJobItemViewModel> _onStop;
    private readonly Action<ConversionJobItemViewModel> _onOpenFolder;
    private readonly Action<ConversionJobItemViewModel> _onPrioritize;
    private readonly Action<ConversionJobItemViewModel> _onRemove;

    public ConversionJobItemViewModel(
        ConversionJobEntry entry,
        ConversionExecutionSession session,
        ActionItemViewModel action,
        IReadOnlyList<FileItemViewModel> fileSteps,
        string fileSummaryHeader,
        string fileSummarySubtext,
        string primaryDomainColor,
        Action<ConversionJobItemViewModel> onInspect,
        Action<ConversionJobItemViewModel> onStop,
        Action<ConversionJobItemViewModel> onOpenFolder,
        Action<ConversionJobItemViewModel> onPrioritize,
        Action<ConversionJobItemViewModel> onRemove)
    {
        Entry = entry;
        Session = session;
        Action = action;
        FileSteps = fileSteps;
        FileSummaryHeader = fileSummaryHeader;
        FileSummarySubtext = fileSummarySubtext;
        PrimaryDomainColor = primaryDomainColor;
        _onInspect = onInspect;
        _onStop = onStop;
        _onOpenFolder = onOpenFolder;
        _onPrioritize = onPrioritize;
        _onRemove = onRemove;
    }

    public string? PreservedTaskId { get; set; }

    public ConversionJobEntry Entry { get; }
    public ConversionExecutionSession Session { get; }
    public ActionItemViewModel Action { get; }
    public IReadOnlyList<FileItemViewModel> FileSteps { get; }
    public string FileSummaryHeader { get; }
    public string FileSummarySubtext { get; }
    public string PrimaryDomainColor { get; }

    public Guid Id => Entry.Id;
    public string Command => Entry.Spec.Command;
    public string FeatureName => Action.Name;
    public Avalonia.Media.IImage? FeatureIcon => FeatureIcons.Get(Command.Replace('_', '-'));
    public string FeatureFill => "#2E" + Action.ColorHex.TrimStart('#');
    public string FeatureStroke => "#BF" + Action.ColorHex.TrimStart('#');

    public string FilesSummary
    {
        get
        {
            if (Entry.Spec.Files.Count == 0) return "";
            string first = Path.GetFileName(Entry.Spec.Files[0]);
            return Entry.Spec.Files.Count == 1
                ? first
                : Strings.F("ui_queue_files_summary", ("name", first), ("count", Entry.Spec.Files.Count));
        }
    }

    private bool IsWaitingCrossProcessEngine =>
        Entry.State == ConversionJobState.Running &&
        Session.IsWaitingForEngine &&
        !string.IsNullOrWhiteSpace(Session.WaitingEngineName);

    public bool IsRunning => Entry.State == ConversionJobState.Running && !IsWaitingCrossProcessEngine;

    public bool IsQueued =>
        Entry.State is ConversionJobState.Queued or ConversionJobState.PausedYielded ||
        IsWaitingCrossProcessEngine;

    public bool CanPrioritize => Entry.State == ConversionJobState.Queued && !IsWaitingCrossProcessEngine;

    public bool CanRemove => Entry.State == ConversionJobState.Queued && !IsWaitingCrossProcessEngine;

    public bool CanStopYielded => Entry.State == ConversionJobState.PausedYielded;

    public bool IsNeedsAttention => Entry.State == ConversionJobState.NeedsAttention;

    public bool IsCompleted => Entry.State == ConversionJobState.Completed;

    public bool ShowCompletedSuccessIcon => IsCompleted && Entry.Succeeded;

    public bool ShowCompletedWarningIcon => IsCompleted && !Entry.Succeeded;

    public double ProgressPercent => Session.ProgressPercent;

    public string ProgressText
    {
        get
        {
            int total = Math.Max(1, Entry.Spec.Files.Count);
            int current = Math.Clamp(Session.FileIndex + 1, 1, total);
            return Strings.F("ui_queue_file_progress", ("current", current), ("total", total));
        }
    }

    public string WaitStatusText
    {
        get
        {
            if (IsWaitingCrossProcessEngine)
            {
                return Strings.F("ui_queue_waiting_engine", ("engine", Session.WaitingEngineName!));
            }
            if (Entry.State is not (ConversionJobState.Queued or ConversionJobState.PausedYielded))
            {
                return "";
            }
            return Entry.WaitReason switch
            {
                ConversionQueueWaitReason.EngineBusy when Entry.WaitingEngine is { } eng =>
                    Strings.F("ui_queue_waiting_engine", ("engine", FormatEngineName(eng))),
                ConversionQueueWaitReason.YieldedToPriorityJob =>
                    Strings.F("ui_queue_waiting_yielded", ("name", Entry.PreemptedByTitle ?? "")),
                _ => Strings.T("ui_queue_waiting_concurrency"),
            };
        }
    }

    public string NeedsAttentionText => Strings.T("ui_queue_needs_attention");

    public string CompletedText =>
        Entry.Succeeded
            ? Strings.Count("ui_result_done_count", Entry.Spec.Files.Count)
            : Session.ResultSummary;

    public void Inspect() => _onInspect(this);

    public void Stop() => _onStop(this);

    public void OpenOutputFolder() => _onOpenFolder(this);

    public void Prioritize() => _onPrioritize(this);

    public void Remove() => _onRemove(this);

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsQueued));
        OnPropertyChanged(nameof(CanPrioritize));
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(CanStopYielded));
        OnPropertyChanged(nameof(IsNeedsAttention));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(ShowCompletedSuccessIcon));
        OnPropertyChanged(nameof(ShowCompletedWarningIcon));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(WaitStatusText));
        OnPropertyChanged(nameof(CompletedText));
    }

    private static string FormatEngineName(ConversionToolKind tool) => tool switch
    {
        ConversionToolKind.PowerPoint => "PowerPoint",
        ConversionToolKind.LibreOffice => "LibreOffice",
        ConversionToolKind.Word => "Word",
        ConversionToolKind.Excel => "Excel",
        _ => tool.ToString(),
    };
}
