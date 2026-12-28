using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Clickra.Core.Processors;
using Clickra.Core.Modules.Pdf.Split.Application;

namespace Clickra.Core.Modules.Pdf.Split.Processing;

/// <summary>
/// Splits a single PDF file into multiple output documents based on a page-range
/// specification, or writes one output file per page when the spec is "all" or "each".
/// </summary>
public class PdfSplitProcessor : SingleFileProcessorBase
{
    private const string PagesOptionKey = "pages";

    /// <summary>Returns the file-name suffix appended to split output files.</summary>
    protected override string GetOutputSuffix() => "_split.pdf";

    /// <summary>
    /// Reads the input PDF, parses the "pages" option and writes the resulting
    /// segment documents, reporting progress through <paramref name="onProgress"/>.
    /// </summary>
    /// <param name="fullPath">Path of the input PDF.</param>
    /// <param name="targetOutputPath">Path of the single-segment output document; a base
    /// name for multi-segment or split-each outputs.</param>
    /// <param name="fileIndex">Index of this file among all processed files (0-based).</param>
    /// <param name="totalFiles">Total number of files being processed.</param>
    /// <param name="options">Processor options; the "pages" key holds the page-range spec.</param>
    /// <param name="onProgress">Optional progress callback receiving (progress, max, message).</param>
    /// <param name="cancellationToken">Cancellation token to abort the split mid-way.</param>
    protected override void ProcessSingleFile(string fullPath, string targetOutputPath, int fileIndex, int totalFiles, Dictionary<string, object>? options, Action<int, int, string>? onProgress, CancellationToken cancellationToken)
    {
        string pagesSpec = "all";
        if (options?.TryGetValue(PagesOptionKey, out var pObj) == true && pObj is string pStr && !string.IsNullOrWhiteSpace(pStr))
        {
            pagesSpec = pStr.Trim();
        }
        string? password = options?.TryGetValue("password", out var pwdObj) == true ? pwdObj as string : null;

        int progressBase = ProgressCalculator.GetProgressBase(fileIndex);
        int totalProgressMax = ProgressCalculator.GetProgressMax(totalFiles);
        string language = ExecutionLocalizationOptions.ReadLanguage(options);

        onProgress?.Invoke(progressBase + 10, totalProgressMax, ExecutionLocalizationOptions.Text(language, "core_progress_reading_pdf"));

        using var inDoc = OpenInputDocument(fullPath, password);
        int pageCount = inDoc.PageCount;
        if (pageCount == 0)
        {
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(language, "core_pdf_no_pages"));
        }

        string baseDir = Path.GetDirectoryName(Path.GetFullPath(targetOutputPath)) ??
                         Path.GetDirectoryName(fullPath) ??
                         ".";

        var ctx = new SplitContext(ProcessorExecutionOptions.ReadSourcePath(options, fullPath), baseDir, progressBase, totalProgressMax, onProgress, language, cancellationToken);
        bool splitEach = pagesSpec.Equals("all", StringComparison.OrdinalIgnoreCase) ||
                        pagesSpec.Equals("each", StringComparison.OrdinalIgnoreCase);

        if (splitEach)
        {
            SplitEachPage(inDoc, pageCount, ctx);
        }
        else
        {
            string[] segments = pagesSpec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (segments.Length > 1)
            {
                ExtractSegments(inDoc, segments, ctx);
            }
            else
            {
                ExtractSingleRange(inDoc, pagesSpec, targetOutputPath, ctx);
            }
        }

        ctx.OnProgress?.Invoke(ctx.ProgressBase + 100, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(language, "core_split_done"));
    }

    /// <summary>Writes one output file per page ("all" / "each" spec).</summary>
    private static void SplitEachPage(PdfDocument inDoc, int pageCount, SplitContext ctx)
    {
        for (int i = 0; i < pageCount; i++)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            int progress = ctx.ProgressBase + 10 + (int)((i + 1) * 85.0 / pageCount);
            ctx.OnProgress?.Invoke(progress, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_split_progress_page", ("current", i + 1), ("total", pageCount)));

            using var outDoc = new PdfDocument();
            outDoc.AddPage(inDoc.Pages[i]);
            outDoc.Save(ctx.ResolvePartPath($"page_{(i + 1):D3}"));
        }
    }

    /// <summary>Writes one output file per ";"-separated segment of the spec, failing loudly
    /// when a segment resolves to no pages. Segments with the same first and last page get numbered names.</summary>
    private static void ExtractSegments(PdfDocument inDoc, string[] segments, SplitContext ctx)
    {
        for (int s = 0; s < segments.Length; s++)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            string segSpec = segments[s];
            List<int> targetPages = ParsePageRange(segSpec, inDoc.PageCount);
            if (targetPages.Count == 0)
            {
                throw new ArgumentException(ExecutionLocalizationOptions.Text(ctx.Language, "core_pages_invalid", (PagesOptionKey, segSpec), ("count", inDoc.PageCount)));
            }

            int progress = ctx.ProgressBase + 10 + (int)((s + 1) * 85.0 / segments.Length);
            ctx.OnProgress?.Invoke(progress, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_split_progress_part", ("current", s + 1), ("total", segments.Length), ("first", targetPages[0]), ("last", targetPages[^1])));

            using var outDoc = new PdfDocument();
            foreach (int pageNum in targetPages)
            {
                outDoc.AddPage(inDoc.Pages[pageNum - 1]);
            }

            outDoc.Save(ctx.ResolvePartPath($"{targetPages[0]}-{targetPages[^1]}"));
        }
    }

    /// <summary>Writes a single output document for one page-range spec.</summary>
    private static void ExtractSingleRange(PdfDocument inDoc, string pagesSpec, string targetOutputPath, SplitContext ctx)
    {
        List<int> targetPages = ParsePageRange(pagesSpec, inDoc.PageCount);
        if (targetPages.Count == 0)
        {
            throw new ArgumentException(ExecutionLocalizationOptions.Text(ctx.Language, "core_pages_invalid", (PagesOptionKey, pagesSpec), ("count", inDoc.PageCount)));
        }

        ctx.OnProgress?.Invoke(ctx.ProgressBase + 40, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_split_progress_pages", ("count", targetPages.Count)));

        using var outDoc = new PdfDocument();
        foreach (int pageNum in targetPages)
        {
            ctx.CancellationToken.ThrowIfCancellationRequested();
            outDoc.AddPage(inDoc.Pages[pageNum - 1]);
        }

        ctx.OnProgress?.Invoke(ctx.ProgressBase + 90, ctx.TotalProgressMax, ExecutionLocalizationOptions.Text(ctx.Language, "core_progress_saving"));
        outDoc.Save(targetOutputPath);
    }

    /// <summary>Bundles the output naming, progress-reporting and cancellation plumbing shared by the
    /// segment-extraction helpers.</summary>
    private readonly record struct SplitContext(string SourcePath, string OutputDirectory, int ProgressBase, int TotalProgressMax, Action<int, int, string>? OnProgress, string Language, CancellationToken CancellationToken)
    {
        /// <summary>Free path for one part, named after the source file, e.g. "report_page_001.pdf".</summary>
        public string ResolvePartPath(string partName) =>
            ResolveFreeOutputPath(
                SourcePath,
                Path.Combine(OutputDirectory, $"{Path.GetFileNameWithoutExtension(SourcePath)}_{partName}.pdf"));
    }

    /// <summary>
    /// Returns the number of pages in the PDF at <paramref name="fullPath"/>, or 0 when the
    /// file cannot be opened.
    /// </summary>
    /// <param name="fullPath">Path of the PDF file.</param>
    /// <param name="password">Optional password for encrypted PDFs.</param>
    /// <returns>The page count, or 0 on failure.</returns>
    public static int GetPageCount(string fullPath, string? password = null)
    {
        try
        {
            using var inDoc = OpenInputDocument(fullPath, password);
            return inDoc.PageCount;
        }
        catch
        {
            return 0;
        }
    }

    private static PdfDocument OpenInputDocument(string fullPath, string? password) =>
        string.IsNullOrEmpty(password)
            ? PdfReader.Open(fullPath, PdfDocumentOpenMode.Import)
            : PdfReader.Open(fullPath, password, PdfDocumentOpenMode.Import);

    /// <summary>
    /// Returns true when the PDF at <paramref name="fullPath"/> is encrypted and requires a password.
    /// </summary>
    public static bool IsPasswordProtected(string fullPath)
    {
        try
        {
            // skipcq: CS-W1100
            using var inDoc = PdfReader.Open(fullPath, PdfDocumentOpenMode.Import);
            return false;
        }
        catch (PdfReaderException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        // skipcq: CS-R1008
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Builds a page-range specification string ("1-3; 5; 7-9") from a split mode and its
    /// parameters. Mode 0 uses <paramref name="customSegments"/> verbatim, mode 1 splits
    /// every page ("all"), and mode 2 groups pages into fixed-size chunks.
    /// </summary>
    /// <param name="mode">Split mode: 0 = custom segments, 1 = split every page, 2 = fixed pages per segment.</param>
    /// <param name="nPages">Pages per segment when <paramref name="mode"/> is 2.</param>
    /// <param name="totalPages">Total number of pages in the source document.</param>
    /// <param name="customSegments">User-defined segments (1-based inclusive ranges) for mode 0.</param>
    /// <returns>A ";"-separated range spec, or "all" when every page is split individually.</returns>
    public static string BuildSegmentSpec(int mode, int nPages, int totalPages, IReadOnlyList<(int Start, int End)> customSegments) =>
        PdfSplitSpecBuilder.BuildSegmentSpec(mode, nPages, totalPages, customSegments);

    /// <summary>
    /// Parses a page-range specification such as "1-3", "1, 5, 8-10" or "12-15" into a sorted
    /// list of 1-based page numbers, clamped to [1, <paramref name="totalPages"/>].
    /// </summary>
    /// <param name="spec">Comma-separated single pages and inclusive ranges.</param>
    /// <param name="totalPages">Total number of pages in the source document.</param>
    /// <returns>Sorted, de-duplicated page numbers; empty when nothing is in range.</returns>
    public static List<int> ParsePageRange(string spec, int totalPages)
    {
        var result = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(spec)) return result.ToList();

        string[] parts = spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            if (part.Contains('-'))
            {
                string[] range = part.Split('-', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (range.Length == 2 && int.TryParse(range[0], out int start) && int.TryParse(range[1], out int end))
                {
                    int min = Math.Max(1, Math.Min(start, end));
                    int max = Math.Min(totalPages, Math.Max(start, end));
                    for (int p = min; p <= max; p++)
                    {
                        result.Add(p);
                    }
                }
            }
            else if (int.TryParse(part, out int singlePage) && singlePage >= 1 && singlePage <= totalPages)
            {
                result.Add(singlePage);
            }
        }

        return result.OrderBy(x => x).ToList();
    }
}
