using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Clickra.Core.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop;

/// <param name="Files">What to process. A folder is replaced by its files, except for renaming, which renames the folder.</param>
/// <param name="FromFolders">Whether <paramref name="Files"/> came from a selected folder, at least in part.</param>
public sealed record StartupArguments(
    bool IsContextMenuMode,
    string? Command,
    bool Quiet,
    IReadOnlyList<string> Files,
    CompactWindowState? PreviewState = null,
    bool OpenFullWindow = false,
    string? ShowTaskId = null,
    bool FromFolders = false)
{
    public static bool IsContextMenuInvocation(string[]? args)
    {
        if (args is null || args.Length == 0) return false;
        string candidate = args[0].Trim();
        return IsRegisteredCommand(candidate);
    }

    private static bool IsRegisteredCommand(string candidate) =>
        candidate.Length > 0 &&
        (ConvertCommandRegistry.IsKnownCommand(candidate) ||
         ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(candidate));

    public static StartupArguments Parse(string[]? args)
    {
        if (args is null || args.Length == 0)
        {
            return new StartupArguments(false, null, false, Array.Empty<string>());
        }

        string first = args[0].Trim();
        if (string.Equals(first, "--show-task", StringComparison.OrdinalIgnoreCase) && args.Length >= 2)
        {
            string taskId = args[1].Trim();
            if (taskId.Length > 0)
            {
                return new StartupArguments(false, null, false, Array.Empty<string>(), ShowTaskId: taskId);
            }
        }

        if (string.Equals(first, "--open-action", StringComparison.OrdinalIgnoreCase) && args.Length >= 2)
        {
            string openCmd = args[1].Trim();
            if (IsRegisteredCommand(openCmd))
            {
                var openFiles = CollectFiles(openCmd.ToLowerInvariant(), args, startIndex: 2, out _, out _);
                return new StartupArguments(true, openCmd.ToLowerInvariant(), false, openFiles.Files, OpenFullWindow: true);
            }
        }

        if (IsRegisteredCommand(first))
        {
            string command = first.ToLowerInvariant();
            var (files, fromFolders) = CollectFiles(command, args, startIndex: 1, out bool quiet, out CompactWindowState? previewState);
            return new StartupArguments(true, command, quiet, files, previewState, FromFolders: fromFolders);
        }

        // The main window adds the files of a folder itself, the same as when it is dropped there.
        var normalFiles = args.Where(Path.Exists).Select(Path.GetFullPath).ToList();
        return new StartupArguments(false, null, false, normalFiles);
    }

    private static (List<string> Files, bool FromFolders) CollectFiles(
        string command,
        string[] args,
        int startIndex,
        out bool quiet,
        out CompactWindowState? previewState)
    {
        quiet = false;
        previewState = null;
        var files = new List<string>();
        bool fromFolders = false;
        int i = startIndex;

        while (i < args.Length)
        {
            string arg = args[i];
            i++;
            if (string.IsNullOrWhiteSpace(arg)) continue;

            if (string.Equals(arg, "--quiet", StringComparison.OrdinalIgnoreCase))
            {
                quiet = true;
                continue;
            }

            if (string.Equals(arg, "--preview-state", StringComparison.OrdinalIgnoreCase) && i < args.Length)
            {
                if (Enum.TryParse<CompactWindowState>(args[i], ignoreCase: true, out CompactWindowState parsed))
                {
                    previewState = parsed;
                }
                i++;
                continue;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            fromFolders |= AddResolvedPath(command, arg, files);
        }

        // A file can be selected together with the folder it is in.
        return (fromFolders ? files.Distinct(PathComparer).ToList() : files, fromFolders);
    }

    private static StringComparer PathComparer =>
        OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>Adds one argument and says whether it was a folder.</summary>
    private static bool AddResolvedPath(string command, string arg, List<string> files)
    {
        if (Directory.Exists(arg))
        {
            files.AddRange(ConvertWorkspaceController.ExpandLaunchArguments(command, [Path.TrimEndingDirectorySeparator(Path.GetFullPath(arg))]));
            return true;
        }

        files.Add(File.Exists(arg) ? Path.GetFullPath(arg) : arg);
        return false;
    }
}
