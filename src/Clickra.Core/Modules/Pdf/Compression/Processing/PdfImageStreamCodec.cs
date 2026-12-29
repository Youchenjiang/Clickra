using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Rendering;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Filters;

namespace Clickra.Core.Modules.Pdf.Compression.Processing;

internal readonly record struct ImageProcessDecision(
    int ObjectNumber,
    int Width,
    int Height,
    string Filter,
    int Channels,
    double? DrawnDpi,
    int DistinctColors,
    string Action,
    long BeforeBytes,
    long AfterBytes,
    double Top16Coverage = 0,
    string Category = "",
    int TargetWidth = 0,
    int TargetHeight = 0,
    string EncodingInfo = "",
    double? FloorPsnrDb = null,
    double? FloorSsim = null,
    bool? FloorPassed = null,
    string? FallbackNote = null);

/// <summary>How one image pass runs: what it reports back and which limits it uses.</summary>
internal sealed record ImageOptimizationRun
{
    public static ImageOptimizationRun Default { get; } = new();

    /// <summary>Receives one entry per image, for diagnostics.</summary>
    public IList<ImageProcessDecision>? Decisions { get; init; }
    public int GraphicsColorThreshold { get; init; } = PdfImageStreamCodec.DefaultGraphicsColorThreshold;
    public bool AllowDownsampleGraphics { get; init; } = true;
    public Action<int, int>? OnProgress { get; init; }
    /// <summary>0 picks the worker count from the available memory.</summary>
    public int MaxDegreeOfParallelism { get; init; }
}

/// <summary>
/// Direct PDF image stream decoder and recompressor (Items G, C, D, E, F).
/// Supports 8-bit Grayscale (1-channel) and RGB (3-channel) images stored as
/// FlateDecode, DCTDecode (JPEG), or uncompressed streams.
/// </summary>
internal static class PdfImageStreamCodec
{
    internal const double DefaultDpiBufferMultiplier = 1.25;
    internal const int DefaultGraphicsColorThreshold = 256;
    internal const double DefaultScreenshotTop16Threshold = 0.70;
    internal const double DefaultJpegRecompressMinSavingsRatio = 0.10;
    internal const double MinImagePsnrDb = 30.0;
    internal const double MinImageSsim = 0.985;
    internal const int MinDownsampledDimension = 128;
    internal const double MaxDownscaleFactor = 4.0;

    private const string KeySubtype = "/Subtype";
    private const string KeyFilter = "/Filter";
    private const string KeyDecodeParms = "/DecodeParms";
    private const string KeyDecompressAlias = "/DP";
    private const string KeyWidth = "/Width";
    private const string KeyHeight = "/Height";
    private const string KeyBitsPerComponent = "/BitsPerComponent";
    private const string KeyColorSpace = "/ColorSpace";
    private const string KeySMask = "/SMask";
    private const string ImageSubtype = "/Image";

    /// <summary>Counts behind the report and the reason shown when nothing got smaller.</summary>
    private sealed class ImageTally
    {
        public int Total { get; set; }
        public int Compressed { get; set; }
        public int Failed { get; set; }
        public int Unsupported { get; set; }
        public int AlreadySmall { get; set; }
    }

    /// <summary>Read-only inputs shared by every image in the pass.</summary>
    private sealed record ImageProcessContext(
        PdfCompressionSettings Settings,
        IBitmapService Bitmaps,
        int GraphicsColorThreshold,
        bool AllowDownsampleGraphics,
        CancellationToken CancellationToken);

    public static PdfCompressionOptimizationReport OptimizeImages(
        PdfDocument document,
        PdfCompressionSettings settings,
        ImageOptimizationRun? run = null,
        CancellationToken cancellationToken = default)
    {
        if (settings.Level == PdfCompressionLevel.HighQuality || settings.TargetDpi <= 0)
            return default;

        run ??= ImageOptimizationRun.Default;
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<PdfObjectID, int> smaskRefCounts = CountSMaskReferences(document);
        var tally = new ImageTally();
        List<ImageWorkItem> workItems = CollectWorkItems(document, smaskRefCounts, run.Decisions, tally, cancellationToken);

        var context = new ImageProcessContext(
            settings, BitmapServiceProvider.Current, run.GraphicsColorThreshold, run.AllowDownsampleGraphics, cancellationToken);
        ImageWorkResult[] results = ProcessWorkItems(workItems, context, run);

        for (int i = 0; i < workItems.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ApplyImageWorkResult(document, workItems[i], results[i], smaskRefCounts, tally);
            run.Decisions?.Add(results[i].Decision);
        }

        return new PdfCompressionOptimizationReport(tally.Compressed, tally.Failed, DetermineNoSavingsReason(tally));
    }

    /// <summary>Picks the images worth processing; the others are counted and reported as skipped right away.</summary>
    private static List<ImageWorkItem> CollectWorkItems(
        PdfDocument document,
        Dictionary<PdfObjectID, int> smaskRefCounts,
        IList<ImageProcessDecision>? decisions,
        ImageTally tally,
        CancellationToken cancellationToken)
    {
        Dictionary<PdfObjectID, PdfDrawnImageAnalyzer.DrawnSize> drawnSizes = PdfDrawnImageAnalyzer.MeasureDrawnSizes(document);
        var workItems = new List<ImageWorkItem>();
        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (obj is not PdfDictionary { Stream.Value: not null } imgDict || imgDict.Elements.GetName(KeySubtype) != ImageSubtype)
                continue;

            PdfObjectID oid = PdfInternals.GetObjectID(imgDict);
            if (smaskRefCounts.ContainsKey(oid))
                continue;

            tally.Total++;
            ImageCandidate candidate = BuildCandidate(imgDict, imgDict.Stream, oid, drawnSizes);
            if (candidate.Item != null)
            {
                workItems.Add(candidate.Item);
                continue;
            }

            if (candidate.IsUnsupported)
                tally.Unsupported++;
            else
                tally.AlreadySmall++;
            decisions?.Add(candidate.Skip);
        }
        return workItems;
    }

    private static ImageWorkResult[] ProcessWorkItems(
        List<ImageWorkItem> workItems, ImageProcessContext context, ImageOptimizationRun run)
    {
        CancellationToken cancellationToken = context.CancellationToken;
        var results = new ImageWorkResult[workItems.Count];
        int effectiveParallel = ResolveImageParallelism(workItems, run.MaxDegreeOfParallelism);
        int completed = 0;

        if (workItems.Count >= 4 && effectiveParallel > 1)
        {
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = effectiveParallel,
                CancellationToken = cancellationToken,
            };
            Parallel.For(0, workItems.Count, parallelOptions, ProcessOne);
        }
        else
        {
            for (int i = 0; i < workItems.Count; i++)
                ProcessOne(i);
        }
        return results;

        void ProcessOne(int i)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results[i] = ProcessImageWorkItem(workItems[i], context);
            int done = Interlocked.Increment(ref completed);
            run.OnProgress?.Invoke(done, workItems.Count);
        }
    }

    private static int ResolveImageParallelism(
        List<ImageWorkItem> workItems,
        int requested,
        long? availableMemoryBytes = null)
    {
        if (requested > 0)
            return requested;
        if (workItems.Count == 0)
            return 1;

        long maxPixels = 1;
        foreach (ImageWorkItem item in workItems)
        {
            long px = (long)item.Width * item.Height;
            if (px > maxPixels)
                maxPixels = px;
        }

        return ResolveImageParallelismForMaxPixels(maxPixels, requested, availableMemoryBytes);
    }

    internal static int ResolveImageParallelismForMaxPixels(
        long maxPixels,
        int requested = 0,
        long? availableMemoryBytes = null)
    {
        if (requested > 0)
            return requested;

        long available = availableMemoryBytes ?? GetAvailablePhysicalMemoryBytes();
        // Budget at most 1/8 of available physical memory across concurrent image workers
        // (~24 bytes per source pixel for input, resized, and encoding buffers), clamped to [1, 4].
        long budgetBytes = Math.Max(0L, available / 8);
        long perWorkerBytes = Math.Max(1L, maxPixels * 24L);
        int byMemory = (int)(budgetBytes / perWorkerBytes);
        int maxCap = Math.Min(4, Math.Max(1, Environment.ProcessorCount));
        return Math.Clamp(byMemory, 1, maxCap);
    }

    private static long GetAvailablePhysicalMemoryBytes()
    {
        GCMemoryInfo info = GC.GetGCMemoryInfo();
        long total = info.TotalAvailableMemoryBytes;
        long load = info.MemoryLoadBytes;
        long available = total > load && load > 0 ? total - load : total;
        return available > 0 ? available : 512 * 1024 * 1024L;
    }

    private static PdfCompressionNoSavingsReason DetermineNoSavingsReason(ImageTally tally)
    {
        if (tally.Compressed > 0)
            return PdfCompressionNoSavingsReason.None;
        if (tally.Total == 0)
            return PdfCompressionNoSavingsReason.MainlyTextOrVectors;
        if (tally.Unsupported > 0 && tally.AlreadySmall == 0)
            return PdfCompressionNoSavingsReason.UnsupportedImageFormats;
        if (tally.AlreadySmall > 0 || tally.Unsupported > 0)
        {
            return tally.AlreadySmall >= tally.Unsupported
                ? PdfCompressionNoSavingsReason.ImagesAlreadySmall
                : PdfCompressionNoSavingsReason.UnsupportedImageFormats;
        }
        return PdfCompressionNoSavingsReason.None;
    }

    private sealed record SMaskWorkInput(
        PdfObjectID ObjectId,
        PdfDictionary Dictionary,
        int Width,
        int Height,
        long BeforeBytes,
        byte[] RawPixels);

    private sealed record ImageWorkItem(
        PdfDictionary Dictionary,
        PdfObjectID ObjectId,
        int Width,
        int Height,
        long BeforeBytes,
        string FilterDesc,
        double EffDpi,
        int Channels,
        bool IsJpeg,
        byte[] PayloadBytes,
        SMaskWorkInput? SMask);

    private readonly record struct EncodedStreamPayload(
        byte[] Bytes,
        int Width,
        int Height,
        int Channels,
        bool IsJpeg,
        int Predictor);

    private enum WorkOutcomeKind
    {
        Compressed,
        AlreadySmall,
        Unsupported,
        Failed,
    }

    private sealed record ImageWorkResult(
        WorkOutcomeKind Outcome,
        ImageProcessDecision Decision,
        EncodedStreamPayload? MainStream = null,
        EncodedStreamPayload? SMaskStream = null);

    /// <summary>One image looked at before processing: either work to do, or the reason it is skipped.</summary>
    private readonly record struct ImageCandidate(ImageWorkItem? Item, ImageProcessDecision Skip, bool IsUnsupported);

    private static ImageCandidate BuildCandidate(
        PdfDictionary imgDict,
        PdfDictionary.PdfStream stream,
        PdfObjectID oid,
        Dictionary<PdfObjectID, PdfDrawnImageAnalyzer.DrawnSize> drawnSizes)
    {
        int w = imgDict.Elements.GetInteger(KeyWidth);
        int h = imgDict.Elements.GetInteger(KeyHeight);
        long beforeBytes = stream.Value.Length;
        string filterDesc = DescribeSingleFilter(imgDict.Elements[KeyFilter]) ?? "(none)";

        if (w <= 0 || h <= 0)
            return Skip("invalid_dimensions", isUnsupported: true);

        if (!drawnSizes.TryGetValue(oid, out PdfDrawnImageAnalyzer.DrawnSize drawn) || drawn.WidthPt <= 0 || drawn.HeightPt <= 0)
            return Skip("no_drawn_size", isUnsupported: false);

        double effDpi = Math.Max((w / drawn.WidthPt) * 72.0, (h / drawn.HeightPt) * 72.0);
        if (double.IsNaN(effDpi) || double.IsInfinity(effDpi))
            return Skip("invalid_dpi", isUnsupported: true, effDpi);

        PayloadReadResult read = ReadImagePayload(imgDict, stream, w, h);
        if (read.SkipReason != null)
            return Skip(read.SkipReason, isUnsupported: true, effDpi, read.Channels);

        var item = new ImageWorkItem(
            imgDict, oid, w, h, beforeBytes, filterDesc, effDpi, read.Channels, read.IsJpeg, read.Payload, TryReadSMaskInput(imgDict));
        return new ImageCandidate(item, default, IsUnsupported: false);

        ImageCandidate Skip(string reason, bool isUnsupported, double? dpi = null, int channels = 0) =>
            new(null,
                new(oid.ObjectNumber, w, h, filterDesc, channels, dpi, 0, $"skipped:{reason}", beforeBytes, beforeBytes),
                isUnsupported);
    }

    private static SMaskWorkInput? TryReadSMaskInput(PdfDictionary imgDict)
    {
        if (imgDict.Elements[KeySMask] is not PdfReference smRef || smRef.Value is not PdfDictionary smDict)
            return null;
        if (smDict.Stream?.Value == null || smDict.Elements.GetName(KeySubtype) != ImageSubtype)
            return null;
        if (smDict.Elements.GetInteger(KeyBitsPerComponent) != 8)
            return null;

        string? smFilter = DescribeSingleFilter(smDict.Elements[KeyFilter]);
        if (smFilter is not (null or "/FlateDecode" or "/Fl"))
            return null;

        int smW = smDict.Elements.GetInteger(KeyWidth);
        int smH = smDict.Elements.GetInteger(KeyHeight);
        if (smW <= 0 || smH <= 0)
            return null;

        byte[]? rawMask = DecodeOrNull(smDict.Stream);
        return rawMask != null && rawMask.Length == smW * smH
            ? new SMaskWorkInput(smRef.ObjectID, smDict, smW, smH, smDict.Stream.Value.Length, rawMask)
            : null;
    }

    private static ImageWorkResult ProcessImageWorkItem(ImageWorkItem item, ImageProcessContext context)
    {
        try
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            using var source = new SourceBitmap(item.IsJpeg
                ? context.Bitmaps.LoadFromBytes(item.PayloadBytes)
                : context.Bitmaps.LoadFromRawPixels(item.Width, item.Height, item.Channels, item.PayloadBytes));
            context.CancellationToken.ThrowIfCancellationRequested();
            return RecompressImage(item, source, context);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (PlatformNotSupportedException)
        {
            return new ImageWorkResult(
                WorkOutcomeKind.Unsupported,
                Unprocessed(item, "skipped:unsupported_grayscale_jpeg_platform"));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Warning] Failed to process image #{item.ObjectId.ObjectNumber}: {ex.Message}");
            return new ImageWorkResult(WorkOutcomeKind.Failed, Unprocessed(item, $"failed:{ex.Message}"));
        }
    }

    /// <summary>The decoded original, which can be let go before the resized copy is encoded.</summary>
    private sealed class SourceBitmap(IBitmapImage image) : IDisposable
    {
        public IBitmapImage? Image { get; private set; } = image;

        public void Dispose()
        {
            Image?.Dispose();
            Image = null;
        }
    }

    /// <summary>What the pixels look like: flat graphics stay lossless, photos may become JPEG.</summary>
    private readonly record struct ImageClassification(BitmapColorProfile Profile, bool IsGraphics)
    {
        public string Category => IsGraphics ? "graphics" : "photo";
    }

    private static ImageClassification ClassifyImage(ImageWorkItem item, IBitmapImage image, ImageProcessContext context)
    {
        int threshold = item.Channels == 1 ? Math.Min(context.GraphicsColorThreshold, 32) : context.GraphicsColorThreshold;
        BitmapColorProfile profile = context.Bitmaps.AnalyzeColorProfile(image, threshold + 1);
        bool isGraphics = profile.DistinctColors <= threshold || profile.Top16Coverage >= DefaultScreenshotTop16Threshold;
        return new ImageClassification(profile, isGraphics);
    }

    private static ImageWorkResult RecompressImage(ImageWorkItem item, SourceBitmap source, ImageProcessContext context)
    {
        ImageClassification kind = ClassifyImage(item, source.Image!, context);
        bool shouldDownsample = item.EffDpi > context.Settings.TargetDpi * DefaultDpiBufferMultiplier;
        if (shouldDownsample && (!kind.IsGraphics || context.AllowDownsampleGraphics)
            && TryDownsampleWorkItem(item, source, kind, context) is { } downsampled)
        {
            return downsampled;
        }

        if (source.Image != null && item.IsJpeg && !kind.IsGraphics)
            return RecompressJpegWorkItem(item, source.Image, kind, context);

        return new ImageWorkResult(
            WorkOutcomeKind.AlreadySmall,
            Classified(item, kind, kind.IsGraphics ? "kept:graphics_lossless" : "skipped:within_target_dpi") with
            {
                EncodingInfo = item.FilterDesc
            });
    }

    /// <summary>Decision for an image whose pixels were never judged.</summary>
    private static ImageProcessDecision Unprocessed(ImageWorkItem item, string action) =>
        new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
            0, action, item.BeforeBytes, item.BeforeBytes);

    /// <summary>Decision for a judged image that keeps its size and bytes unless the caller says otherwise.</summary>
    private static ImageProcessDecision Classified(ImageWorkItem item, ImageClassification kind, string action) =>
        Unprocessed(item, action) with
        {
            DistinctColors = kind.Profile.DistinctColors,
            Top16Coverage = kind.Profile.Top16Coverage,
            Category = kind.Category,
            TargetWidth = item.Width,
            TargetHeight = item.Height
        };

    private static ImageProcessDecision WithTrace(ImageProcessDecision decision, QualityFloorTrace trace) =>
        decision with
        {
            FloorPsnrDb = trace.PsnrDb,
            FloorSsim = trace.Ssim,
            FloorPassed = trace.Passed,
            FallbackNote = trace.FallbackNote
        };

    private static (int TargetWidth, int TargetHeight) ComputeDownsampleTarget(int w, int h, double effDpi, double targetDpi)
    {
        double minScaleByFactor = 1.0 / MaxDownscaleFactor;
        int minSide = Math.Min(w, h);
        double minScaleByDim = minSide > MinDownsampledDimension ? (double)MinDownsampledDimension / minSide : 1.0;
        double scale = Math.Max(targetDpi / effDpi, Math.Max(minScaleByFactor, minScaleByDim));
        int targetW = Math.Max(1, (int)Math.Round(w * scale));
        int targetH = Math.Max(1, (int)Math.Round(h * scale));
        return (targetW, targetH);
    }

    private static ImageWorkResult? TryDownsampleWorkItem(
        ImageWorkItem item, SourceBitmap source, ImageClassification kind, ImageProcessContext context)
    {
        var (targetW, targetH) = ComputeDownsampleTarget(item.Width, item.Height, item.EffDpi, context.Settings.TargetDpi);
        if (targetW >= item.Width || targetH >= item.Height || source.Image == null)
            return null;

        CancellationToken cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        byte[] srcPixels = context.Bitmaps.EncodeRawPixels(source.Image, item.Channels);
        if (!item.IsJpeg || kind.IsGraphics)
        {
            // Release full-resolution native bitmap immediately before resizing and encoding.
            source.Dispose();
        }

        byte[] dstPixels = ManagedPixelResizer.ResizeArea(srcPixels, item.Width, item.Height, targetW, targetH, item.Channels, cancellationToken);
        using IBitmapImage resized = context.Bitmaps.LoadFromRawPixels(targetW, targetH, item.Channels, dstPixels);

        var target = new EncodeTarget(targetW, targetH, item.Channels, UseJpeg: !kind.IsGraphics, MinSavingsRatio: 0.0, item.BeforeBytes);
        var (encodedOk, mainPayload, trace) = TryEncodeRecompressed(resized, target, context);
        if (encodedOk)
        {
            EncodedStreamPayload? smaskPayload = item.SMask != null ? TryResizeSMask(item.SMask, targetW, targetH, cancellationToken) : null;
            string action = kind.IsGraphics ? $"downsampled_lossless:{targetW}x{targetH}" : $"downsampled_jpeg:{targetW}x{targetH}";
            ImageProcessDecision decision = WithTrace(Classified(item, kind, action), trace) with
            {
                AfterBytes = mainPayload.Bytes.Length,
                TargetWidth = targetW,
                TargetHeight = targetH,
                EncodingInfo = kind.IsGraphics ? "FlateDecode" : $"DCTDecode(q={trace.AppliedQuality})"
            };
            return new ImageWorkResult(WorkOutcomeKind.Compressed, decision, mainPayload, smaskPayload);
        }

        if (kind.IsGraphics || trace.FallbackNote != "aborted_quality_floor")
            return null;

        return new ImageWorkResult(
            WorkOutcomeKind.AlreadySmall,
            WithTrace(Classified(item, kind, "skipped:quality_floor_failed"), trace) with
            {
                TargetWidth = targetW,
                TargetHeight = targetH,
                EncodingInfo = $"DCTDecode(q={context.Settings.JpegQuality})"
            });
    }

    private static ImageWorkResult RecompressJpegWorkItem(
        ImageWorkItem item, IBitmapImage image, ImageClassification kind, ImageProcessContext context)
    {
        var target = new EncodeTarget(
            item.Width, item.Height, item.Channels, UseJpeg: true, DefaultJpegRecompressMinSavingsRatio, item.BeforeBytes);
        var (encodedOk, mainPayload, trace) = TryEncodeRecompressed(image, target, context);
        ImageProcessDecision decision = WithTrace(
            Classified(item, kind, encodedOk ? "recompressed_jpeg" : "skipped:jpeg_savings_below_threshold"), trace) with
        {
            EncodingInfo = $"DCTDecode(q={trace.AppliedQuality})"
        };

        return encodedOk
            ? new ImageWorkResult(
                WorkOutcomeKind.Compressed, decision with { AfterBytes = mainPayload.Bytes.Length }, mainPayload)
            : new ImageWorkResult(WorkOutcomeKind.AlreadySmall, decision);
    }

    private static EncodedStreamPayload? TryResizeSMask(SMaskWorkInput smask, int targetW, int targetH, CancellationToken cancellationToken)
    {
        byte[] resizedRaw = ManagedPixelResizer.ResizeArea(smask.RawPixels, smask.Width, smask.Height, targetW, targetH, channels: 1, cancellationToken);
        var flate = new FlateDecode();
        byte[] encodedMask = PdfLosslessStreamOptimizer.EncodeBestFlateWithOptionalPredictor(
            resizedRaw, targetW, targetH, 1, flate, out int predictor, cancellationToken);

        if (encodedMask.Length >= smask.BeforeBytes)
            return null;

        return new EncodedStreamPayload(encodedMask, targetW, targetH, 1, IsJpeg: false, predictor);
    }

    private static void ApplyImageWorkResult(
        PdfDocument document,
        ImageWorkItem item,
        ImageWorkResult result,
        Dictionary<PdfObjectID, int> smaskRefCounts,
        ImageTally tally)
    {
        switch (result.Outcome)
        {
            case WorkOutcomeKind.Compressed when result.MainStream.HasValue:
                ApplyEncodedStream(document, item.Dictionary, result.MainStream.Value);
                if (result.SMaskStream.HasValue && item.SMask != null)
                    ApplySMaskPayload(document, item.Dictionary, item.SMask, result.SMaskStream.Value, smaskRefCounts);
                tally.Compressed++;
                break;
            case WorkOutcomeKind.Unsupported:
                tally.Unsupported++;
                break;
            case WorkOutcomeKind.Failed:
                tally.Failed++;
                break;
            default:
                tally.AlreadySmall++;
                break;
        }
    }

    private static void ApplyEncodedStream(PdfDocument document, PdfDictionary dict, EncodedStreamPayload payload)
    {
        dict.Stream.Value = payload.Bytes;
        dict.Elements.SetInteger(KeyWidth, payload.Width);
        dict.Elements.SetInteger(KeyHeight, payload.Height);
        dict.Elements.Remove(KeyDecompressAlias);

        if (payload.IsJpeg)
        {
            dict.Elements.SetName(KeyFilter, "/DCTDecode");
            dict.Elements.Remove(KeyDecodeParms);
            return;
        }

        dict.Elements.SetName(KeyFilter, "/FlateDecode");
        dict.Elements.SetInteger(KeyBitsPerComponent, 8);
        if (payload.Predictor > 0)
        {
            var decodeParms = new PdfDictionary(document);
            decodeParms.Elements.SetInteger("/Predictor", payload.Predictor);
            decodeParms.Elements.SetInteger("/Colors", payload.Channels);
            decodeParms.Elements.SetInteger(KeyBitsPerComponent, 8);
            decodeParms.Elements.SetInteger("/Columns", payload.Width);
            dict.Elements[KeyDecodeParms] = decodeParms;
        }
        else
        {
            dict.Elements.Remove(KeyDecodeParms);
        }
    }

    private static void ApplySMaskPayload(
        PdfDocument document,
        PdfDictionary imgDict,
        SMaskWorkInput smask,
        EncodedStreamPayload payload,
        Dictionary<PdfObjectID, int> smaskRefCounts)
    {
        PdfDictionary targetDict = smask.Dictionary;
        if (smaskRefCounts.TryGetValue(smask.ObjectId, out int refs) && refs > 1)
        {
            targetDict = new PdfDictionary(document);
            targetDict.Elements.SetName("/Type", "/XObject");
            targetDict.Elements.SetName(KeySubtype, ImageSubtype);
            targetDict.Elements.SetName(KeyColorSpace, "/DeviceGray");
            targetDict.Elements.SetInteger(KeyBitsPerComponent, 8);
            targetDict.CreateStream(payload.Bytes);
            document.Internals.AddObject(targetDict);
            imgDict.Elements.SetReference(KeySMask, targetDict);
            smaskRefCounts[smask.ObjectId] = refs - 1;
        }

        targetDict.Elements.SetName(KeyColorSpace, "/DeviceGray");
        ApplyEncodedStream(document, targetDict, payload);
    }

    private readonly record struct QualityFloorTrace(
        int AppliedQuality,
        double PsnrDb,
        double Ssim,
        bool Passed,
        string FallbackNote);

    /// <summary>Size, format and minimum saving one encoded image has to meet.</summary>
    private readonly record struct EncodeTarget(
        int Width, int Height, int Channels, bool UseJpeg, double MinSavingsRatio, long OriginalLength)
    {
        public bool SavesEnough(int encodedLength) =>
            encodedLength < OriginalLength
            && (MinSavingsRatio <= 0 || (OriginalLength - encodedLength) >= OriginalLength * MinSavingsRatio);
    }

    private static (bool Success, EncodedStreamPayload Payload, QualityFloorTrace Trace) TryEncodeRecompressed(
        IBitmapImage image, EncodeTarget target, ImageProcessContext context)
    {
        QualityFloorTrace trace = default;
        CancellationToken cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        if (target.UseJpeg)
        {
            (byte[] jpgBytes, trace) = EncodeJpegWithQualityFloor(
                context.Bitmaps, image, target.Channels, context.Settings.JpegQuality, cancellationToken);
            if (jpgBytes.Length > 0 && target.SavesEnough(jpgBytes.Length))
            {
                return (true, new EncodedStreamPayload(jpgBytes, target.Width, target.Height, target.Channels, IsJpeg: true, Predictor: 0), trace);
            }
            if (target.MinSavingsRatio > 0)
                return (false, default, trace);
        }

        cancellationToken.ThrowIfCancellationRequested();
        byte[] raw = context.Bitmaps.EncodeRawPixels(image, target.Channels);
        var flate = new FlateDecode();
        byte[] encoded = PdfLosslessStreamOptimizer.EncodeBestFlateWithOptionalPredictor(
            raw, target.Width, target.Height, target.Channels, flate, out int predictor, cancellationToken);
        if (!target.SavesEnough(encoded.Length))
            return (false, default, trace);

        return (true, new EncodedStreamPayload(encoded, target.Width, target.Height, target.Channels, IsJpeg: false, predictor), trace);
    }

    private static (byte[] Bytes, QualityFloorTrace Trace) EncodeJpegWithQualityFloor(
        IBitmapService bitmapService,
        IBitmapImage image,
        int channels,
        int jpegQuality,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        byte[] refPixels = bitmapService.EncodeRawPixels(image, channels);
        byte[] jpgBytes = bitmapService.EncodeJpeg(image, channels, jpegQuality);
        cancellationToken.ThrowIfCancellationRequested();
        if (MeetsQualityFloor(bitmapService, jpgBytes, refPixels, channels, out double psnr, out double ssim, cancellationToken))
        {
            return (jpgBytes, new QualityFloorTrace(jpegQuality, psnr, ssim, true, "none"));
        }

        int fallbackQuality = Math.Max(jpegQuality, 92);
        if (fallbackQuality > jpegQuality)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] conservative = bitmapService.EncodeJpeg(image, channels, fallbackQuality);
            cancellationToken.ThrowIfCancellationRequested();
            if (MeetsQualityFloor(bitmapService, conservative, refPixels, channels, out double fbPsnr, out double fbSsim, cancellationToken))
            {
                return (conservative, new QualityFloorTrace(fallbackQuality, fbPsnr, fbSsim, true, $"fallback_q{fallbackQuality}(initial_q{jpegQuality}:{psnr:F2}dB/{ssim:F4})"));
            }
            return (Array.Empty<byte>(), new QualityFloorTrace(fallbackQuality, fbPsnr, fbSsim, false, "aborted_quality_floor"));
        }
        return (Array.Empty<byte>(), new QualityFloorTrace(jpegQuality, psnr, ssim, false, "aborted_quality_floor"));
    }

    private static bool MeetsQualityFloor(
        IBitmapService bitmapService,
        byte[] jpgBytes,
        byte[] refPixels,
        int channels,
        out double psnr,
        out double ssim,
        CancellationToken cancellationToken = default)
    {
        psnr = 0;
        ssim = 0;
        cancellationToken.ThrowIfCancellationRequested();
        using IBitmapImage decoded = bitmapService.LoadFromBytes(jpgBytes);
        byte[] testPixels = bitmapService.EncodeRawPixels(decoded, channels);
        if (testPixels.Length != refPixels.Length || refPixels.Length == 0)
            return false;

        long sumSq = 0, sumX = 0, sumY = 0, sumX2 = 0, sumY2 = 0, sumXY = 0;
        for (int i = 0; i < refPixels.Length; i++)
        {
            if ((i & 65535) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            long x = refPixels[i];
            long y = testPixels[i];
            long d = x - y;
            sumSq += d * d;
            sumX += x; sumY += y;
            sumX2 += x * x; sumY2 += y * y; sumXY += x * y;
        }

        double mse = (double)sumSq / refPixels.Length;
        psnr = mse > 0 ? 10.0 * Math.Log10((255.0 * 255.0) / mse) : double.PositiveInfinity;
        double n = refPixels.Length;
        double muX = sumX / n, muY = sumY / n;
        double varX = Math.Max(0, sumX2 / n - muX * muX);
        double varY = Math.Max(0, sumY2 / n - muY * muY);
        double covXY = sumXY / n - muX * muY;
        const double c1 = 6.5025;
        const double c2 = 58.5225;
        double den = (muX * muX + muY * muY + c1) * (varX + varY + c2);
        ssim = den > 0 ? ((2 * muX * muY + c1) * (2 * covXY + c2)) / den : 1.0;
        return psnr >= MinImagePsnrDb && ssim >= MinImageSsim;
    }

    /// <summary>Pixels or JPEG bytes that can be recompressed, or why this image cannot be.</summary>
    private readonly record struct PayloadReadResult(byte[] Payload, int Channels, bool IsJpeg, string? SkipReason)
    {
        public static PayloadReadResult Skipped(string reason, int channels = 0) =>
            new(Array.Empty<byte>(), channels, IsJpeg: false, reason);
    }

    private static PayloadReadResult ReadImagePayload(PdfDictionary imgDict, PdfDictionary.PdfStream stream, int w, int h)
    {
        if (imgDict.Elements.GetBoolean("/ImageMask") || imgDict.Elements.ContainsKey("/Mask"))
            return PayloadReadResult.Skipped("image_or_color_key_mask");

        int bpc = imgDict.Elements.GetInteger(KeyBitsPerComponent);
        if (bpc != 8)
            return PayloadReadResult.Skipped($"unsupported_bpc:{bpc}");

        int channels = ResolveSupportedColorChannels(imgDict.Elements[KeyColorSpace]);
        if (channels == 0)
            return PayloadReadResult.Skipped("unsupported_colorspace");

        if (!IsStandardDecodeArray(imgDict.Elements["/Decode"], channels))
            return PayloadReadResult.Skipped("unsupported_decode_array", channels);

        string? filter = DescribeSingleFilter(imgDict.Elements[KeyFilter]);
        return filter switch
        {
            "/DCTDecode" or "/DCT" => ReadJpegPayload(stream, channels),
            null or "/FlateDecode" or "/Fl" => ReadRawPayload(stream, w, h, channels),
            _ => PayloadReadResult.Skipped($"unsupported_filter:{filter}", channels)
        };
    }

    private static PayloadReadResult ReadJpegPayload(PdfDictionary.PdfStream stream, int channels) =>
        IsSupportedJpegStream(stream.Value, channels)
            ? new PayloadReadResult(stream.Value, channels, IsJpeg: true, SkipReason: null)
            : PayloadReadResult.Skipped("unsupported_jpeg_transform_or_channels", channels);

    private static PayloadReadResult ReadRawPayload(PdfDictionary.PdfStream stream, int w, int h, int channels)
    {
        byte[]? raw = DecodeOrNull(stream);
        if (raw == null)
            return PayloadReadResult.Skipped("flate_decode_failed", channels);

        return raw.Length == checked(w * h * channels)
            ? new PayloadReadResult(raw, channels, IsJpeg: false, SkipReason: null)
            : PayloadReadResult.Skipped("unexpected_raw_pixel_length", channels);
    }

    /// <summary>The decoded bytes, or null when the stream is damaged, so the image is left as it is.</summary>
    private static byte[]? DecodeOrNull(PdfDictionary.PdfStream stream)
    {
        try
        {
            return stream.UnfilteredValue;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>1 for gray, 3 for RGB, 0 for a color space that is not recompressed.</summary>
    private static int ResolveSupportedColorChannels(PdfItem? colorSpace)
    {
        int channels = PdfLosslessStreamOptimizer.ResolveColorChannelCount(colorSpace, indexedChannels: 0);
        return channels is 1 or 3 ? channels : 0;
    }

    private static bool IsStandardDecodeArray(PdfItem? decodeItem, int channels)
    {
        if (decodeItem == null)
            return true;
        if (decodeItem is not PdfArray arr || arr.Elements.Count != channels * 2)
            return false;
        for (int i = 0; i < channels; i++)
        {
            double lo = GetReal(arr.Elements[i * 2], -1);
            double hi = GetReal(arr.Elements[i * 2 + 1], -1);
            if (Math.Abs(lo) > 1e-6 || Math.Abs(hi - 1.0) > 1e-6)
                return false;
        }
        return true;
    }

    private static double GetReal(PdfItem? item, double fallback) => item switch
    {
        PdfReal r => r.Value,
        PdfInteger i => i.Value,
        _ => fallback,
    };

    internal static bool IsSupportedJpegStream(byte[] data, int expectedChannels)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
            return false;

        ParseJpegMarkers(data, out int? sofComponents, out int? adobeTransform);
        if (sofComponents != expectedChannels)
            return false;
        if (!adobeTransform.HasValue)
            return true;

        return (expectedChannels != 3 || adobeTransform.Value == 1)
            && (expectedChannels != 1 || adobeTransform.Value == 0);
    }

    private static void ParseJpegMarkers(byte[] data, out int? sofComponents, out int? adobeTransform)
    {
        sofComponents = null;
        adobeTransform = null;
        int i = 2;
        while (TryFindNextMarker(data, ref i, out byte marker))
        {
            if (marker == 0xD9 || marker == 0xDA) // EOI or SOS
                break;
            if (IsStandaloneJpegMarker(marker))
                continue;
            if (!TryReadSegmentLength(data, i, out int segLen))
                break;

            if (marker is 0xC0 or 0xC1 or 0xC2 && segLen >= 8)
                sofComponents = data[i + 7];
            else if (IsAdobeApp14Marker(data, marker, i, segLen))
                adobeTransform = data[i + 13];

            i += segLen;
        }
    }

    /// <summary>Moves past the next marker; stray and fill bytes in front of it are ignored.</summary>
    private static bool TryFindNextMarker(byte[] data, ref int i, out byte marker)
    {
        marker = 0;
        while (i < data.Length - 1 && data[i] != 0xFF)
            i++;
        if (i >= data.Length - 1)
            return false;

        while (i < data.Length && data[i] == 0xFF)
            i++;
        if (i >= data.Length)
            return false;

        marker = data[i++];
        return true;
    }

    private static bool TryReadSegmentLength(byte[] data, int i, out int segLen)
    {
        segLen = i + 1 < data.Length ? (data[i] << 8) | data[i + 1] : 0;
        return segLen >= 2 && i + segLen <= data.Length;
    }

    private static bool IsStandaloneJpegMarker(byte marker)
        => marker == 0x00 || marker == 0xD8 || (marker >= 0xD0 && marker <= 0xD7);

    private static bool IsAdobeApp14Marker(byte[] data, byte marker, int offset, int segLen)
        => marker == 0xEE && segLen >= 14
           && data[offset + 2] == 'A' && data[offset + 3] == 'd' && data[offset + 4] == 'o'
           && data[offset + 5] == 'b' && data[offset + 6] == 'e';

    private static string? DescribeSingleFilter(PdfItem? item)
    {
        if (item == null) return null;
        if (item is PdfName n) return n.Value;
        if (item is PdfArray arr && arr.Elements.Count == 1 && arr.Elements[0] is PdfName single)
            return single.Value;
        return "__multiple_or_invalid__";
    }

    private static Dictionary<PdfObjectID, int> CountSMaskReferences(PdfDocument document)
    {
        var counts = new Dictionary<PdfObjectID, int>();
        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            if (obj is PdfDictionary dict && dict.Elements.GetName(KeySubtype) == ImageSubtype
                && dict.Elements[KeySMask] is PdfReference smRef)
            {
                counts[smRef.ObjectID] = counts.TryGetValue(smRef.ObjectID, out int c) ? c + 1 : 1;
            }
        }
        return counts;
    }
}
