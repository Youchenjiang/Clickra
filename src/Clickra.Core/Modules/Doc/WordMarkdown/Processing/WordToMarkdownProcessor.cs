using System.Text;
using Clickra.Core.Application;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Converts a Word document to a Markdown file, with its pictures in a folder next to it.</summary>
internal sealed class WordToMarkdownProcessor(OfficeConversionStrategyResolver? engines = null) : SingleFileProcessorBase
{
    public const string OutputExtension = ".md";
    private const int ReadingProgress = 10;
    private const int SavingProgress = 90;
    private const int FinishedProgress = 100;

    protected override string GetOutputSuffix() => OutputExtension;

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
        void Report(int percent, string key, string? name = null) => onProgress?.Invoke(
            ProgressCalculator.GetProgressBase(fileIndex) + percent,
            ProgressCalculator.GetProgressMax(totalFiles),
            ExecutionLocalizationOptions.Text(language, key, ("name", name ?? Path.GetFileName(fullPath))));

        bool isOld = WordDocumentFormat.IsOld(fullPath);
        string document = isOld ? Path.Combine(Path.GetTempPath(), $"clickra-{Guid.NewGuid():N}{WordDocumentFormat.Extension}") : fullPath;
        Report(ReadingProgress, isOld ? "core_word_progress_opening_old_format" : "core_progress_reading_file");
        try
        {
            if (isOld)
            {
                WordDocumentFormat.SaveAsCurrent(
                    fullPath, document, language, OfficeConversionOptions.Read(options), engines ?? OfficeConversionStrategyResolver.Default, cancellationToken);
            }

            using WordPackage package = Open(document, language);
            var pictures = new WordPictures(package, targetOutputPath);
            WordContent content = Read(package, pictures, document, language, cancellationToken);
            string markdown = MarkdownDocumentWriter.Write(content);

            Report(SavingProgress, "core_progress_saving_file", Path.GetFileName(targetOutputPath));
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(targetOutputPath)!);
            pictures.Save();
            System.IO.File.WriteAllText(targetOutputPath, markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            if (content.HasLostContent) ConversionFileNoticeScope.AddNotice(fullPath, "core_word2md_notice_lost_content");
        }
        finally
        {
            if (isOld) System.IO.File.Delete(document);
        }
        Report(FinishedProgress, "core_word2md_done");
    }

    private static WordPackage Open(string document, string language)
    {
        try
        {
            return WordPackage.Open(document);
        }
        catch (InvalidDataException ex)
        {
            throw WordDocumentFormat.CreateReadError(document, language, ex);
        }
    }

    /// <summary>A part other than the first can be damaged too, which shows only while reading it.</summary>
    private static WordContent Read(
        WordPackage package, WordPictures pictures, string document, string language, CancellationToken cancellationToken)
    {
        try
        {
            return WordDocumentReader.Read(package, pictures, cancellationToken);
        }
        catch (InvalidDataException ex)
        {
            throw WordDocumentFormat.CreateReadError(document, language, ex);
        }
    }
}
