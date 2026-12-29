using System;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Processors;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Clickra.Core.Modules.Pdf.Compression.Processing;

public interface IPdfCompressionEngine
{
    void Compress(
        string inputPath,
        string outputPath,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress = null,
        CancellationToken cancellationToken = default);
}

public sealed class NativePdfCompressionEngine : IPdfCompressionEngine
{
    public void Compress(
        string inputPath,
        string outputPath,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress = null,
        CancellationToken cancellationToken = default)
        => CompressFile(inputPath, outputPath, options, onProgress, maxDegreeOfParallelism: 0, cancellationToken);

    internal static void CompressFile(
        string inputPath,
        string outputPath,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress,
        int maxDegreeOfParallelism,
        CancellationToken cancellationToken = default)
    {
        if (!System.IO.File.Exists(inputPath))
            throw new FileNotFoundException("Input PDF file was not found.", inputPath);

        long inputBytes = new FileInfo(inputPath).Length;
        string? outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir))
            Directory.CreateDirectory(outputDir);

        string tempDir = Path.Combine(Path.GetTempPath(), "ClickraPdfCompression", Guid.NewGuid().ToString("N"));
        string tempOutput = Path.Combine(tempDir, Path.GetFileName(outputPath));
        Directory.CreateDirectory(tempDir);

        try
        {
            EnsureFontResolver();
            var progress = new CompressionProgress(onProgress, ExecutionLocalizationOptions.ReadLanguage(options));
            CompressedCopy copy = WriteCompressedCopy(
                inputPath, tempOutput, PdfCompressionSettings.Parse(options), progress, maxDegreeOfParallelism, cancellationToken);
            long outputBytes = PublishSmallerFile(inputPath, inputBytes, tempOutput, outputPath, copy.SourceEncrypted);
            progress.ReportDone(inputBytes, outputBytes, copy.Report);
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private static void EnsureFontResolver()
    {
        try
        {
            if (PdfSharp.Fonts.GlobalFontSettings.FontResolver == null)
                PdfSharp.Fonts.GlobalFontSettings.FontResolver = new ClickraFontResolver();
        }
        catch { /* Ignored: font resolver setup is best-effort; default fonts still render. */ }
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // Best-effort cleanup; ignore errors deleting temp directory
        }
    }

    private readonly record struct CompressedCopy(PdfCompressionOptimizationReport Report, bool SourceEncrypted);

    private static CompressedCopy WriteCompressedCopy(
        string inputPath,
        string tempOutput,
        PdfCompressionSettings settings,
        CompressionProgress progress,
        int maxDegreeOfParallelism,
        CancellationToken cancellationToken)
    {
        progress.ReportReading();
        using var source = OpenSourceDocument(inputPath);
        bool sourceEncrypted = source.SecurityHandler != null && source.SecurityHandler.Elements.Count > 0;
        using var output = new PdfDocument();

        CopyDocumentInfo(source, output, settings.Level);

        int pageCount = source.PageCount;
        for (int i = 0; i < pageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.AddPage(source.Pages[i]);
            progress.ReportPage(i + 1, pageCount);
        }

        cancellationToken.ThrowIfCancellationRequested();
        PdfCompressionOptimizationReport report = PdfStructuralCompressionOptimizer.Optimize(
            output,
            settings,
            inputPath,
            progress.ReportImage,
            progress.ReportLossless,
            cancellationToken,
            maxDegreeOfParallelism);

        cancellationToken.ThrowIfCancellationRequested();
        progress.ReportSaving();
        output.Save(tempOutput);

        if (!System.IO.File.Exists(tempOutput) || new FileInfo(tempOutput).Length <= 0)
            throw new InvalidOperationException("PDF optimization failed: output PDF file was not created.");
        return new CompressedCopy(report, sourceEncrypted);
    }

    /// <summary>
    /// Puts the compressed file in place, or a copy of the original when compressing did not help. An encrypted source
    /// always gives the compressed file, because its copy would still be locked. Returns the size of what was written.
    /// </summary>
    private static long PublishSmallerFile(
        string inputPath, long inputBytes, string tempOutput, string outputPath, bool sourceEncrypted)
    {
        long outputBytes = new FileInfo(tempOutput).Length;
        if (!sourceEncrypted && inputBytes > 0 && outputBytes >= inputBytes)
        {
            System.IO.File.Copy(inputPath, outputPath, overwrite: true);
            return inputBytes;
        }

        ReplaceOutput(tempOutput, outputPath);
        return outputBytes;
    }

    private static void CopyDocumentInfo(PdfDocument source, PdfDocument output, PdfCompressionLevel level)
    {
        if (level == PdfCompressionLevel.Small)
            return;

        output.Info.Title = source.Info.Title;
        output.Info.Subject = source.Info.Subject;
        output.Info.Author = source.Info.Author;
        output.Info.Keywords = source.Info.Keywords;
    }

    private static void ReplaceOutput(string tempOutput, string outputPath)
    {
        if (System.IO.File.Exists(outputPath))
            System.IO.File.Delete(outputPath);

        System.IO.File.Move(tempOutput, outputPath);
    }

    public static string FormatCompressionSummary(long inputBytes, long outputBytes) =>
        FormatCompressionSummary(inputBytes, outputBytes, "");

    public static string FormatCompressionSummary(long inputBytes, long outputBytes, string language) =>
        FormatCompressionSummary(inputBytes, outputBytes, language, failedImages: 0);

    public static string FormatCompressionSummary(long inputBytes, long outputBytes, string language, int failedImages) =>
        FormatCompressionSummary(inputBytes, outputBytes, language, failedImages, PdfCompressionNoSavingsReason.None);

    internal static string FormatCompressionSummary(
        long inputBytes,
        long outputBytes,
        string language,
        int failedImages,
        PdfCompressionNoSavingsReason noSavingsReason)
    {
        const string beforeParam = "before";
        const string afterParam = "after";

        string before = FormatFileSize(inputBytes);
        string after = FormatFileSize(outputBytes);

        if (inputBytes <= 0)
            return ExecutionLocalizationOptions.Text(language, "core_compress_done_size_only", (afterParam, after));

        long savedBytes = inputBytes - outputBytes;
        if (savedBytes <= 0)
        {
            if (failedImages > 0)
            {
                string failKey = failedImages == 1
                    ? "core_compress_done_with_failures_not_smaller_one"
                    : "core_compress_done_with_failures_not_smaller";
                return ExecutionLocalizationOptions.Text(language, failKey, (beforeParam, before), (afterParam, after), ("count", failedImages));
            }
            string reasonKey = noSavingsReason switch
            {
                PdfCompressionNoSavingsReason.MainlyTextOrVectors => "core_compress_done_not_smaller_text",
                PdfCompressionNoSavingsReason.ImagesAlreadySmall => "core_compress_done_not_smaller_images_small",
                PdfCompressionNoSavingsReason.UnsupportedImageFormats => "core_compress_done_not_smaller_unsupported",
                _ => "core_compress_done_not_smaller"
            };
            return ExecutionLocalizationOptions.Text(language, reasonKey, (beforeParam, before), (afterParam, after));
        }

        // Whole percent; anything that did shrink reads as at least 1%.
        int savedPercent = Math.Max(1, (int)Math.Round(savedBytes * 100.0 / inputBytes, MidpointRounding.AwayFromZero));
        if (failedImages > 0)
        {
            string partialKey = failedImages == 1
                ? "core_compress_done_with_failures_one"
                : "core_compress_done_with_failures";
            return ExecutionLocalizationOptions.Text(language, partialKey, (beforeParam, before), (afterParam, after), ("percent", savedPercent), ("count", failedImages));
        }
        return ExecutionLocalizationOptions.Text(language, "core_compress_done", (beforeParam, before), (afterParam, after), ("percent", savedPercent));
    }

    private static string FormatFileSize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double value = Math.Max(0, bytes);
        int unitIndex = 0;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        string valueStr = unitIndex == 0
            ? value.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            : value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        return $"{valueStr} {units[unitIndex]}";
    }

    private static PdfDocument OpenSourceDocument(string inputPath)
    {
        try
        {
            return PdfReader.Open(inputPath, PdfDocumentOpenMode.Import);
        }
        catch (PdfReaderException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase))
        {
            throw new PdfEncryptedException("PdfEncrypted", inputPath, innerException: ex);
        }
    }

    /// <summary>Turns each step into the percentage and sentence shown to the user.</summary>
    private sealed class CompressionProgress(Action<int, int, string>? onProgress, string language)
    {
        private readonly MonotonicProgressCounter _images = new();
        private readonly MonotonicProgressCounter _streams = new();
        private readonly MonotonicProgressReporter _reporter = new(onProgress);

        public void ReportReading() => Report(10, "core_progress_reading_pdf");

        public void ReportPage(int current, int total) =>
            Report(12 + (int)(current * 8.0 / total), "core_compress_progress_page", ("current", current), ("total", total));

        public void ReportImage(int completed, int total)
        {
            if (total > 0 && _images.TryAdvance(completed))
            {
                _reporter.Report(
                    20 + (int)(completed * 65.0 / total),
                    () => ExecutionLocalizationOptions.Text(language, "core_compress_progress_image", ("current", completed), ("total", total)));
            }
        }

        public void ReportLossless(int completed, int total)
        {
            if (total > 0 && _streams.TryAdvance(completed))
            {
                _reporter.Report(
                    85 + (int)(completed * 10.0 / total),
                    () => ExecutionLocalizationOptions.Text(language, "core_compress_progress_tidying"));
            }
        }

        public void ReportSaving() => Report(95, "core_progress_saving");

        public void ReportDone(long inputBytes, long outputBytes, PdfCompressionOptimizationReport report) =>
            onProgress?.Invoke(100, 100, FormatCompressionSummary(inputBytes, outputBytes, language, report.FailedImages, report.NoSavingsReason));

        private void Report(int progress, string key, params (string Name, object? Value)[] values) =>
            onProgress?.Invoke(progress, 100, ExecutionLocalizationOptions.Text(language, key, values));
    }

    private sealed class MonotonicProgressCounter
    {
        private int _max;

        public bool TryAdvance(int value)
        {
            while (true)
            {
                int current = Volatile.Read(ref _max);
                if (value <= current)
                    return false;
                if (Interlocked.CompareExchange(ref _max, value, current) == current)
                    return true;
            }
        }
    }

    private sealed class MonotonicProgressReporter(Action<int, int, string>? onProgress)
    {
        private readonly object _gate = new();
        private int _lastProgress;

        public void Report(int progress, Func<string> messageFactory)
        {
            if (onProgress == null) return;
            lock (_gate)
            {
                if (progress < _lastProgress) return;
                _lastProgress = progress;
                onProgress(progress, 100, messageFactory());
            }
        }
    }
}
