using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Threading.Tasks;
using Clickra.Core;
using Clickra.Core.Application;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop;

/// <summary>
/// Executes a Type-1 right-click command without creating any Avalonia window objects
/// when quiet mode is enabled (--quiet or SettingsController.QuietMode).
/// </summary>
public static class QuietContextMenuRunner
{
    private static string AppName => Strings.T("ui_app_name");

    public static bool ShouldRunHeadless(StartupArguments startup, bool quietSetting) =>
        startup.IsContextMenuMode &&
        !startup.OpenFullWindow &&
        startup.Command is { } command &&
        (startup.Quiet || quietSetting) &&
        !ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(command);

    public static int Run(StartupArguments startup)
    {
        if (startup.Command is not { } command)
        {
            return 0;
        }
        if (startup.FromFolders && startup.Files.Count < ConvertCommandRegistry.GetMinFiles(command))
        {
            // No window is shown, so without a word it would look as if the menu did nothing.
            (string summary, string detail) = CompactProgressViewModel.DescribeTooFewFilesInFolders(command, startup.Files.Count);
            if (SettingsController.NotificationsEnabled) ShowToast(summary, detail);
            return 0;
        }
        if (startup.Files.Count == 0)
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

        string notices = ConversionExecutionSession.SummarizeNotices(result.FileNotices.Select(n => n.Message));
        List<string> passwordSkipped = result.SkippedFiles
            .Where(s => s.Reason != ConversionSkipReason.NotEncrypted)
            .Select(s => s.Path)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (passwordSkipped.Count > 0)
        {
            string body = Strings.Count("ui_compact_password_summary_none_done", passwordSkipped.Count);
            string launchArgs = !string.IsNullOrWhiteSpace(result.TaskId)
                ? BuildShowTaskArguments(result.TaskId)!
                : BuildOpenActionArguments(command, passwordSkipped);
            ShowToast(AppName, body, launchArgs, notices);
            return;
        }

        string? taskArgs = BuildShowTaskArguments(result.TaskId);
        if (result.Status == ConversionExecutionPresentationStatus.Succeeded)
        {
            ShowToast(AppName, Strings.Count("ui_result_done_count", files.Count), taskArgs, notices);
            return;
        }

        ShowToast(AppName, Strings.T("ui_result_not_completed_2"), taskArgs);
    }

    private static void SendFailureNotification()
    {
        if (!SettingsController.NotificationsEnabled) return;
        ShowToast(AppName, Strings.T("ui_result_not_completed_2"));
    }

    public static string? BuildShowTaskArguments(string? taskId) =>
        string.IsNullOrWhiteSpace(taskId) ? null : $"--show-task \"{taskId.Trim()}\"";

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

    /// <summary>The notification as XML. Windows hands <paramref name="launchArgs"/> to Clickra when it is clicked.</summary>
    public static string BuildToastXml(string title, string body, string? launchArgs, string notices)
    {
        string launchAttr = string.IsNullOrEmpty(launchArgs)
            ? string.Empty
            : $" launch=\"{EscapeXml(launchArgs)}\"";
        string noticeText = notices.Length > 0 ? $"<text>{EscapeXml(notices)}</text>" : string.Empty;
        return $"<toast{launchAttr}><visual><binding template=\"ToastGeneric\">" +
               $"<text>{EscapeXml(title)}</text><text>{EscapeXml(body)}</text>{noticeText}" +
               "</binding></visual></toast>";
    }

    private static void ShowToast(string title, string body, string? launchArgs = null, string notices = "")
    {
#if WINDOWS
        try
        {
            Platform.WindowsToast.Show(BuildToastXml(title, body, launchArgs, notices));
        }
        catch (Exception ex)
        {
            // A missing notification must never fail a completed conversion.
            ClickraLog.Warn("Notification", "Could not show the notification.", ex);
        }
#endif
    }

    private static string EscapeXml(string text) => SecurityElement.Escape(text);
}
