using System;
using System.Collections.Generic;
using System.IO;
using Clickra.Core.Application;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop;

public sealed record StartupArguments(
    bool IsContextMenuMode,
    string? Command,
    bool Quiet,
    IReadOnlyList<string> Files,
    CompactWindowState? PreviewState = null)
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
        if (IsRegisteredCommand(first))
        {
            string command = first.ToLowerInvariant();
            bool quiet = false;
            CompactWindowState? previewState = null;
            var files = new List<string>();

            for (int i = 1; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg)) continue;

                if (string.Equals(arg, "--quiet", StringComparison.OrdinalIgnoreCase))
                {
                    quiet = true;
                    continue;
                }

                if (string.Equals(arg, "--preview-state", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    if (Enum.TryParse<CompactWindowState>(args[++i], ignoreCase: true, out CompactWindowState parsed))
                    {
                        previewState = parsed;
                    }
                    continue;
                }

                if (arg.StartsWith("--", StringComparison.Ordinal))
                {
                    continue;
                }

                if (Directory.Exists(arg))
                {
                    foreach (string expanded in ConvertCommandRegistry.ExpandDirectoryArguments(command, new[] { arg }))
                    {
                        files.Add(Path.GetFullPath(expanded));
                    }
                }
                else if (File.Exists(arg))
                {
                    files.Add(Path.GetFullPath(arg));
                }
                else
                {
                    files.Add(arg);
                }
            }

            return new StartupArguments(true, command, quiet, files, previewState);
        }

        var normalFiles = new List<string>();
        foreach (string arg in args)
        {
            if (File.Exists(arg))
            {
                normalFiles.Add(Path.GetFullPath(arg));
            }
        }

        return new StartupArguments(false, null, false, normalFiles);
    }
}
