using System.IO;

namespace Clickra.Core.Modules.Sys.Settings.Application;

/// <summary>Application-facing access to Clickra-owned data and output locations.</summary>
public static class StoragePathController
{
    /// <summary>Returns Clickra's persisted data directory.</summary>
    public static string GetDataDirectory() => ClickraStorage.GetDataDir();

    /// <summary>Whether a setting or a finished task was ever saved here. A fresh installation has neither.</summary>
    public static bool HasUserData() =>
        System.IO.File.Exists(ClickraStorage.GetSettingsFilePath()) ||
        System.IO.File.Exists(Path.Combine(GetDataDirectory(), ClickraStorage.HistoryFileName));

    /// <summary>Returns the output directory selected for the given source path.</summary>
    public static string GetOutputDirectory(string sourceFilePath) => ClickraStorage.GetOutputDir(sourceFilePath);

    /// <summary>Returns the directory used for downloaded application-managed packages.</summary>
    public static string GetDownloadsDirectory() => Path.Combine(GetDataDirectory(), ClickraSettings.OutputDirDownloads);
}
