using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Clickra.Shared;

/// <summary>
/// What is selected in the file manager, and which commands fit it. For a folder that is a question about the
/// files in it. Dependency-free, for the NativeAOT shell extension.
/// </summary>
/// <param name="Files">The selected files.</param>
/// <param name="Folders">The selected folders.</param>
/// <param name="InFolders">How many files of each extension the folders hold; null while that is not known.</param>
public sealed record MenuSelection(
    IReadOnlyList<string> Files,
    IReadOnlyList<string> Folders,
    IReadOnlyDictionary<string, int>? InFolders)
{
    private const string RenameCommand = "batch-rename";
    private const int MinRenameItems = 2;

    public bool IsEmpty => Files.Count == 0 && Folders.Count == 0;

    /// <summary>
    /// Every selected file has to be a type the command accepts. In a folder it is enough that some are, because
    /// the rest is left out. A folder whose files are not known yet fits, so a slow folder never hides a command.
    /// </summary>
    public bool Fits(string command)
    {
        // Renaming changes the selected items themselves, and Windows already renames a single one.
        if (command == RenameCommand) return Files.Count + Folders.Count >= MinRenameItems;

        string[] allowed = ConvertCommandMetadata.GetAllowedExtensions(command);
        if (!Files.All(file => allowed.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))) return false;

        int needed = ConvertCommandMetadata.GetMinFiles(command);
        if (Folders.Count == 0) return Files.Count >= needed;
        if (InFolders is null) return true;

        int found = allowed.Sum(InFolders.GetValueOrDefault);
        return found > 0 && Files.Count + found >= needed;
    }
}

/// <summary>
/// Counts the files in the selected folders for the menu. The file manager asks once per command and waits for each
/// answer, so one count serves them all, and a large or slow folder gets a short time before the menu goes on without it.
/// </summary>
public static class FolderMenuScan
{
    /// <summary>How long opening the menu may wait for the count.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(150);

    /// <summary>One menu asks about every command within this time; the next right-click counts again.</summary>
    private static readonly TimeSpan Reuse = TimeSpan.FromSeconds(3);

    private sealed record Scan(string Folders, Stopwatch Age, Task<IReadOnlyDictionary<string, int>> Counts);

    private static readonly object LatestLock = new();
    private static Scan? _latest;

    /// <summary>The number of files per extension, or null when the folders need longer than <paramref name="patience"/>.</summary>
    public static IReadOnlyDictionary<string, int>? CountByExtension(IReadOnlyList<string> folders, TimeSpan patience) =>
        CountByExtension(folders, patience, FolderContents.EnumerateFiles);

    internal static IReadOnlyDictionary<string, int>? CountByExtension(
        IReadOnlyList<string> folders, TimeSpan patience, Func<string, IEnumerable<string>> listFolder)
    {
        Scan scan = FindOrStart(folders, listFolder);

        // The wait counts from the first question, so the answers for all commands together stay within it.
        double left = Math.Max(0, (patience - scan.Age.Elapsed).TotalMilliseconds);
        return scan.Counts.Wait(TimeSpan.FromMilliseconds(left)) ? scan.Counts.Result : null;
    }

    private static Scan FindOrStart(IReadOnlyList<string> folders, Func<string, IEnumerable<string>> listFolder)
    {
        string key = string.Join('|', folders);
        lock (LatestLock)
        {
            if (_latest is null || _latest.Folders != key || _latest.Age.Elapsed > Reuse)
            {
                _latest = new Scan(key, Stopwatch.StartNew(), Task.Run(() => Count(folders, listFolder)));
            }
            return _latest;
        }
    }

    private static IReadOnlyDictionary<string, int> Count(
        IReadOnlyList<string> folders, Func<string, IEnumerable<string>> listFolder)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string folder in folders)
        {
            try
            {
                foreach (string file in listFolder(folder))
                {
                    string extension = Path.GetExtension(file);
                    counts[extension] = counts.GetValueOrDefault(extension) + 1;
                }
            }
            catch (IOException)
            {
                // A folder that cannot be read has nothing to convert.
            }
            catch (UnauthorizedAccessException)
            {
                // The same goes for a folder this person may not open.
            }
        }
        return counts;
    }
}
