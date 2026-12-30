using Clickra.Core.Application;
using Clickra.Core.Modules.Doc.ChineseText.Application;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.ChineseText.Processing;

/// <summary>Writes a copy of a Word document or text file in the other Chinese script.</summary>
internal sealed class ChineseConversionProcessor(ChineseScript target) : SingleFileProcessorBase
{
    private const string TraditionalSuffix = "_繁體";
    private const string SimplifiedSuffix = "_简体";
    private const int ReadingProgress = 10;
    private const int FinishedProgress = 100;

    /// <summary>The older Word format is saved as the current one, which needs no Word to be written.</summary>
    public static string GetOutputFileName(string input, ChineseScript target)
    {
        string extension = Path.GetExtension(input);
        return Path.GetFileNameWithoutExtension(input) + GetSuffix(target) +
               (IsOldWordDocument(extension) ? WordDocumentConverter.Extension : extension);
    }

    protected override string GetOutputSuffix() => GetSuffix(target);

    protected override void ProcessSingleFile(
        string fullPath,
        string targetOutputPath,
        int fileIndex,
        int totalFiles,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        string language = ExecutionLocalizationOptions.ReadLanguage(options);
        void Report(int percent, string key, params (string Name, object? Value)[] values) => onProgress?.Invoke(
            ProgressCalculator.GetProgressBase(fileIndex) + percent,
            ProgressCalculator.GetProgressMax(totalFiles),
            ExecutionLocalizationOptions.Text(language, key, values));

        Report(ReadingProgress, "core_progress_reading_file", ("name", Path.GetFileName(fullPath)));
        var request = new ChineseConversionRequest(
            fullPath,
            targetOutputPath,
            target,
            ChineseConversionOptions.ReadWording(options),
            language);
        bool changed = IsWordDocument(Path.GetExtension(fullPath))
            ? new WordDocumentConverter(OfficeConversionOptions.Read(options)).Convert(request, Report, cancellationToken)
            : TextFileConverter.Convert(request, cancellationToken);

        if (!changed)
        {
            ConversionFileNoticeScope.AddNotice(
                fullPath,
                target == ChineseScript.Traditional ? "core_chinese_notice_already_traditional" : "core_chinese_notice_already_simplified");
        }
        Report(FinishedProgress, target == ChineseScript.Traditional ? "core_chinese_done_traditional" : "core_chinese_done_simplified");
    }

    private static string GetSuffix(ChineseScript target) =>
        target == ChineseScript.Traditional ? TraditionalSuffix : SimplifiedSuffix;

    private static bool IsWordDocument(string extension) =>
        IsOldWordDocument(extension) || extension.Equals(WordDocumentConverter.Extension, StringComparison.OrdinalIgnoreCase);

    private static bool IsOldWordDocument(string extension) =>
        extension.Equals(WordDocumentConverter.OldExtension, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One file to convert.</summary>
internal sealed record ChineseConversionRequest(
    string InputPath,
    string OutputPath,
    ChineseScript Target,
    bool WithWording,
    string Language)
{
    public ChineseTextConverter Converter => ChineseTextConverter.For(Target, WithWording);

    /// <summary>Writes to a file beside the output and puts it in place at the end, so a stopped job leaves nothing behind.</summary>
    public void WriteOutput(Action<string> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OutputPath)!);
        string unfinished = $"{OutputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            write(unfinished);
            System.IO.File.Move(unfinished, OutputPath, overwrite: true);
        }
        finally
        {
            System.IO.File.Delete(unfinished);
        }
    }
}
