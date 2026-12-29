using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace Clickra.Core;

/// <summary>Finds the file that starts Clickra again after this process has ended.</summary>
public static class AppExecutable
{
    /// <summary>
    /// The file to start or to write into a right-click entry. An AppImage runs from a temporary
    /// folder that is gone once Clickra closes, so there this is the AppImage file itself.
    /// </summary>
    public static string? RelaunchPath => ResolveRelaunchPath(
        Environment.ProcessPath,
        Environment.GetEnvironmentVariable("APPIMAGE"),
        Environment.GetEnvironmentVariable("APPDIR"));

    /// <summary>
    /// Both variables are passed on to every program an AppImage starts, so they count only
    /// when this process itself runs from the mounted folder.
    /// </summary>
    [return: NotNullIfNotNull(nameof(processPath))]
    internal static string? ResolveRelaunchPath(string? processPath, string? appImage, string? appDir)
    {
        if (string.IsNullOrWhiteSpace(processPath) || string.IsNullOrWhiteSpace(appImage) || string.IsNullOrWhiteSpace(appDir))
            return processPath;

        string mountedFolder = appDir.TrimEnd(Path.AltDirectorySeparatorChar) + Path.AltDirectorySeparatorChar;
        return processPath.StartsWith(mountedFolder, StringComparison.Ordinal) ? appImage : processPath;
    }
}
