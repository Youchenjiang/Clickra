using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.File.BatchRename.Application;
using Clickra.Core.Modules.File.BatchRename.Domain;

namespace Clickra.Core.Modules.File.BatchRename.Processing;

/// <summary>Generates and validates proposed rename plans based on specified options.</summary>
public static class BatchRenameEngine
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Generates a validated rename plan for the supplied files and folders.
    /// </summary>
    public static BatchRenamePlan GeneratePlan(IReadOnlyList<string> filePaths, BatchRenameOptions options)
    {
        if (filePaths == null || filePaths.Count == 0)
        {
            return new BatchRenamePlan([]);
        }

        int number = options.Numbering?.StartIndex ?? 1;
        int step = options.Numbering?.Step ?? 1;
        var renames = new List<ProposedRename>(filePaths.Count);
        foreach (string source in filePaths)
        {
            bool isFolder = Directory.Exists(source);
            string newName = TransformName(source, options, number, isFolder);
            renames.Add(new ProposedRename(
                source, newName, Path.Combine(Path.GetDirectoryName(source) ?? "", newName), isFolder));
            number += step;
        }

        var sources = new HashSet<string>(filePaths, StringComparer.OrdinalIgnoreCase);
        var sharedTargets = renames
            .GroupBy(rename => rename.NewPath, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new BatchRenamePlan(renames.ConvertAll(rename =>
        {
            var (status, message) = CheckRename(rename, sources, sharedTargets);
            return new RenameItem(
                rename.Source, Path.GetFileName(rename.Source), rename.NewName, rename.NewPath, status, message, rename.IsFolder);
        }));
    }

    private readonly record struct ProposedRename(string Source, string NewName, string NewPath, bool IsFolder);

    private static (RenameItemStatus Status, string? Message) CheckRename(
        ProposedRename rename, HashSet<string> sources, HashSet<string> sharedTargets)
    {
        if (!Path.Exists(rename.Source))
            return (RenameItemStatus.MissingSourceFile, "The file or folder does not exist.");

        if (string.Equals(rename.Source, rename.NewPath, StringComparison.Ordinal))
            return (RenameItemStatus.Unchanged, "Name is unchanged.");

        string? validationError = RenameSafetyGuard.ValidateFilename(rename.NewName);
        if (validationError != null)
            return (RenameItemStatus.InvalidFilename, validationError);

        if (sharedTargets.Contains(rename.NewPath))
            return (RenameItemStatus.ConflictDuplicateTarget, "Several items in this batch would get the same name.");

        if (Path.Exists(rename.NewPath) && !sources.Contains(rename.NewPath))
            return (RenameItemStatus.ConflictExistingFile, "A file or folder with this name already exists there.");

        return (RenameItemStatus.Valid, null);
    }

    /// <summary>
    /// Transforms a single name according to the options. A folder keeps everything after a dot in its name and
    /// is left alone by the extension rules.
    /// </summary>
    public static string TransformName(string filePath, BatchRenameOptions options, int sequenceNumber, bool isFolder = false)
    {
        string baseName = isFolder ? Path.GetFileName(filePath) : Path.GetFileNameWithoutExtension(filePath);
        string ext = isFolder ? "" : Path.GetExtension(filePath);

        // 1. Find and replace
        if (options.Replace != null && !string.IsNullOrEmpty(options.Replace.FindText))
        {
            baseName = ApplyReplace(baseName, options.Replace);
        }

        // 2. Prefix and suffix
        if (!string.IsNullOrEmpty(options.Prefix))
        {
            baseName = options.Prefix + baseName;
        }

        if (!string.IsNullOrEmpty(options.Suffix))
        {
            baseName += options.Suffix;
        }

        // 3. Timestamp insertion
        if (options.Timestamp != null)
        {
            baseName = ApplyTimestamp(filePath, baseName, options.Timestamp);
        }

        // 4. Sequential numbering
        if (options.Numbering != null)
        {
            baseName = ApplyNumbering(baseName, sequenceNumber, options.Numbering);
        }

        // 5. Case conversion on baseName
        baseName = ApplyCaseTransform(baseName, options.CaseTransform);

        // 6. Extension transformation
        if (!isFolder)
        {
            ext = ApplyExtensionTransform(ext, options.ExtensionMode, options.CustomExtension);
        }

        return baseName + ext;
    }

    private static string ApplyReplace(string text, ReplaceOptions options)
    {
        if (options.UseRegex)
        {
            var regexOptions = RegexOptions.None;
            if (options.IgnoreCase) regexOptions |= RegexOptions.IgnoreCase;
            return Regex.Replace(text, options.FindText, options.ReplaceWith, regexOptions, RegexTimeout);
        }

        var comparison = options.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return text.Replace(options.FindText, options.ReplaceWith, comparison);
    }

    private static string ApplyTimestamp(string filePath, string baseName, TimestampOptions options)
    {
        DateTime dt = DateTime.UtcNow.ToLocalTime(); // skipcq: CS-W1091 — File rename timestamp formats in local wall-clock time.
        try
        {
            if (Path.Exists(filePath))
            {
                dt = options.Source == TimestampSource.CreatedTime
                    ? System.IO.File.GetCreationTime(filePath)
                    : System.IO.File.GetLastWriteTime(filePath);
            }
        }
        catch
        {
            // Fall back to current time if filesystem read fails
        }

        string timeStr = dt.ToString(options.Format, CultureInfo.InvariantCulture);

        return options.Position switch
        {
            InsertPosition.Prefix => timeStr + options.Separator + baseName,
            InsertPosition.Suffix => baseName + options.Separator + timeStr,
            InsertPosition.ReplaceName => timeStr,
            _ => baseName
        };
    }

    private static string ApplyNumbering(string baseName, int number, NumberingOptions options)
    {
        string numStr = number.ToString("D" + Math.Max(1, options.PaddingDigits), CultureInfo.InvariantCulture);

        return options.Position switch
        {
            InsertPosition.Prefix => numStr + options.Separator + baseName,
            InsertPosition.Suffix => baseName + options.Separator + numStr,
            InsertPosition.ReplaceName => numStr,
            _ => baseName
        };
    }

    private static string ApplyCaseTransform(string text, CaseTransformMode mode) => mode switch
    {
        CaseTransformMode.LowerCase => text.ToLowerInvariant(),
        CaseTransformMode.UpperCase => text.ToUpperInvariant(),
        CaseTransformMode.TitleCase => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant()),
        _ => text
    };

    private static string ApplyExtensionTransform(string currentExt, ExtensionTransformMode mode, string? customExt) => mode switch
    {
        ExtensionTransformMode.LowerCase => currentExt.ToLowerInvariant(),
        ExtensionTransformMode.UpperCase => currentExt.ToUpperInvariant(),
        ExtensionTransformMode.Custom when !string.IsNullOrWhiteSpace(customExt) =>
            customExt.StartsWith('.') ? customExt : "." + customExt,
        _ => currentExt
    };
}
