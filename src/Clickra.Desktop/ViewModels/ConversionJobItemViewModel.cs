using System;
using System.Collections.Generic;
using System.IO;
using Clickra.Desktop.L10n;
using Clickra.Shared;

namespace Clickra.Desktop.ViewModels;

public sealed record ConversionJobItemPresentation(
    ActionItemViewModel Action,
    IReadOnlyList<FileItemViewModel> FileSteps,
    string FileSummaryHeader,
    string FileSummarySubtext,
    string PrimaryDomainColor);

public sealed record ConversionJobItemCallbacks(
    Action<ConversionJobItemViewModel> OnInspect,
    Action<ConversionJobItemViewModel> OnStop,
    Action<ConversionJobItemViewModel> OnOpenFolder,
    Action<ConversionJobItemViewModel> OnPrioritize,
    Action<ConversionJobItemViewModel> OnRemove);

/// <summary>Row view model for a job shown in the home screen's "進行中" section.</summary>
public sealed class ConversionJobItemViewModel : ViewModelBase
{
    private readonly ConversionJobItemCallbacks _callbacks;

    public ConversionJobItemViewModel(
        ConversionJobEntry entry,
        ConversionExecutionSession session,
        ConversionJobItemPresentation presentation,
        ConversionJobItemCallbacks callbacks)
    {
        Entry = entry;
        Session = session;
        Action = presentation.Action;
        FileSteps = presentation.FileSteps;
        FileSummaryHeader = presentation.FileSummaryHeader;
        FileSummarySubtext = presentation.FileSummarySubtext;
        PrimaryDomainColor = presentation.PrimaryDomainColor;
        _callbacks = callbacks;
    }

    public string? PreservedTaskId { get; set; }
    public IReadOnlySet<string> OpenPasswordFiles { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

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
    public string FeatureFill => "#2E" + PrimaryDomainColor.TrimStart('#');
    public string FeatureStroke => "#BF" + PrimaryDomainColor.TrimStart('#');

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

    public string NeedsAttentionText =>
        Entry.State == ConversionJobState.NeedsAttention
            ? Strings.T("ui_queue_needs_attention")
            : "";

    public string CompletedText =>
        Entry.Succeeded
            ? Strings.Count("ui_result_done_count", Entry.Spec.Files.Count)
            : Session.ResultSummary;

    public void Inspect() => _callbacks.OnInspect(this);

    public void Stop() => _callbacks.OnStop(this);

    public void OpenOutputFolder() => _callbacks.OnOpenFolder(this);

    public void Prioritize() => _callbacks.OnPrioritize(this);

    public void Remove() => _callbacks.OnRemove(this);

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
