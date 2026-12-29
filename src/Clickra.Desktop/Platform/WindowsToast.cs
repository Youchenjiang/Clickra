#if WINDOWS
using System;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Clickra.Desktop.Platform;

/// <summary>Shows a Windows notification from this process, without starting another program.</summary>
internal static class WindowsToast
{
    private const string UnpackagedAppName = "Clickra";

    public static void Show(string xml)
    {
        var content = new XmlDocument();
        content.LoadXml(xml);
        CreateNotifier().Show(new ToastNotification(content));
    }

    /// <summary>
    /// For the installed app, Windows shows its name and icon and opens it with the notification's launch
    /// arguments on a click. A copy that is not installed has no app to open, so it only shows the text.
    /// </summary>
    private static ToastNotifier CreateNotifier()
    {
        try
        {
            return ToastNotificationManager.CreateToastNotifier();
        }
        catch (Exception)
        {
            return ToastNotificationManager.CreateToastNotifier(UnpackagedAppName);
        }
    }
}
#endif
