using System;

namespace Clickra.Desktop.ViewModels;

/// <summary>
/// The app version, the project's web pages and the feedback mail (設定 › 關於, 動作目錄 › 建議新功能).
/// </summary>
public static class ExternalOpen
{
    private const string FeedbackAddress = "jiangyouchen%40gmail.com";

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S1075", Justification = "Project homepage URI is fixed and documented.")]
    public const string RepositoryUrl = "https://github.com/Youchenjiang/Clickra";

    /// <summary>The list of changes of every version: the changelog is in Chinese, the release notes are in English.</summary>
    public static string GetChangesPage(string language) =>
        RepositoryUrl + (language.StartsWith("zh", StringComparison.Ordinal) ? "/blob/main/CHANGELOG.md" : "/releases");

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
