using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Clickra.Shared;

/// <summary>
/// Which files Clickra takes from a folder. Shared with the NativeAOT shell extension, so the right-click menu
/// offers exactly what a conversion of the folder will find.
/// </summary>
public static class FolderContents
{
    /// <summary>Office keeps a small "~$name.docx" next to every document that is open.</summary>
    private const string OfficeLockPrefix = "~$";

    private static readonly EnumerationOptions DirectVisibleFiles = new()
    {
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
    };

    /// <summary>The files directly inside the folder, without subfolders, hidden or system files and Office lock files.</summary>
    public static IEnumerable<string> EnumerateFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*", DirectVisibleFiles)
            .Where(file => !Path.GetFileName(file).StartsWith(OfficeLockPrefix, StringComparison.Ordinal));
}
