using System;
using System.Collections.Generic;
using System.IO;

namespace Clickra.Desktop.ViewModels;

public sealed class CompactProgressViewModel : ViewModelBase
{
    public CompactProgressViewModel(string command, IReadOnlyList<string> files)
    {
        Command = command;
        Files = files;
        CurrentFileName = files.Count > 0 ? Path.GetFileName(files[0]) : string.Empty;
        ProgressPercent = 0;
    }

    public string Command { get; }

    public IReadOnlyList<string> Files { get; }

    public string CurrentFileName { get; }

    public double ProgressPercent { get; }

    public string ProgressText => $"{ProgressPercent:0}%";
}
