using System;
using System.Collections.Generic;

namespace Clickra.Core.Processors;

internal static class ProcessorExecutionOptions
{
    public const string FileStartingCallbackKey = "__file_starting_callback";
    public const string OutputPathsKey = "__output_paths";
    public const string DataDirectoryKey = "__data_directory";
    public const string SourcePathKey = "__source_path";

    /// <summary>
    /// The file the user picked. It differs from the processed path when that path is an unlocked temporary
    /// copy, so outputs named by the processor must use this one.
    /// </summary>
    public static string ReadSourcePath(IReadOnlyDictionary<string, object>? options, string processedPath) =>
        options is not null &&
        options.TryGetValue(SourcePathKey, out object? value) &&
        value is string { Length: > 0 } sourcePath
            ? sourcePath
            : processedPath;

    public static Action<int>? ReadFileStartingCallback(IReadOnlyDictionary<string, object>? options) =>
        options is not null &&
        options.TryGetValue(FileStartingCallbackKey, out object? value)
            ? value as Action<int>
            : null;

    public static IReadOnlyList<string>? ReadOutputPaths(IReadOnlyDictionary<string, object>? options) =>
        options is not null &&
        options.TryGetValue(OutputPathsKey, out object? value)
            ? value as IReadOnlyList<string>
            : null;

    public static string ReadDataDirectory(IReadOnlyDictionary<string, object>? options) =>
        options is not null &&
        options.TryGetValue(DataDirectoryKey, out object? value)
            ? Convert.ToString(value) ?? string.Empty
            : string.Empty;
}
