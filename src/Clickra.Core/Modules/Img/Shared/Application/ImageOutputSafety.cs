using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Application;
namespace Clickra.Core.Modules.Img.Shared.Application;

internal static class ImageOutputSafety
{
    public static List<string> ResolveUniqueOutputs(
        IReadOnlyList<string> inputs,
        IReadOnlyList<string> plannedOutputs)
    {
        var reserved = inputs
            .Select(Path.GetFullPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var resolved = new List<string>(plannedOutputs.Count);
        foreach (string rawOutput in plannedOutputs)
        {
            string candidate = Path.GetFullPath(rawOutput);
            candidate = PickAvailablePath(candidate, reserved);
            reserved.Add(candidate);
            resolved.Add(candidate);
        }
        return resolved;
    }

    public static string ResolveUniqueOutput(
        IReadOnlyList<string> inputs,
        string plannedOutput) =>
        ResolveUniqueOutputs(inputs, new[] { plannedOutput })[0];

    private static string PickAvailablePath(string fullPath, HashSet<string> reserved)
    {
        return CandidatePaths(fullPath).First(candidate => !IsTaken(candidate, reserved));
    }

    /// <summary>The path itself, then "a (2).png", "a (3).png" and so on.</summary>
    internal static IEnumerable<string> CandidatePaths(string fullPath)
    {
        string dir = Path.GetDirectoryName(fullPath) ?? string.Empty;
        string stem = Path.GetFileNameWithoutExtension(fullPath);
        string ext = Path.GetExtension(fullPath);
        return Enumerable.Range(2, int.MaxValue - 2)
            .Select(index => Path.Combine(dir, $"{stem} ({index}){ext}"))
            .Prepend(fullPath);
    }

    private static bool IsTaken(string path, HashSet<string> reserved) =>
        reserved.Contains(path) || System.IO.File.Exists(path);

    public static void EnsureUniqueOutputs(IEnumerable<string> outputs, string? language = null)
    {
        var duplicate = outputs
            .GroupBy(Path.GetFullPath, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is null) return;

        throw new InvalidOperationException(Localization.Format(
            "error_image_output_collision",
            language ?? SettingsController.Language,
            ("name", Path.GetFileName(duplicate.Key))));
    }

    public static void EnsureOutputsDoNotOverwriteInputs(
        IEnumerable<string> inputs,
        IEnumerable<string> outputs,
        string? language = null)
    {
        var inputPaths = inputs
            .Select(Path.GetFullPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? collision = outputs
            .Select(Path.GetFullPath)
            .FirstOrDefault(inputPaths.Contains);
        if (collision is null) return;

        throw new InvalidOperationException(Localization.Format(
            "error_image_output_overwrites_input",
            language ?? SettingsController.Language,
            ("name", Path.GetFileName(collision))));
    }
}
