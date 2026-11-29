using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Clickra.Core.Application;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop;

public sealed record StartupArguments(
    bool IsContextMenuMode,
    string? Command,
    bool Quiet,
    IReadOnlyList<string> Files,
    CompactWindowState? PreviewState = null,
    bool OpenFullWindow = false,
    string? ShowTaskId = null)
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
                return new StartupArguments(true, openCmd.ToLowerInvariant(), false, openFiles, null, OpenFullWindow: true);
            }
        }

        if (IsRegisteredCommand(first))
        {
            string command = first.ToLowerInvariant();
            var files = CollectFiles(command, args, startIndex: 1, out bool quiet, out CompactWindowState? previewState);
            return new StartupArguments(true, command, quiet, files, previewState);
        }

        var normalFiles = args.Where(File.Exists).Select(Path.GetFullPath).ToList();
        return new StartupArguments(false, null, false, normalFiles);
    }

    private static List<string> CollectFiles(
        string command,
        string[] args,
        int startIndex,
        out bool quiet,
        out CompactWindowState? previewState)
    {
        quiet = false;
        previewState = null;
        var files = new List<string>();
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

            AddResolvedPath(command, arg, files);
        }

        return files;
    }

    private static void AddResolvedPath(string command, string arg, List<string> files)
    {
        if (Directory.Exists(arg))
        {
            foreach (string expanded in ConvertCommandRegistry.ExpandDirectoryArguments(command, new[] { arg }))
            {
                files.Add(Path.GetFullPath(expanded));
            }
            return;
        }

        files.Add(File.Exists(arg) ? Path.GetFullPath(arg) : arg);
    }
}
