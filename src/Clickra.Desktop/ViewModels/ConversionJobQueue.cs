using System;
using System.Collections.Generic;
using System.Linq;
using Clickra.Shared;

namespace Clickra.Desktop.ViewModels;

/// <summary>Lifecycle state of a job managed by <see cref="ConversionJobQueue"/>.</summary>
public enum ConversionJobState
{
    Queued,
    Running,
    PausedYielded,
    NeedsAttention,
    Completed,
}

/// <summary>Reason why a non-running job is waiting.</summary>
public enum ConversionQueueWaitReason
{
    None,
    ConcurrencyLimit,
    EngineBusy,
    YieldedToPriorityJob,
}

/// <summary>Immutable job definition captured when the user starts an action.</summary>
public sealed record ConversionJobSpec(
    string Command,
    string DisplayTitle,
    IReadOnlyList<string> Files,
    IReadOnlyDictionary<string, object> Options,
    IReadOnlyDictionary<string, string>? RenamedMap,
    IReadOnlySet<ConversionToolKind> ToolKinds,
    string? OutputDirectory = null)
{
    public ConversionJobSpec(
        string command,
        string displayTitle,
        IReadOnlyList<string> files,
        IReadOnlyDictionary<string, object> options,
        IReadOnlyDictionary<string, string>? renamedMap,
        ConversionToolKind toolKind,
        string? outputDirectory = null)
        : this(command, displayTitle, files, options, renamedMap, new HashSet<ConversionToolKind> { toolKind }, outputDirectory)
    {
    }
}

/// <summary>Tracked job entry inside <see cref="ConversionJobQueue"/>.</summary>
public sealed class ConversionJobEntry
{
    public ConversionJobEntry(Guid id, ConversionJobSpec spec, long sequence)
    {
        Id = id;
        Spec = spec;
        Sequence = sequence;
    }

    public Guid Id { get; }
    public ConversionJobSpec Spec { get; }
    public long Sequence { get; }
    public long StartedSequence { get; internal set; }
    public ConversionJobState State { get; internal set; } = ConversionJobState.Queued;
    public ConversionQueueWaitReason WaitReason { get; internal set; } = ConversionQueueWaitReason.None;
    public ConversionToolKind? WaitingEngine { get; internal set; }
    public Guid? PreemptedByJobId { get; internal set; }
    public string? PreemptedByTitle { get; internal set; }
    public bool PauseForYieldRequested { get; internal set; }
    public int NextFileIndex { get; internal set; }
    public bool Succeeded { get; internal set; }
    public bool StoppedByUser { get; internal set; }
    public bool IsPrioritized { get; internal set; }
}

/// <summary>
/// Pure-logic job queue for MainWindow conversions: enforces max 2 concurrent jobs,
/// per-tool quotas, engine skip-ahead scheduling, and "先做這個" preemption/resume.
/// </summary>
public sealed class ConversionJobQueue
{
    public const int MaxConcurrentJobs = 2;

    private readonly List<ConversionJobEntry> _jobs = [];
    private long _nextSequence;
    private long _nextStartedSequence;
    private Guid? _pendingPreemptorId;

    public IReadOnlyList<ConversionJobEntry> Jobs => _jobs;

    public int RunningCount => _jobs.Count(j => j.State == ConversionJobState.Running);

    public int QueuedCount => _jobs.Count(j => j.State is ConversionJobState.Queued or ConversionJobState.PausedYielded);

    public static int GetToolQuota(ConversionToolKind toolKind) => toolKind switch
    {
        ConversionToolKind.PowerPoint => 1,
        ConversionToolKind.LibreOffice => 1,
        ConversionToolKind.Word => 2,
        ConversionToolKind.Excel => 2,
        ConversionToolKind.PdfAndImage => 2,
        _ => 2,
    };

    public ConversionJobEntry Enqueue(ConversionJobSpec spec)
    {
        var entry = new ConversionJobEntry(Guid.NewGuid(), spec, ++_nextSequence);
        _jobs.Add(entry);
        TrySchedule();
        return entry;
    }

    public bool Remove(Guid jobId)
    {
        int idx = _jobs.FindIndex(j => j.Id == jobId && j.State == ConversionJobState.Queued);
        if (idx < 0) return false;
        _jobs.RemoveAt(idx);
        if (_pendingPreemptorId == jobId)
        {
            _pendingPreemptorId = null;
        }
        foreach (ConversionJobEntry victim in _jobs.Where(j => j.PreemptedByJobId == jobId))
        {
            victim.PauseForYieldRequested = false;
            victim.PreemptedByJobId = null;
            victim.PreemptedByTitle = null;
        }
        TrySchedule();
        return true;
    }

    public bool RemoveCompleted(Guid jobId)
    {
        int idx = _jobs.FindIndex(j => j.Id == jobId && j.State == ConversionJobState.Completed);
        if (idx < 0) return false;
        _jobs.RemoveAt(idx);
        return true;
    }

    /// <summary>
    /// Requests "先做這個" on a queued job: starts immediately if capacity &amp; engine quota allow;
    /// otherwise asks the most recently started running job to yield after its current file.
    /// </summary>
    public bool Prioritize(Guid jobId)
    {
        var target = _jobs.FirstOrDefault(j => j.Id == jobId && j.State == ConversionJobState.Queued);
        if (target is null) return false;

        target.IsPrioritized = true;
        if (CanStart(target))
        {
            StartJob(target);
            RefreshWaitReasons();
            return true;
        }

        ConversionJobEntry? victim = SelectPreemptionVictim(target.Spec.ToolKinds);
        if (victim is null) return false;

        victim.PauseForYieldRequested = true;
        victim.PreemptedByJobId = target.Id;
        victim.PreemptedByTitle = target.Spec.DisplayTitle;
        _pendingPreemptorId = target.Id;
        RefreshWaitReasons();
        return true;
    }

    public void MarkYielded(Guid jobId, int nextFileIndex)
    {
        var job = _jobs.FirstOrDefault(j => j.Id == jobId && j.State == ConversionJobState.Running);
        if (job is null) return;

        job.PauseForYieldRequested = false;
        if (nextFileIndex >= job.Spec.Files.Count)
        {
            FinishRunningJob(job, succeeded: true, stoppedByUser: false);
            return;
        }

        job.NextFileIndex = Math.Max(0, nextFileIndex);
        job.State = ConversionJobState.PausedYielded;
        job.WaitReason = ConversionQueueWaitReason.YieldedToPriorityJob;
        job.WaitingEngine = null;
        TrySchedule();
    }

    public void MarkNeedsAttention(Guid jobId)
    {
        var job = _jobs.FirstOrDefault(j => j.Id == jobId && j.State == ConversionJobState.Running);
        if (job is null) return;

        job.PauseForYieldRequested = false;
        job.State = ConversionJobState.NeedsAttention;
        job.WaitReason = ConversionQueueWaitReason.None;
        job.WaitingEngine = null;
        ReleaseYieldedWaiters(job.Id);
        TrySchedule();
    }

    public void MarkCompleted(Guid jobId, bool succeeded)
    {
        var job = _jobs.FirstOrDefault(j => j.Id == jobId && j.State is ConversionJobState.Running or ConversionJobState.NeedsAttention);
        if (job is null) return;
        FinishRunningJob(job, succeeded, stoppedByUser: false);
    }

    public void MarkStopped(Guid jobId)
    {
        var job = _jobs.FirstOrDefault(j => j.Id == jobId && j.State is ConversionJobState.Running or ConversionJobState.PausedYielded or ConversionJobState.NeedsAttention);
        if (job is null) return;
        FinishRunningJob(job, succeeded: false, stoppedByUser: true);
    }

    public IReadOnlyList<ConversionJobEntry> TrySchedule()
    {
        var started = new List<ConversionJobEntry>();
        while (RunningCount < MaxConcurrentJobs)
        {
            ConversionJobEntry? next = PickNextEligibleJob();
            if (next is null) break;
            StartJob(next);
            started.Add(next);
        }
        RefreshWaitReasons();
        return started;
    }

    private void FinishRunningJob(ConversionJobEntry job, bool succeeded, bool stoppedByUser)
    {
        job.PauseForYieldRequested = false;
        job.State = ConversionJobState.Completed;
        job.Succeeded = succeeded;
        job.StoppedByUser = stoppedByUser;
        job.WaitReason = ConversionQueueWaitReason.None;
        job.WaitingEngine = null;
        ReleaseYieldedWaiters(job.Id);
        TrySchedule();
    }

    private void ReleaseYieldedWaiters(Guid finishedJobId)
    {
        foreach (var waiter in _jobs.Where(j => j.State == ConversionJobState.PausedYielded && j.PreemptedByJobId == finishedJobId))
        {
            waiter.PreemptedByJobId = null;
            waiter.PreemptedByTitle = null;
        }
    }

    private ConversionJobEntry? PickNextEligibleJob()
    {
        if (_pendingPreemptorId is { } preemptorId)
        {
            var preemptor = _jobs.FirstOrDefault(j => j.Id == preemptorId && j.State == ConversionJobState.Queued);
            if (preemptor is not null && CanStart(preemptor))
            {
                _pendingPreemptorId = null;
                return preemptor;
            }
        }

        var unblockedYielded = _jobs
            .Where(j => j.State == ConversionJobState.PausedYielded && j.PreemptedByJobId is null)
            .OrderBy(j => j.StartedSequence)
            .FirstOrDefault(CanStart);
        if (unblockedYielded is not null) return unblockedYielded;

        var prioritizedQueued = _jobs
            .Where(j => j.State == ConversionJobState.Queued && j.IsPrioritized)
            .OrderBy(j => j.Sequence)
            .FirstOrDefault(CanStart);
        if (prioritizedQueued is not null) return prioritizedQueued;

        return _jobs
            .Where(j => j.State == ConversionJobState.Queued)
            .OrderBy(j => j.Sequence)
            .FirstOrDefault(CanStart);
    }

    private bool CanStart(ConversionJobEntry job)
    {
        if (RunningCount >= MaxConcurrentJobs) return false;
        foreach (ConversionToolKind tool in job.Spec.ToolKinds)
        {
            int engineRunning = _jobs.Count(j => j.State == ConversionJobState.Running && j.Spec.ToolKinds.Contains(tool));
            if (engineRunning >= GetToolQuota(tool)) return false;
        }
        return true;
    }

    private void StartJob(ConversionJobEntry job)
    {
        job.State = ConversionJobState.Running;
        job.IsPrioritized = false;
        job.PauseForYieldRequested = false;
        job.WaitReason = ConversionQueueWaitReason.None;
        job.WaitingEngine = null;
        job.StartedSequence = ++_nextStartedSequence;
        if (_pendingPreemptorId == job.Id)
        {
            _pendingPreemptorId = null;
        }
    }

    private ConversionJobEntry? SelectPreemptionVictim(IReadOnlySet<ConversionToolKind> targetTools)
    {
        var blockedTools = targetTools
            .Where(tool => _jobs.Count(j => j.State == ConversionJobState.Running && j.Spec.ToolKinds.Contains(tool)) >= GetToolQuota(tool))
            .ToHashSet();

        IEnumerable<ConversionJobEntry> candidates = _jobs.Where(j => j.State == ConversionJobState.Running);
        if (blockedTools.Count > 0)
        {
            candidates = candidates.Where(j => j.Spec.ToolKinds.Any(blockedTools.Contains));
        }
        return candidates.OrderByDescending(j => j.StartedSequence).FirstOrDefault();
    }

    private void RefreshWaitReasons()
    {
        foreach (var job in _jobs)
        {
            if (job.State == ConversionJobState.PausedYielded)
            {
                if (job.PreemptedByJobId is not null)
                {
                    job.WaitReason = ConversionQueueWaitReason.YieldedToPriorityJob;
                    job.WaitingEngine = null;
                }
                else
                {
                    (job.WaitReason, job.WaitingEngine) = GetCapacityWaitReason(job.Spec.ToolKinds);
                }
            }
            else if (job.State == ConversionJobState.Queued)
            {
                (job.WaitReason, job.WaitingEngine) = GetCapacityWaitReason(job.Spec.ToolKinds);
            }
        }
    }

    private (ConversionQueueWaitReason Reason, ConversionToolKind? WaitingEngine) GetCapacityWaitReason(
        IReadOnlySet<ConversionToolKind> toolKinds)
    {
        ConversionToolKind? dedicatedBusy = toolKinds
            .Where(tool => GetToolQuota(tool) < MaxConcurrentJobs && IsToolQuotaFull(tool))
            .Cast<ConversionToolKind?>()
            .FirstOrDefault();
        if (dedicatedBusy is { } busyDedicated)
        {
            return (ConversionQueueWaitReason.EngineBusy, busyDedicated);
        }

        if (RunningCount >= MaxConcurrentJobs)
        {
            return (ConversionQueueWaitReason.ConcurrencyLimit, null);
        }

        ConversionToolKind? anyBusy = toolKinds
            .Where(IsToolQuotaFull)
            .Cast<ConversionToolKind?>()
            .FirstOrDefault();
        return anyBusy is { } busyEngine
            ? (ConversionQueueWaitReason.EngineBusy, busyEngine)
            : (ConversionQueueWaitReason.ConcurrencyLimit, null);
    }

    private bool IsToolQuotaFull(ConversionToolKind tool) =>
        _jobs.Count(j => j.State == ConversionJobState.Running && j.Spec.ToolKinds.Contains(tool)) >= GetToolQuota(tool);
}
