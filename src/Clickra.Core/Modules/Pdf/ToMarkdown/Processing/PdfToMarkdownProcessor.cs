using System.Text;
using Clickra.Core.Application;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Pdf.Shared;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Pictures;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing;

/// <summary>Writes the text, tables, formulas and figures of a PDF as Markdown, with the pictures in a folder next to it.</summary>
public sealed class PdfToMarkdownProcessor : SingleFileProcessorBase
{
    public const string Extension = ".md";

    private const int OpenedProgress = 5;
    private const int ReadProgress = 60;
    private const int SavingProgress = 95;
    private const int FinishedProgress = 100;

    protected override string GetOutputSuffix() => Extension;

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

        Report(OpenedProgress, "core_progress_reading_pdf");
        List<PageLayout> pages = ReadPages(fullPath, language, (page, count) => Report(
            OpenedProgress + (ReadProgress - OpenedProgress) * page / count, "core_pdf2md_progress_page", ("current", page), ("total", count)), cancellationToken);

        var folder = new MarkdownPictureFolder(targetOutputPath);
        using var cutter = new PagePictureCutter(fullPath, folder);
        MarkdownContent content = DocumentAssembler.Assemble(pages, (page, picture) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            Report(ReadProgress + (SavingProgress - ReadProgress) * page / pages.Count, "core_pdf2md_progress_pictures", ("current", page), ("total", pages.Count));
            return cutter.Save(page, picture);
        });
        string markdown = MarkdownDocumentWriter.Write(content);

        cancellationToken.ThrowIfCancellationRequested();
        Report(SavingProgress, "core_progress_saving_file", ("name", Path.GetFileName(targetOutputPath)));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(targetOutputPath))!);
        folder.Save();
        System.IO.File.WriteAllText(targetOutputPath, markdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        string source = ProcessorExecutionOptions.ReadSourcePath(options, fullPath);
        AddNotice(source, language, "core_pdf2md_notice_scanned", pages.Where(page => page.IsPicture).Select(page => page.Objects.Number).ToList());
        AddNotice(source, language, "core_pdf2md_notice_missing_pictures", cutter.MissingPages);
        Report(FinishedProgress, "core_word2md_done");
    }

    private static List<PageLayout> ReadPages(string path, string language, Action<int, int> onPage, CancellationToken cancellationToken)
    {
        using var reader = new PdfObjectReader(path);
        if (reader.PageCount == 0)
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(language, "core_pdf_no_pages"));
        return PdfLayoutReader.Read(reader, onPage, cancellationToken);
    }

    private static void AddNotice(string source, string language, string key, IReadOnlyCollection<int> pages)
    {
        if (pages.Count > 0)
            ConversionFileNoticeScope.AddMessage(source, ExecutionLocalizationOptions.Text(language, key, ("pages", PageNumbers.Format(pages))));
    }
}
