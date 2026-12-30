using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Clickra.Core.Modules.Sys.Settings.Application;

/// <summary>
/// Manages per-user Linux file manager context menu entries for Nautilus, Nemo, KDE Dolphin, and Thunar.
/// Uses an explicit marker comment so uninstall and path/language refresh never touch unrelated user scripts.
/// </summary>
public static class LinuxContextMenuService
{
    public const string ManagedMarker = "# clickra-managed-context-menu";
    private const string DefaultScriptName = "Process with Clickra";
    private const string NautilusDirName = "nautilus";
    private const string ScriptsDirName = "scripts";
    private const string NemoActionName = "clickra.nemo_action";
    private const string DesktopFileName = "clickra.desktop";
    private const string KdeMenuDirName = "servicemenus";

    /// <summary>Dolphin shows the entry on a folder only when it is listed; the other file managers include folders.</summary>
    private const string FolderMimeType = "inode/directory";

    private static readonly (string Locale, string Label)[] DesktopLocalizations =
    [
        ("en", "Process with Clickra"),
        ("zh_TW", "用 Clickra 處理"),
        ("zh_CN", "用 Clickra 处理"),
        ("ja", "Clickra で処理"),
        ("ko", "Clickra로 처리"),
    ];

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

    public static string GetNautilusScriptFileName(string? entryTitle)
    {
        if (string.IsNullOrWhiteSpace(entryTitle))
            return DefaultScriptName;

        string sanitized = entryTitle.Trim().Replace('/', '_').Replace('\\', '_');
        return string.IsNullOrWhiteSpace(sanitized) ? DefaultScriptName : sanitized;
    }

    public static IReadOnlyList<string> GetTargetPaths(string? xdgDataHomeOverride = null, string? entryTitle = null)
    {
        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        string scriptName = GetNautilusScriptFileName(entryTitle);
        return
        [
            Path.Combine(dataHome, NautilusDirName, ScriptsDirName, scriptName),
            Path.Combine(dataHome, "nemo", "actions", NemoActionName),
            Path.Combine(dataHome, "kio", KdeMenuDirName, DesktopFileName),
            Path.Combine(dataHome, "Thunar", "sendto", DesktopFileName),
        ];
    }

    public static string? GetInstalledNautilusScriptName(string? xdgDataHomeOverride = null)
    {
        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        string nautilusDir = Path.Combine(dataHome, NautilusDirName, ScriptsDirName);
        if (!Directory.Exists(nautilusDir))
            return null;

        string? managed = Directory.EnumerateFiles(nautilusDir).FirstOrDefault(IsClickraManagedFile);
        return managed is null ? null : Path.GetFileName(managed);
    }

    public static bool IsInstalled(string? xdgDataHomeOverride = null)
    {
        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        if (GetTargetPaths(dataHome).Skip(1).Any(IsClickraManagedFile))
            return true;

        string nautilusDir = Path.Combine(dataHome, NautilusDirName, ScriptsDirName);
        return Directory.Exists(nautilusDir) && Directory.EnumerateFiles(nautilusDir).Any(IsClickraManagedFile);
    }

    public static void Install(string executablePath, string entryTitle, string? xdgDataHomeOverride = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            throw new ArgumentException("Executable path must not be empty.", nameof(executablePath));

        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        string title = GetNautilusScriptFileName(entryTitle);
        string quotedExe = QuotePosixShellArg(executablePath);
        string desktopExe = QuoteDesktopExecArg(executablePath);

        string nautilusDir = Path.Combine(dataHome, NautilusDirName, ScriptsDirName);
        if (Directory.Exists(nautilusDir))
        {
            foreach (string existing in Directory.EnumerateFiles(nautilusDir)
                         .Where(existing => IsClickraManagedFile(existing)
                                            && !string.Equals(Path.GetFileName(existing), title, StringComparison.Ordinal)))
            {
                System.IO.File.Delete(existing);
            }
        }

        string nautilusPath = Path.Combine(nautilusDir, title);
        WriteManagedFile(nautilusPath, BuildNautilusScript(quotedExe));
        TrySetExecutableMode(nautilusPath);

        string nemoPath = Path.Combine(dataHome, "nemo", "actions", NemoActionName);
        WriteManagedFile(nemoPath, BuildNemoAction(title, desktopExe));

        string kdePath = Path.Combine(dataHome, "kio", KdeMenuDirName, DesktopFileName);
        WriteManagedFile(kdePath, BuildKdeServiceMenu(title, desktopExe));

        string thunarPath = Path.Combine(dataHome, "Thunar", "sendto", DesktopFileName);
        WriteManagedFile(thunarPath, BuildThunarSendTo(title, desktopExe));
    }

    public static int Uninstall(string? xdgDataHomeOverride = null)
    {
        string dataHome = ResolveDataHome(xdgDataHomeOverride);
        int removed = 0;

        foreach (string path in GetTargetPaths(dataHome).Skip(1).Where(IsClickraManagedFile))
        {
            System.IO.File.Delete(path);
            removed++;
        }

        string nautilusDir = Path.Combine(dataHome, NautilusDirName, ScriptsDirName);
        if (Directory.Exists(nautilusDir))
        {
            foreach (string file in Directory.EnumerateFiles(nautilusDir).Where(IsClickraManagedFile))
            {
                System.IO.File.Delete(file);
                removed++;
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

        string expectedScriptName = GetNautilusScriptFileName(entryTitle);
        string quotedExe = QuotePosixShellArg(executablePath);
        string desktopExe = QuoteDesktopExecArg(executablePath);

        if (NeedsRefresh(dataHome, expectedScriptName, quotedExe, desktopExe))
        {
            Install(executablePath, expectedScriptName, dataHome);
            return true;
        }

        return false;
    }

    private static bool NeedsRefresh(string dataHome, string expectedScriptName, string quotedExe, string desktopExe)
    {
        string nautilusDir = Path.Combine(dataHome, NautilusDirName, ScriptsDirName);
        if (!Directory.Exists(nautilusDir))
            return true;

        var managedScripts = Directory.EnumerateFiles(nautilusDir).Where(IsClickraManagedFile).ToList();
        if (managedScripts.Count != 1 || !string.Equals(Path.GetFileName(managedScripts[0]), expectedScriptName, StringComparison.Ordinal))
            return true;

        if (!System.IO.File.ReadAllText(managedScripts[0]).Contains(quotedExe, StringComparison.Ordinal))
            return true;

        foreach (string path in GetTargetPaths(dataHome, expectedScriptName).Skip(1))
        {
            if (!IsClickraManagedFile(path))
                return true;
            string content = System.IO.File.ReadAllText(path);
            if (path.Contains(KdeMenuDirName, StringComparison.Ordinal) && !content.Contains(FolderMimeType, StringComparison.Ordinal))
                return true; // written before folders were supported
            if (!content.Contains(desktopExe, StringComparison.Ordinal) || !content.Contains("Name[zh_TW]=", StringComparison.Ordinal))
                return true;
        }

        return false;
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

    private static string BuildLocalizedNameLines(string defaultTitle)
    {
        var lines = new List<string> { $"Name={defaultTitle}" };
        foreach ((string locale, string label) in DesktopLocalizations)
            lines.Add($"Name[{locale}]={label}");
        return string.Join("\n", lines);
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
        $"{BuildLocalizedNameLines(title)}\n" +
        $"Exec={desktopExe} %F\n" +
        "Selection=any\n" +
        "Extensions=any;\n";

    private static string BuildKdeServiceMenu(string title, string desktopExe) =>
        $"{ManagedMarker}\n" +
        "[Desktop Entry]\n" +
        "Type=Service\n" +
        $"MimeType=application/octet-stream;{FolderMimeType};\n" +
        "Actions=ProcessWithClickra\n\n" +
        "[Desktop Action ProcessWithClickra]\n" +
        $"{BuildLocalizedNameLines(title)}\n" +
        $"Exec={desktopExe} %F\n";

    private static string BuildThunarSendTo(string title, string desktopExe) =>
        $"{ManagedMarker}\n" +
        "[Desktop Entry]\n" +
        "Type=Application\n" +
        $"{BuildLocalizedNameLines(title)}\n" +
        $"Exec={desktopExe} %F\n";

    private static string QuotePosixShellArg(string path) =>
        "'" + path.Replace("'", "'\"'\"'", StringComparison.Ordinal) + "'";

    private static string QuoteDesktopExecArg(string path) =>
        "\"" + path.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
}
