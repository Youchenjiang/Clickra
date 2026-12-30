using System.Collections.Generic;
using System.IO;
using System.Linq;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

/// <summary>Rename texts name what is renamed: files, folders, or items when it is both.</summary>
public static class RenameWording
{
    public static string Selected(IReadOnlyCollection<string> paths) =>
        Strings.Count(ForKind(paths, "ui_files_count_files", "ui_files_count_folders", "ui_files_count_items"), paths.Count);

    public static string Button(IReadOnlyCollection<string> paths, int changes) =>
        Strings.Count(ForKind(paths, "ui_rename_button", "ui_rename_button_folders", "ui_rename_button_items"), changes);

    public static string CompactDone(IReadOnlyCollection<string> paths, int changes) =>
        Strings.Count(ForKind(paths, "ui_compact_renamed_count", "ui_compact_renamed_count_folders", "ui_compact_renamed_count_items"), changes);

    public static string Done(IReadOnlyCollection<string> paths, int changes) =>
        Strings.Count(ForKind(paths, "ui_result_renamed_count", "ui_result_renamed_count_folders", "ui_result_renamed_count_items"), changes);

    private static string ForKind(IReadOnlyCollection<string> paths, string files, string folders, string items)
    {
        int folderCount = paths.Count(Directory.Exists);
        if (folderCount == 0) return files;
        return folderCount == paths.Count ? folders : items;
    }
}
