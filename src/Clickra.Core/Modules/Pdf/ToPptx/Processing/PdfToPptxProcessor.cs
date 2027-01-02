using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Shared;
using Clickra.Core.Modules.Pdf.Split.Processing;
using Clickra.Core.Modules.Pdf.ToPptx.Application;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing;

/// <summary>Writes a presentation in which the text, shapes and pictures of a PDF are separate, editable objects.</summary>
public sealed class PdfToPptxProcessor : SingleFileProcessorBase
{
    public const string Extension = ".pptx";

    private const int FirstPageProgress = 5;
    private const int LastPageProgress = 98;

    private readonly TextReaderOpener _openReader;

    public PdfToPptxProcessor() : this(TextRecognition.Open)
    {
    }

    internal PdfToPptxProcessor(TextReaderOpener openReader) => _openReader = openReader;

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
        var progress = new Progress(language, message => onProgress?.Invoke(
            ProgressCalculator.GetProgressBase(fileIndex) + message.Percent, ProgressCalculator.GetProgressMax(totalFiles), message.Text));
        progress.Report(FirstPageProgress, "core_progress_reading_pdf");

        using var reader = new PdfPageReader(fullPath);
        List<int> pages = ResolvePages(options, reader.PageCount, language);
        using var converter = new PresentationConverter(reader, fullPath, ReadObjectNames(language), _openReader);
        // The finished file appears in one step, so a stopped conversion leaves nothing half-written behind.
        string unfinished = $"{targetOutputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(targetOutputPath))!);
            using (FileStream output = System.IO.File.Create(unfinished))
                converter.Convert(pages, output, progress, cancellationToken);
            System.IO.File.Move(unfinished, targetOutputPath, overwrite: true);
        }
        catch (PageUnreadableException ex)
        {
            throw new InvalidOperationException(
                ExecutionLocalizationOptions.Text(language, "core_to_pptx_page_failed", ("page", ex.Page)), ex);
        }
        finally
        {
            System.IO.File.Delete(unfinished);
        }

        string source = ProcessorExecutionOptions.ReadSourcePath(options, fullPath);
        foreach (string notice in DescribeNotes(converter.Notes, language))
            ConversionFileNoticeScope.AddMessage(source, notice);
        progress.Report(100, "core_to_pptx_done");
    }

    /// <summary>One sentence for each thing the user should check or can do.</summary>
    internal static IEnumerable<string> DescribeNotes(PresentationNotes notes, string language)
    {
        string Describe(string key, List<int> pages) =>
            ExecutionLocalizationOptions.Text(language, key, ("pages", PageNumbers.Format(pages)));

        if (notes.Recognized.Count > 0)
            yield return Describe("core_to_pptx_notice_check_text", notes.Recognized);
        if (notes.KeptAsPicture.Count > 0)
        {
            yield return Describe(
                notes.Problem == RecognitionProblem.Download ? "core_to_pptx_notice_download_failed" : "core_to_pptx_notice_no_recognition",
                notes.KeptAsPicture);
        }
        if (notes.MissingPictures.Count > 0)
            yield return Describe("core_to_pptx_notice_missing_pictures", notes.MissingPictures);
    }

    private static List<int> ResolvePages(Dictionary<string, object>? options, int count, string language)
    {
        if (count == 0)
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(language, "core_pdf_no_pages"));
        string? range = options?.GetValueOrDefault(PdfToPptxOptions.PagesOptionKey) as string;
        if (string.IsNullOrWhiteSpace(range) || range.Trim().Equals(PdfToPptxOptions.AllPages, StringComparison.OrdinalIgnoreCase))
            return Enumerable.Range(1, count).ToList();
        List<int> pages = PdfSplitProcessor.ParsePageRange(range, count);
        return pages.Count > 0
            ? pages
            : throw new ArgumentException(ExecutionLocalizationOptions.Text(language, "core_pages_invalid", ("pages", range), ("count", count)));
    }

    private static ObjectNames ReadObjectNames(string language) => new(
        ExecutionLocalizationOptions.Text(language, "core_to_pptx_object_text"),
        ExecutionLocalizationOptions.Text(language, "core_to_pptx_object_shape"),
        ExecutionLocalizationOptions.Text(language, "core_to_pptx_object_line"),
        ExecutionLocalizationOptions.Text(language, "core_to_pptx_object_picture"));

    /// <summary>Spreads the progress of one file over its pages.</summary>
    private sealed class Progress(string language, Action<(int Percent, string Text)> report) : IPresentationProgress
    {
        private int _percent;

        public void Report(int percent, string key, params (string Name, object? Value)[] values)
        {
            _percent = percent;
            report((percent, ExecutionLocalizationOptions.Text(language, key, values)));
        }

        public void StartPage(int page, int index, int count) => ReportPage("core_to_pptx_progress_page", page, index, count);

        public void RecognizeText(int page, int index, int count) => ReportPage("core_to_pptx_progress_recognizing", page, index, count);

        public void DownloadModels(int percent) => Report(_percent, "core_to_pptx_progress_downloading", ("percent", percent));

        private void ReportPage(string key, int page, int index, int count) => Report(
            FirstPageProgress + (LastPageProgress - FirstPageProgress) * index / count, key, ("page", page), ("current", index + 1), ("total", count));
    }
}
