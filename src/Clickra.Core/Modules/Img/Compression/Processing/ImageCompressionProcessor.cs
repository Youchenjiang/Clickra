using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Clickra.Core.Processors;
using Clickra.Core.Modules.Img.Compression.Application;

namespace Clickra.Core.Modules.Img.Compression.Processing;
using Clickra.Core.Rendering;
using Clickra.Core.Modules.Img.Shared.Infrastructure;

/// <summary>Compresses an image in its existing format: re-encodes at the saved quality level
/// and, when a max long edge is configured, downscales to it. The caller supplies the output
/// path (the registry's <c>_compressed</c> name), so the source file is never overwritten —
/// mirroring <see cref="ImageFormatConvertProcessor"/>, which is also one command per file.
/// <para>
/// The quality level comes from <see cref="ImageCompressionOptions"/> while codec checks use
/// the same WIC/libwebp capability helpers as image format conversion, so compression cannot
/// silently take a different codec path.
/// </para></summary>
public class ImageCompressionProcessor : MultiFileProcessorBase
{
    private sealed class PromotionState
    {
        public object SyncRoot { get; } = new();
        public long LatestSequence { get; set; }
        public int ActiveRequests { get; set; }
    }

    private static readonly ConcurrentDictionary<string, PromotionState> PromotionStates =
        new(StringComparer.OrdinalIgnoreCase);
    private static long _nextRequestSequence;

    private const string OptionLevel = "level";
    private const string OptionQuality = "quality";
    private const string OptionMaxDimension = "max_dimension";

    private string? _outputPath;
    private int _quality = ImageCompressionOptions.GetQuality(ImageCompressionLevel.Small);
    private int _maxDimension;
    private string _language = ClickraSettings.DefaultEmpty;
    private string? _normalizedOutputPath;
    private PromotionState? _promotionState;
    private long _requestSequence;

    public override void Process(List<string> files, string? outputPath, Dictionary<string, object>? options = null, Action<int, int, string>? onProgress = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(outputPath)) throw new ArgumentException("Output path is required for image compression.");
        _outputPath = outputPath;
        _normalizedOutputPath = Path.GetFullPath(outputPath);

        if (!ImageCompressionOptions.TryParseLevel(GetString(options, OptionLevel), out ImageCompressionLevel level))
            throw new ArgumentException($"Unknown image compression level '{GetString(options, OptionLevel)}'.");

        _quality = GetInt(options, OptionQuality) ?? ImageCompressionOptions.GetQuality(level);
        if (_quality is < 1 or > 100)
            throw new ArgumentException($"Image compression quality must be between 1 and 100, got {_quality}.");

        // 0 keeps the original size, which is what the settings registry documents.
        _maxDimension = Math.Max(0, GetInt(options, OptionMaxDimension) ?? 0);
        _language = ExecutionLocalizationOptions.ReadLanguage(options);

        RegisterPromotionRequest();
        try
        {
            base.Process(files, outputPath, options, onProgress, cancellationToken);
        }
        finally
        {
            ReleasePromotionRequest();
        }
    }

    protected override void ProcessFile(string filePath, int fileIndex, int totalFiles, Dictionary<string, object>? options, Action<int, int, string>? onProgress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        onProgress?.Invoke((fileIndex * 100) + 10, totalFiles * 100, ExecutionLocalizationOptions.Text(_language,
            "img_compress_progress_compressing", ("name", Path.GetFileName(filePath)), ("current", fileIndex + 1), ("total", totalFiles)));

        if (!System.IO.File.Exists(filePath)) throw new FileNotFoundException("Image file not found", filePath);

        // Compressing into the file being read would destroy the only copy of the input; application
        // output planning rejects collisions, so reaching this means a caller built its own path.
        if (string.Equals(Path.GetFullPath(filePath), Path.GetFullPath(_outputPath!), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Image compression must not write over the file it is compressing.");

        EnsureCodecAvailable(filePath);

        string extension = Path.GetExtension(filePath).ToLowerInvariant();
        if (IsMultiFrameImage(filePath, extension))
        {
            if (_maxDimension > 0)
                throw new NotSupportedException(ExecutionLocalizationOptions.Text(_language, "error_img_compress_multiframe_resize", ("name", Path.GetFileName(filePath))));

            PreserveOriginal(
                filePath,
                extension,
                onProgress,
                fileIndex,
                totalFiles,
                "img_compress_progress_preserving",
                cancellationToken);
            return;
        }

        IBitmapService bitmapService = BitmapServiceProvider.Current;
        using IBitmapImage source = bitmapService.LoadFromFile(filePath);
        using IBitmapImage? resized = ResizeToLongEdge(bitmapService, source, _maxDimension);
        bool wasResized = resized is not null;
        IBitmapImage imageToSave = resized ?? source;

        cancellationToken.ThrowIfCancellationRequested();

        // PNG/GIF are already lossless. Re-encoding them without either a useful indexed-palette
        // reduction (PNG) or a requested resize only throws metadata away and can make the file
        // larger. Preserve the original bytes in that case.
        if (extension == ".gif" && !wasResized)
        {
            PreserveOriginal(
                filePath,
                extension,
                onProgress,
                fileIndex,
                totalFiles,
                "img_compress_progress_preserving",
                cancellationToken);
            return;
        }

        using IBitmapImage? indexedPng = extension == ".png"
            ? bitmapService.TryCreateIndexedPngBitmap(imageToSave, cancellationToken)
            : null;

        if (extension == ".png" && indexedPng is null && !wasResized)
        {
            PreserveOriginal(
                filePath,
                extension,
                onProgress,
                fileIndex,
                totalFiles,
                "img_compress_progress_preserving",
                cancellationToken);
            return;
        }

        onProgress?.Invoke((fileIndex * 100) + 70, totalFiles * 100, ExecutionLocalizationOptions.Text(_language,
            "core_progress_saving_file", ("name", Path.GetFileName(filePath))));

        string candidatePath = CreateCandidatePath(extension);
        try
        {
            Save(indexedPng ?? imageToSave, extension, candidatePath);
            cancellationToken.ThrowIfCancellationRequested();

            // "Compress" must never hand the user a larger file. If the encoder made no
            // improvement, preserve the original bytes at the requested output name instead.
            if (!wasResized && new FileInfo(candidatePath).Length >= new FileInfo(filePath).Length)
            {
                TryDelete(candidatePath);
                PreserveOriginal(
                    filePath,
                    extension,
                    onProgress,
                    fileIndex,
                    totalFiles,
                    "img_compress_progress_not_smaller",
                    cancellationToken);
                return;
            }

            PromoteCandidate(candidatePath);
        }
        finally
        {
            TryDelete(candidatePath);
        }
    }

    /// <summary>Fails loudly when compression cannot decode or re-encode the source format.</summary>
    private void EnsureCodecAvailable(string filePath)
    {
        IBitmapService bitmapService = BitmapServiceProvider.Current;
        string extension = Path.GetExtension(filePath).ToLowerInvariant();
        if (WicImageHelper.IsHeifExtension(extension))
        {
            if (!bitmapService.IsHeicDecoderAvailable())
                throw new NotSupportedException(ExecutionLocalizationOptions.Text(_language, "error_heic_decoder_missing"));
            if (!bitmapService.IsHeicEncoderAvailable())
                throw new NotSupportedException(ExecutionLocalizationOptions.Text(_language, "error_heic_codec_missing"));
        }
        if (extension == ".webp" && !bitmapService.IsWebpEncoderAvailable())
            throw new NotSupportedException(ExecutionLocalizationOptions.Text(_language, "error_img_compress_unsupported", ("format", "WebP")));
    }

    /// <summary>Returns true when GIF/TIFF input contains multiple frames/pages that a single
    /// Bitmap re-encode would silently discard.</summary>
    private static bool IsMultiFrameImage(string filePath, string extension) =>
        BitmapServiceProvider.Current.IsMultiFrameImage(filePath, extension);

    /// <summary>Downscales so the long edge lands exactly on <paramref name="maxDimension"/>,
    /// preserving the aspect ratio. Returns null when no resizing is needed, so the caller can
    /// keep using the decoded source instead of paying for a second bitmap.</summary>
    private static IBitmapImage? ResizeToLongEdge(IBitmapService bitmapService, IBitmapImage source, int maxDimension)
    {
        if (maxDimension <= 0) return null;

        int longEdge = Math.Max(source.Width, source.Height);
        if (longEdge <= maxDimension) return null;

        double scale = (double)maxDimension / longEdge;
        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
        int height = Math.Max(1, (int)Math.Round(source.Height * scale));

        return bitmapService.ResizeHighQuality(source, width, height, preserveDpi: true);
    }

    /// <summary>Re-encodes the image into the format its source file already uses, so "compress"
    /// never silently changes the user's file type. Quality applies where the codec supports it
    /// (JPEG/WebP/HEIC); PNG, BMP, GIF and TIFF re-encode losslessly through their own encoder.</summary>
    private void Save(IBitmapImage image, string extension, string outputPath)
    {
        ClickraImageFormat format = extension switch
        {
            ".jpg" or ".jpeg" => ClickraImageFormat.Jpeg,
            ".webp" => ClickraImageFormat.Webp,
            ".heic" or ".heif" or ".hif" => ClickraImageFormat.Heic,
            ".png" => ClickraImageFormat.Png,
            ".bmp" => ClickraImageFormat.Bmp,
            ".gif" => ClickraImageFormat.Gif,
            ".tif" or ".tiff" => ClickraImageFormat.Tiff,
            _ => throw new NotSupportedException(ExecutionLocalizationOptions.Text(_language,
                "error_img_compress_unsupported", ("format", extension.TrimStart('.').ToUpperInvariant())))
        };
        if (format == ClickraImageFormat.Heic && !BitmapServiceProvider.Current.IsHeicEncoderAvailable())
            throw new NotSupportedException(ExecutionLocalizationOptions.Text(_language, "error_heic_codec_missing"));

        BitmapServiceProvider.Current.SaveToFile(image, outputPath, format, _quality, _language);
    }

    /// <summary>Copies the source bytes to the normal _compressed output without decoding them.</summary>
    private void PreserveOriginal(
        string sourcePath,
        string extension,
        Action<int, int, string>? onProgress,
        int fileIndex,
        int totalFiles,
        string progressKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        onProgress?.Invoke((fileIndex * 100) + 70, totalFiles * 100, ExecutionLocalizationOptions.Text(_language,
            progressKey, ("name", Path.GetFileName(sourcePath))));

        string candidatePath = CreateCandidatePath(extension);
        try
        {
            CopyFileCancellable(sourcePath, candidatePath, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            PromoteCandidate(candidatePath);
        }
        finally
        {
            TryDelete(candidatePath);
        }
    }

    private string CreateCandidatePath(string extension)
    {
        string outputPath = Path.GetFullPath(_outputPath!);
        string directory = Path.GetDirectoryName(outputPath) ?? Environment.CurrentDirectory;
        Directory.CreateDirectory(directory);
        return Path.Combine(
            directory,
            $".{Path.GetFileNameWithoutExtension(outputPath)}.{Guid.NewGuid():N}.clickra{extension}");
    }

    private void RegisterPromotionRequest()
    {
        string outputPath = _normalizedOutputPath!;
        while (true)
        {
            PromotionState state = PromotionStates.GetOrAdd(outputPath, _ => new PromotionState());
            lock (state.SyncRoot)
            {
                if (!PromotionStates.TryGetValue(outputPath, out PromotionState? current) || !ReferenceEquals(current, state))
                    continue;

                long sequence = Interlocked.Increment(ref _nextRequestSequence);
                state.ActiveRequests++;
                state.LatestSequence = sequence;
                _promotionState = state;
                _requestSequence = sequence;
                return;
            }
        }
    }

    private void ReleasePromotionRequest()
    {
        PromotionState? state = _promotionState;
        string? outputPath = _normalizedOutputPath;
        if (state is null || outputPath is null) return;

        lock (state.SyncRoot)
        {
            state.ActiveRequests--;
            if (state.ActiveRequests == 0)
                PromotionStates.TryRemove(outputPath, out _);
        }
        _promotionState = null;
    }

    private void PromoteCandidate(string candidatePath)
    {
        PromotionState state = _promotionState
            ?? throw new InvalidOperationException("Image compression promotion state was not initialized.");
        lock (state.SyncRoot)
        {
            if (state.LatestSequence != _requestSequence) return;
            System.IO.File.Move(candidatePath, _outputPath!, overwrite: true);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
        catch
        {
            // Best-effort cleanup only. A conversion failure must preserve the original exception.
        }
    }

    private static void CopyFileCancellable(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        const int BufferSize = 128 * 1024;
        using var source = new FileStream(
            sourcePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            BufferSize,
            FileOptions.SequentialScan);
        using var destination = new FileStream(
            destinationPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            BufferSize,
            FileOptions.SequentialScan);
        var buffer = new byte[BufferSize];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = source.Read(buffer, 0, buffer.Length);
            if (read == 0)
                break;
            destination.Write(buffer, 0, read);
        }
    }

    private static string? GetString(Dictionary<string, object>? options, string key) =>
        options is not null && options.TryGetValue(key, out var value) ? Convert.ToString(value) : null;

    private static int? GetInt(Dictionary<string, object>? options, string key) =>
        options is not null && options.TryGetValue(key, out var value) && int.TryParse(Convert.ToString(value), out int parsed)
            ? parsed
            : null;
}
