using System;
using System.Diagnostics;
using System.IO;
using Clickra.Core;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Desktop.ViewModels;

/// <summary>Opens things outside the app. Tests replace it, so that nothing really opens.</summary>
public interface IExternalOpener
{
    /// <summary>Opens a file, folder or web address with the app the system uses for it.</summary>
    void Open(string target);

    /// <summary>Opens the folder of a file with the file selected; on Linux just the folder.</summary>
    void Reveal(string file);
}

/// <summary>
/// Opens things with the file manager and the browser of this computer.
/// Best effort: a machine without a browser or file manager just does nothing.
/// </summary>
/// <param name="start">Starts a program. Tests replace it to see what would start.</param>
/// <param name="platform">The system to open things on; the current one when not given.</param>
public sealed class ExternalOpener(Action<ProcessStartInfo>? start = null, DesktopPlatform? platform = null) : IExternalOpener
{
    private readonly Action<ProcessStartInfo> _start = start ?? (info => Process.Start(info)?.Dispose());
    private readonly DesktopPlatform _platform = platform ?? PlatformCapabilityCatalog.GetCurrentPlatform();

    public void Open(string target)
    {
        ProcessStartInfo? info = _platform switch
        {
            DesktopPlatform.Windows => new ProcessStartInfo { FileName = target, UseShellExecute = true },
            DesktopPlatform.MacOS => new ProcessStartInfo(SystemPaths.MacOpen, $"\"{target}\""),
            DesktopPlatform.Linux => new ProcessStartInfo(SystemPaths.LinuxXdgOpen, $"\"{target}\""),
            _ => null,
        };
        TryStart(info);
    }

    public void Reveal(string file)
    {
        ProcessStartInfo? info = _platform switch
        {
            DesktopPlatform.Windows => new ProcessStartInfo(SystemPaths.Explorer, $"/select,\"{file}\"") { UseShellExecute = true },
            DesktopPlatform.MacOS => new ProcessStartInfo(SystemPaths.MacOpen, $"-R \"{file}\""),
            _ => null,
        };
        if (!TryStart(info) && Path.GetDirectoryName(file) is { Length: > 0 } folder) Open(folder);
    }

    private bool TryStart(ProcessStartInfo? info)
    {
        if (info is null) return false;
        try
        {
            _start(info);
            return true;
        }
        catch (Exception) // skipcq: CS-R1008
        {
            return false;
        }
    }
}
