using System;

namespace Clickra.Desktop.ViewModels;

/// <summary>
/// The app version and the feedback mail (設定 › 寄送問題回報, 動作目錄 › 建議新功能).
/// </summary>
public static class ExternalOpen
{
    private const string FeedbackAddress = "jiangyouchen%40gmail.com";

    public static string AppVersion
    {
        get
        {
            Version? version = typeof(ExternalOpen).Assembly.GetName().Version;
            return version is null ? "4.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    /// <summary>The address of a Gmail compose window to the developer with the subject and body filled in.</summary>
    public static string BuildMailUrl(string subject, string body) =>
        $"https://mail.google.com/mail/?view=cm&fs=1&to={FeedbackAddress}&su={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";
}
