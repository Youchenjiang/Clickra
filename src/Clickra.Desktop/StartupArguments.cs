using System;
using System.Collections.Generic;
using System.IO;
using Clickra.Core.Application;

namespace Clickra.Desktop;

public sealed record StartupArguments(
    bool IsContextMenuMode,
    string? Command,
    bool Quiet,
    IReadOnlyList<string> Files)
{
    public static bool IsContextMenuInvocation(string[]? args)
    {
        if (args is null || args.Length == 0) return false;
        string candidate = args[0].Trim();
        return candidate.Length > 0 && ConvertCommandRegistry.IsKnownCommand(candidate);
    }

    public static StartupArguments Parse(string[]? args)
    {
        if (args is null || args.Length == 0)
        {
            return new StartupArguments(false, null, false, Array.Empty<string>());
        }

        string first = args[0].Trim();
        if (first.Length > 0 && ConvertCommandRegistry.IsKnownCommand(first))
        {
            string command = first.ToLowerInvariant();
            bool quiet = false;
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

            return new StartupArguments(true, command, quiet, files);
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
