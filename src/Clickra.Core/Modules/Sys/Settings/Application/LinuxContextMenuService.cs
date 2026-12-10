using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Clickra.Core.Modules.Sys.Settings.Application;

/// <summary>
/// Manages per-user Linux file manager context menu entries for Nautilus, Nemo, KDE Dolphin, and Thunar.
/// Uses an explicit marker comment so uninstall and path-refresh never touch unrelated user scripts.
/// </summary>
public static class LinuxContextMenuService
{
    public const string ManagedMarker = "# clickra-managed-context-menu";
    private const string NautilusScriptName = "Process with Clickra";
    private const string NemoActionName = "clickra.nemo_action";
    private const string DesktopFileName = "clickra.desktop";

    public static string ResolveDataHome(string? xdgDataHomeOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(xdgDataHomeOverride))
            return xdgDataHomeOverride;

        string? env = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(env))
            return env;

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".local", "share");
    }

    public static IReadOnlyList<string> GetTargetPaths(string? xdgDataHomeOverride = null)
    {
        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        return
        [
            Path.Combine(dataHome, "nautilus", "scripts", NautilusScriptName),
            Path.Combine(dataHome, "nemo", "actions", NemoActionName),
            Path.Combine(dataHome, "kio", "servicemenus", DesktopFileName),
            Path.Combine(dataHome, "Thunar", "sendto", DesktopFileName),
        ];
    }

    public static bool IsInstalled(string? xdgDataHomeOverride = null)
    {
        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        if (GetTargetPaths(dataHome).Any(IsClickraManagedFile))
            return true;

        string nautilusDir = Path.Combine(dataHome, "nautilus", "scripts");
        if (Directory.Exists(nautilusDir))
        {
            foreach (string file in Directory.EnumerateFiles(nautilusDir))
            {
                if (IsClickraManagedFile(file))
                    return true;
            }
        }
        return false;
    }

    public static void Install(string executablePath, string entryTitle, string? xdgDataHomeOverride = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            throw new ArgumentException("Executable path must not be empty.", nameof(executablePath));

        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        string title = string.IsNullOrWhiteSpace(entryTitle) ? NautilusScriptName : entryTitle.Trim();
        string quotedExe = QuotePosixShellArg(executablePath);
        string desktopExe = QuoteDesktopExecArg(executablePath);

        string nautilusPath = Path.Combine(dataHome, "nautilus", "scripts", NautilusScriptName);
        WriteManagedFile(nautilusPath, BuildNautilusScript(quotedExe));
        TrySetExecutableMode(nautilusPath);

        string nemoPath = Path.Combine(dataHome, "nemo", "actions", NemoActionName);
        WriteManagedFile(nemoPath, BuildNemoAction(title, desktopExe));

        string kdePath = Path.Combine(dataHome, "kio", "servicemenus", DesktopFileName);
        WriteManagedFile(kdePath, BuildKdeServiceMenu(title, desktopExe));

        string thunarPath = Path.Combine(dataHome, "Thunar", "sendto", DesktopFileName);
        WriteManagedFile(thunarPath, BuildThunarSendTo(title, desktopExe));
    }

    public static int Uninstall(string? xdgDataHomeOverride = null)
    {
        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        int removed = 0;

        foreach (string path in GetTargetPaths(dataHome))
        {
            if (IsClickraManagedFile(path))
            {
                System.IO.File.Delete(path);
                removed++;
            }
        }

        string nautilusDir = Path.Combine(dataHome, "nautilus", "scripts");
        if (Directory.Exists(nautilusDir))
        {
            foreach (string file in Directory.EnumerateFiles(nautilusDir))
            {
                if (IsClickraManagedFile(file))
                {
                    System.IO.File.Delete(file);
                    removed++;
                }
            }
        }

        return removed;
    }

    public static bool RefreshExecutablePathIfInstalled(string executablePath, string entryTitle, string? xdgDataHomeOverride = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            return false;

        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        if (!IsInstalled(dataHome))
            return false;

        string quotedExe = QuotePosixShellArg(executablePath);
        string desktopExe = QuoteDesktopExecArg(executablePath);
        bool needsRefresh = false;

        foreach (string path in GetTargetPaths(dataHome))
        {
            if (!IsClickraManagedFile(path))
            {
                needsRefresh = true;
                break;
            }
            string content = System.IO.File.ReadAllText(path);
            bool matches = path.EndsWith(NautilusScriptName, StringComparison.Ordinal)
                ? content.Contains(quotedExe, StringComparison.Ordinal)
                : content.Contains(desktopExe, StringComparison.Ordinal);
            if (!matches)
            {
                needsRefresh = true;
                break;
            }
        }

        if (!needsRefresh)
            return false;

        Install(executablePath, entryTitle, dataHome);
        return true;
    }

    public static bool IsClickraManagedFile(string path)
    {
        if (!System.IO.File.Exists(path))
            return false;
        try
        {
            string content = System.IO.File.ReadAllText(path);
            return content.Contains(ManagedMarker, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    private static void WriteManagedFile(string path, string content)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        System.IO.File.WriteAllText(path, content);
    }

    private static void TrySetExecutableMode(string path)
    {
        if (OperatingSystem.IsWindows())
            return;
        try
        {
            System.IO.File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
        catch
        {
            // Best-effort on filesystems without POSIX permissions.
        }
    }

    private static string BuildNautilusScript(string quotedExe) =>
        "#!/usr/bin/env bash\n" +
        $"{ManagedMarker}\n" +
        "set -euo pipefail\n" +
        "files=()\n" +
        "while IFS= read -r line; do\n" +
        "  [[ -n \"$line\" ]] && files+=(\"$line\")\n" +
        "done <<< \"${NAUTILUS_SCRIPT_SELECTED_FILE_PATHS:-}\"\n" +
        $"exec {quotedExe} \"${{files[@]}}\"\n";

    private static string BuildNemoAction(string title, string desktopExe) =>
        $"{ManagedMarker}\n" +
        "[Nemo Action]\n" +
        $"Name={title}\n" +
        $"Exec={desktopExe} %F\n" +
        "Selection=any\n" +
        "Extensions=any;\n";

    private static string BuildKdeServiceMenu(string title, string desktopExe) =>
        $"{ManagedMarker}\n" +
        "[Desktop Entry]\n" +
        "Type=Service\n" +
        "MimeType=application/octet-stream;\n" +
        "Actions=ProcessWithClickra\n\n" +
        "[Desktop Action ProcessWithClickra]\n" +
        $"Name={title}\n" +
        $"Exec={desktopExe} %F\n";

    private static string BuildThunarSendTo(string title, string desktopExe) =>
        $"{ManagedMarker}\n" +
        "[Desktop Entry]\n" +
        "Type=Application\n" +
        $"Name={title}\n" +
        $"Exec={desktopExe} %F\n";

    private static string QuotePosixShellArg(string path) =>
        "'" + path.Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";

    private static string QuoteDesktopExecArg(string path) =>
        "\"" + path.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
