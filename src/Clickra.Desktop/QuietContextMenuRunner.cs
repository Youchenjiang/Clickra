using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Clickra.Core.Application;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop;

/// <summary>
/// Executes a Type-1 right-click command without creating any Avalonia window objects
/// when quiet mode is enabled (--quiet or SettingsController.QuietMode).
/// </summary>
public static class QuietContextMenuRunner
{
    public static bool ShouldRunHeadless(StartupArguments startup, bool quietSetting) =>
        startup.IsContextMenuMode &&
        !startup.OpenFullWindow &&
        startup.Command is { } command &&
        (startup.Quiet || quietSetting) &&
        !ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(command);

    public static int Run(StartupArguments startup)
    {
        if (startup.Command is not { } command || startup.Files.Count == 0)
        {
            return 0;
        }

        ClickraLog.Info("QuietContextMenuRun", $"command={command} files={startup.Files.Count}");
        try
        {
            var controller = new ConversionExecutionController();
            var options = BuildDefaultOptions(command);
            controller.Prepare(command, startup.Files.ToArray(), options);

            var callbacks = new ConversionExecutionCallbacks(
                PasswordResultPrompt: (_, _, _, _) => Task.FromResult(PasswordPromptResult.Skip));

            ConversionExecutionPresentationResult result = controller
                .ExecutePreparedAsync(callbacks)
                .GetAwaiter()
                .GetResult();

            SendCompletionNotification(command, startup.Files, result);
            return result.Status == ConversionExecutionPresentationStatus.Failed ? 1 : 0;
        }
        catch (Exception ex)
        {
            ClickraLog.Error("QuietContextMenuRun", $"Quiet execution failed for {command}", ex);
            SendFailureNotification();
            return 1;
        }
    }

    private static void SendCompletionNotification(
        string command,
        IReadOnlyList<string> files,
        ConversionExecutionPresentationResult result)
    {
        if (!SettingsController.NotificationsEnabled) return;

        List<string> passwordSkipped = result.SkippedFiles
            .Where(s => s.Reason != ConversionSkipReason.NotEncrypted)
            .Select(s => s.Path)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (passwordSkipped.Count > 0)
        {
            string body = Strings.Count("ui_compact_password_summary_none_done", passwordSkipped.Count);
            string launchArgs = BuildOpenActionArguments(command, passwordSkipped);
            ShowToast("Clickra", body, launchArgs);
            return;
        }

        if (result.Status == ConversionExecutionPresentationStatus.Succeeded)
        {
            ShowToast("Clickra", Strings.Count("ui_result_done_count", files.Count));
            return;
        }

        ShowToast("Clickra", Strings.T("ui_result_not_completed_2"));
    }

    private static void SendFailureNotification()
    {
        if (!SettingsController.NotificationsEnabled) return;
        ShowToast("Clickra", Strings.T("ui_result_not_completed_2"));
    }

    public static string BuildOpenActionArguments(string command, IReadOnlyList<string> files)
    {
        var parts = new List<string>(files.Count + 2) { "--open-action", command };
        foreach (string file in files)
        {
            parts.Add($"\"{file}\"");
        }
        return string.Join(" ", parts);
    }

    private static Dictionary<string, object> BuildDefaultOptions(string command)
    {
        var opts = new Dictionary<string, object>(StringComparer.Ordinal);
        if (command.Equals("word2pdf", StringComparison.OrdinalIgnoreCase) ||
            command.Equals("excel2pdf", StringComparison.OrdinalIgnoreCase) ||
            command.Equals("ppt2pdf", StringComparison.OrdinalIgnoreCase))
        {
            opts["office_engine"] = SettingsController.OfficeEngineValue;
        }
        return opts;
    }

    private static void ShowToast(string title, string body, string? launchArgs = null)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            string safeTitle = EscapeXml(title);
            string safeBody = EscapeXml(body);
            string launchAttr = string.IsNullOrEmpty(launchArgs)
                ? string.Empty
                : $" launch=\"{EscapeXml(launchArgs)}\"";

            string xml =
                $"<toast{launchAttr}><visual><binding template=\"ToastGeneric\">" +
                $"<text>{safeTitle}</text><text>{safeBody}</text>" +
                "</binding></visual></toast>";
            string escapedXml = xml.Replace("'", "''");

            string psScript =
                "$ErrorActionPreference = 'Stop'; " +
                "try { " +
                "[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null; " +
                "[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null; " +
                "$doc = [Windows.Data.Xml.Dom.XmlDocument]::new(); " +
                $"$doc.LoadXml('{escapedXml}'); " +
                "$toast = [Windows.UI.Notifications.ToastNotification]::new($doc); " +
                "[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('Clickra').Show($toast); " +
                "} catch { }";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{psScript.Replace("\"", "\\\"")}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using Process? proc = Process.Start(psi);
            proc?.WaitForExit(4000);
        }
        catch
        {
            // Notifications are best-effort and must never fail a completed conversion.
        }
    }

    private static string EscapeXml(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&apos;", StringComparison.Ordinal);
}
