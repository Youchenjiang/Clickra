using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using Clickra.Core.Diagnostics;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>An Office process that could not be ended, so no other engine may start on the same file.</summary>
public sealed class OfficeProcessTerminationException : Exception
{
    public OfficeProcessTerminationException(string message) : base(message) { }
    public OfficeProcessTerminationException(string message, Exception innerException)
        : base(message, innerException) { }
}

/// <summary>Lists the running processes of an Office program and ends one that Clickra started.</summary>
internal interface IOfficeProcesses
{
    IReadOnlyCollection<int> GetIds(string appType);

    /// <summary>Ends the process only when it is still the program that Clickra started after the given time.</summary>
    void Terminate(int processId, string appType, DateTime startedAfterUtc);
}

/// <summary>
/// Whether Clickra started the Office process it is talking to, and which one it is. Written by the export
/// thread and read by the thread that waits for it.
/// </summary>
internal sealed class OfficeProcessOwnership
{
    private sealed record Decision(bool IsOwned, int? ProcessId);

    private volatile Decision? _decision;

    /// <summary>Null until the program has started and its owner is known.</summary>
    public bool? IsOwned => _decision?.IsOwned;

    /// <summary>The only process Clickra may end, or null when there is none or when it is not certain which one it is.</summary>
    public int? TerminableProcessId => _decision is { IsOwned: true } decision ? decision.ProcessId : null;

    public void MarkOwned(int? processId) => _decision = new Decision(true, processId);

    public void MarkShared() => _decision = new Decision(false, null);

    /// <summary>The process that appeared between two listings, or null when none or more than one did.</summary>
    internal static int? FindSingleSpawnedProcessId(
        IReadOnlyCollection<int> beforeIds,
        IReadOnlyCollection<int> afterIds)
    {
        int[] spawned = afterIds.Except(beforeIds).Take(2).ToArray();
        return spawned.Length == 1 ? spawned[0] : null;
    }
}

internal sealed class OfficeProcesses : IOfficeProcesses
{
    private const string LogArea = "OfficeInterop";
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(5);

    public static OfficeProcesses Instance { get; } = new();

    private OfficeProcesses()
    {
    }

    internal static string GetImageName(string appType) => appType switch
    {
        "Word" => "WINWORD",
        "Excel" => "EXCEL",
        "PowerPoint" => "POWERPNT",
        _ => throw new ArgumentOutOfRangeException(nameof(appType), appType, null)
    };

    public IReadOnlyCollection<int> GetIds(string appType)
    {
        Process[] running = Process.GetProcessesByName(GetImageName(appType));
        try
        {
            return running.Select(process => process.Id).ToArray();
        }
        finally
        {
            foreach (Process process in running)
                process.Dispose();
        }
    }

    public void Terminate(int processId, string appType, DateTime startedAfterUtc)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            if (!IsStartedByClickra(process, appType, startedAfterUtc))
                return;

            process.Kill();
            if (!process.WaitForExit(ExitTimeout))
                throw new OfficeProcessTerminationException("Microsoft Office process did not exit after termination; refusing concurrent fallback.");
        }
        catch (ArgumentException)
        {
            // The Office process already exited before termination.
        }
        catch (InvalidOperationException)
        {
            // The Office process exited between lookup and termination.
        }
        catch (Win32Exception ex)
        {
            throw new OfficeProcessTerminationException("Unable to terminate the Microsoft Office process; refusing concurrent fallback.", ex);
        }
    }

    private static bool IsStartedByClickra(Process process, string appType, DateTime startedAfterUtc)
    {
        if (process.HasExited ||
            !string.Equals(process.ProcessName, GetImageName(appType), StringComparison.OrdinalIgnoreCase) ||
            process.StartTime.ToUniversalTime() < startedAfterUtc - ClockTolerance)
        {
            return false;
        }

        // PowerPoint runs once per user: opening it during the export shows a window in the process Clickra started.
        if (appType != "PowerPoint" || process.MainWindowHandle == IntPtr.Zero)
            return true;

        ClickraLog.Warn(LogArea, "The PowerPoint window became visible to the user during the export; the process is left running.");
        return false;
    }
}
