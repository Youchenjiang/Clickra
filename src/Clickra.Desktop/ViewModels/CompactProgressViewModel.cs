using System;
using System.Collections.Generic;
using System.IO;

namespace Clickra.Desktop.ViewModels;

public sealed class CompactProgressViewModel : ViewModelBase, IConversionSession
{
    private readonly string _initialFileName;

    public CompactProgressViewModel(string command, IReadOnlyList<string> files)
    {
        Command = command;
        Files = files;
        _initialFileName = files.Count > 0 ? Path.GetFileName(files[0]) : string.Empty;
        Execution = new ConversionExecutionSession();
        Execution.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ConversionExecutionSession.ProgressPercent))
            {
                OnPropertyChanged(nameof(ProgressPercent));
                OnPropertyChanged(nameof(ProgressText));
            }
        };
    }

    public string Command { get; }

    public IReadOnlyList<string> Files { get; }

    public ConversionExecutionSession Execution { get; }

    public string CurrentFileName => Execution.FileIndex >= 0 && Execution.FileIndex < Files.Count
        ? Path.GetFileName(Files[Execution.FileIndex])
        : _initialFileName;

    public double ProgressPercent => Execution.ProgressPercent;

    public string ProgressText => $"{ProgressPercent:0}%";

    // IConversionSession forwarding
    public bool IsRunning => Execution.IsRunning;
    public string? TaskId => Execution.TaskId;
    public int FileIndex => Execution.FileIndex;
    public int FileCount => Execution.FileCount;
    public double Percent => Execution.Percent;
    public int RemainingCount => Execution.RemainingCount;
    public bool CanPause => Execution.CanPause;
    public void RequestPause() => Execution.RequestPause();
    public void Stop() => Execution.Stop();
    public event EventHandler? Changed
    {
        add => Execution.Changed += value;
        remove => Execution.Changed -= value;
    }
    public event EventHandler? Finished
    {
        add => Execution.Finished += value;
        remove => Execution.Finished -= value;
    }
}
