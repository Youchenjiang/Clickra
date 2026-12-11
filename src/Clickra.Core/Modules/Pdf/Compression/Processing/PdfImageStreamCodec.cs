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

    public static PdfCompressionOptimizationReport OptimizeImages(
        PdfDocument document,
        PdfCompressionSettings settings,
        IList<ImageProcessDecision>? decisions = null,
        int graphicsColorThreshold = DefaultGraphicsColorThreshold,
        bool allowDownsampleGraphics = true,
        Action<int, int>? onProgress = null,
        CancellationToken cancellationToken = default,
        int maxDegreeOfParallelism = 0)
    {
        if (settings.Level == PdfCompressionLevel.HighQuality || settings.TargetDpi <= 0)
            return default;

        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<PdfObjectID, PdfDrawnImageAnalyzer.DrawnSize> drawnSizes = PdfDrawnImageAnalyzer.MeasureDrawnSizes(document);
        Dictionary<PdfObjectID, int> smaskRefCounts = CountSMaskReferences(document);
        HashSet<PdfObjectID> smaskIds = CollectSMaskObjectIds(document);

        var workItems = new List<ImageWorkItem>();
        int totalImages = 0;
        int unsupportedSkipped = 0;
        int alreadySmallSkipped = 0;

        foreach (PdfObject obj in document.Internals.GetAllObjects().ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (obj is not PdfDictionary imgDict || imgDict.Elements.GetName(KeySubtype) != "/Image" || imgDict.Stream?.Value == null)
                continue;

            PdfObjectID oid = PdfInternals.GetObjectID(imgDict);
            if (smaskIds.Contains(oid))
                continue;

            totalImages++;
            if (TryBuildWorkItem(document, imgDict, oid, drawnSizes, out ImageWorkItem? item, out ImageProcessDecision? immediateSkip, out bool isUnsupported))
            {
                workItems.Add(item!);
            }
            else if (immediateSkip.HasValue)
            {
                if (isUnsupported)
                    unsupportedSkipped++;
                else
                    alreadySmallSkipped++;
                decisions?.Add(immediateSkip.Value);
            }
        }

        IBitmapService bitmapService = BitmapServiceProvider.Current;
        var results = new ImageWorkResult[workItems.Count];
        int effectiveParallel = ResolveImageParallelism(workItems, maxDegreeOfParallelism);
        int completed = 0;

        if (workItems.Count >= 4 && effectiveParallel > 1)
        {
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = effectiveParallel,
                CancellationToken = cancellationToken,
            };
            Parallel.For(0, workItems.Count, parallelOptions, i =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                results[i] = ProcessImageWorkItem(
                    workItems[i], settings, bitmapService, graphicsColorThreshold, allowDownsampleGraphics, cancellationToken);
                int done = Interlocked.Increment(ref completed);
                onProgress?.Invoke(done, workItems.Count);
                TrimManagedHeapIfLargeImage(workItems[i]);
            });
        }
        else
        {
            for (int i = 0; i < workItems.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results[i] = ProcessImageWorkItem(
                    workItems[i], settings, bitmapService, graphicsColorThreshold, allowDownsampleGraphics, cancellationToken);
                onProgress?.Invoke(i + 1, workItems.Count);
                TrimManagedHeapIfLargeImage(workItems[i]);
            }
        }

        int compressed = 0;
        int failed = 0;
        for (int i = 0; i < workItems.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ApplyImageWorkResult(
                document, workItems[i], results[i], smaskRefCounts, decisions,
                ref compressed, ref failed, ref unsupportedSkipped, ref alreadySmallSkipped);
        }

        PdfCompressionNoSavingsReason noSavingsReason = DetermineNoSavingsReason(
            compressed, totalImages, unsupportedSkipped, alreadySmallSkipped);

        return new PdfCompressionOptimizationReport(compressed, failed, noSavingsReason);
    }

    private static void TrimManagedHeapIfLargeImage(ImageWorkItem item)
    {
        if ((long)item.Width * item.Height >= 4 * 1000 * 1000L
            && GC.GetTotalMemory(forceFullCollection: false) > 256 * 1024 * 1024L)
        {
            System.Runtime.GCSettings.LargeObjectHeapCompactionMode =
                System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
            // Compact LOH after large (>= 4 MP) image buffers to prevent unbounded Gen2/LOH growth (~1.2 GB -> <500 MB).
            // skipcq: CS-P1001
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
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

    private static HashSet<PdfObjectID> CollectSMaskObjectIds(PdfDocument document)
    {
        var smaskIds = new HashSet<PdfObjectID>();
        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            if (obj is PdfDictionary d
                && d.Elements.GetName(KeySubtype) == "/Image"
                && d.Elements[KeySMask] is PdfReference smRef)
            {
                smaskIds.Add(smRef.ObjectID);
            }
        }
        return smaskIds;
    }

    private static PdfCompressionNoSavingsReason DetermineNoSavingsReason(
        int compressed,
        int totalImages,
        int unsupportedSkipped,
        int alreadySmallSkipped)
    {
        if (compressed > 0)
            return PdfCompressionNoSavingsReason.None;
        if (totalImages == 0)
            return PdfCompressionNoSavingsReason.MainlyTextOrVectors;
        if (unsupportedSkipped > 0 && alreadySmallSkipped == 0)
            return PdfCompressionNoSavingsReason.UnsupportedImageFormats;
        if (alreadySmallSkipped > 0 || unsupportedSkipped > 0)
        {
            return alreadySmallSkipped >= unsupportedSkipped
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

    private static bool TryBuildWorkItem(
        PdfDocument document,
        PdfDictionary imgDict,
        PdfObjectID oid,
        Dictionary<PdfObjectID, PdfDrawnImageAnalyzer.DrawnSize> drawnSizes,
        out ImageWorkItem? item,
        out ImageProcessDecision? immediateSkip,
        out bool isUnsupported)
    {
        item = null;
        immediateSkip = null;
        isUnsupported = false;

        int w = imgDict.Elements.GetInteger(KeyWidth);
        int h = imgDict.Elements.GetInteger(KeyHeight);
        long beforeBytes = imgDict.Stream!.Value.Length;
        string filterDesc = DescribeSingleFilter(imgDict.Elements[KeyFilter]) ?? "(none)";

        if (w <= 0 || h <= 0)
        {
            isUnsupported = true;
            immediateSkip = new(oid.ObjectNumber, w, h, filterDesc, 0, null, 0, "skipped:invalid_dimensions", beforeBytes, beforeBytes);
            return false;
        }

        if (!drawnSizes.TryGetValue(oid, out PdfDrawnImageAnalyzer.DrawnSize drawn) || drawn.WidthPt <= 0 || drawn.HeightPt <= 0)
        {
            immediateSkip = new(oid.ObjectNumber, w, h, filterDesc, 0, null, 0, "skipped:no_drawn_size", beforeBytes, beforeBytes);
            return false;
        }

        double effDpi = Math.Max((w / drawn.WidthPt) * 72.0, (h / drawn.HeightPt) * 72.0);
        if (double.IsNaN(effDpi) || double.IsInfinity(effDpi))
        {
            isUnsupported = true;
            immediateSkip = new(oid.ObjectNumber, w, h, filterDesc, 0, effDpi, 0, "skipped:invalid_dpi", beforeBytes, beforeBytes);
            return false;
        }

        if (!TryExtractImagePayload(document, imgDict, w, h, out int channels, out bool isJpeg, out byte[] payload, out string skipReason))
        {
            isUnsupported = true;
            immediateSkip = new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, 0, $"skipped:{skipReason}", beforeBytes, beforeBytes);
            return false;
        }

        SMaskWorkInput? smask = TryReadSMaskInput(imgDict);
        item = new ImageWorkItem(imgDict, oid, w, h, beforeBytes, filterDesc, effDpi, channels, isJpeg, payload, smask);
        return true;
    }

    private static SMaskWorkInput? TryReadSMaskInput(PdfDictionary imgDict)
    {
        if (imgDict.Elements[KeySMask] is not PdfReference smRef || smRef.Value is not PdfDictionary smDict)
            return null;
        if (smDict.Stream?.Value == null || smDict.Elements.GetName(KeySubtype) != "/Image")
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

        byte[] rawMask = Array.Empty<byte>();
        try
        {
            rawMask = smDict.Stream.UnfilteredValue;
        }
        catch
        {
            return null;
        }

        return rawMask.Length == smW * smH
            ? new SMaskWorkInput(smRef.ObjectID, smDict, smW, smH, smDict.Stream.Value.Length, rawMask)
            : null;
    }

    private static ImageWorkResult ProcessImageWorkItem(
        ImageWorkItem item,
        PdfCompressionSettings settings,
        IBitmapService bitmapService,
        int graphicsColorThreshold,
        bool allowDownsampleGraphics,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            IBitmapImage? bmp = item.IsJpeg
                ? bitmapService.LoadFromBytes(item.PayloadBytes)
                : bitmapService.LoadFromRawPixels(item.Width, item.Height, item.Channels, item.PayloadBytes);

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                int effectiveColorThreshold = item.Channels == 1 ? Math.Min(graphicsColorThreshold, 32) : graphicsColorThreshold;
                BitmapColorProfile profile = bitmapService.AnalyzeColorProfile(bmp, effectiveColorThreshold + 1);
                bool isGraphics = profile.DistinctColors <= effectiveColorThreshold || profile.Top16Coverage >= DefaultScreenshotTop16Threshold;
                string category = isGraphics ? "graphics" : "photo";
                bool shouldDownsample = item.EffDpi > settings.TargetDpi * DefaultDpiBufferMultiplier;

                if (shouldDownsample && (!isGraphics || allowDownsampleGraphics))
                {
                    var (dsResult, disposedBmp) = TryDownsampleWorkItem(
                        item, bmp, profile, isGraphics, category, settings, bitmapService, cancellationToken);
                    if (disposedBmp)
                        bmp = null;
                    if (dsResult != null)
                        return dsResult;
                }

                if (bmp != null && item.IsJpeg && !isGraphics)
                    return RecompressJpegWorkItem(item, bmp, profile, category, settings, bitmapService, cancellationToken);

                return new ImageWorkResult(
                    WorkOutcomeKind.AlreadySmall,
                    new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
                        profile.DistinctColors, isGraphics ? "kept:graphics_lossless" : "skipped:within_target_dpi",
                        item.BeforeBytes, item.BeforeBytes, profile.Top16Coverage, category, item.Width, item.Height, item.FilterDesc));
            }
            finally
            {
                bmp?.Dispose();
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (PlatformNotSupportedException)
        {
            return new ImageWorkResult(
                WorkOutcomeKind.Unsupported,
                new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
                    0, "skipped:unsupported_grayscale_jpeg_platform", item.BeforeBytes, item.BeforeBytes));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Warning] Failed to process image #{item.ObjectId.ObjectNumber}: {ex.Message}");
            return new ImageWorkResult(
                WorkOutcomeKind.Failed,
                new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
                    0, $"failed:{ex.Message}", item.BeforeBytes, item.BeforeBytes));
        }
    }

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

    private static (ImageWorkResult? Result, bool DisposedBmp) TryDownsampleWorkItem(
        ImageWorkItem item,
        IBitmapImage? bmp,
        BitmapColorProfile profile,
        bool isGraphics,
        string category,
        PdfCompressionSettings settings,
        IBitmapService bitmapService,
        CancellationToken cancellationToken)
    {
        var (targetW, targetH) = ComputeDownsampleTarget(item.Width, item.Height, item.EffDpi, settings.TargetDpi);
        if (targetW >= item.Width || targetH >= item.Height || bmp == null)
            return (null, false);

        cancellationToken.ThrowIfCancellationRequested();
        byte[] srcPixels = bitmapService.EncodeRawPixels(bmp, item.Channels);
        bool disposedBmp = false;
        if (!item.IsJpeg || isGraphics)
        {
            // Release full-resolution native bitmap immediately before resizing and encoding.
            bmp.Dispose();
            disposedBmp = true;
        }

        byte[] dstPixels = ManagedPixelResizer.ResizeArea(srcPixels, item.Width, item.Height, targetW, targetH, item.Channels, cancellationToken);
        using IBitmapImage resized = bitmapService.LoadFromRawPixels(targetW, targetH, item.Channels, dstPixels);

        var (encodedOk, mainPayload, trace) = TryEncodeRecompressed(
            resized, targetW, targetH, item.Channels, useJpeg: !isGraphics, settings.JpegQuality,
            minSavingsRatio: 0.0, item.BeforeBytes, bitmapService, cancellationToken);
        if (encodedOk)
        {
            EncodedStreamPayload? smaskPayload = item.SMask != null ? TryResizeSMask(item.SMask, targetW, targetH, cancellationToken) : null;
            return (new ImageWorkResult(
                WorkOutcomeKind.Compressed,
                new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
                    profile.DistinctColors, isGraphics ? $"downsampled_lossless:{targetW}x{targetH}" : $"downsampled_jpeg:{targetW}x{targetH}",
                    item.BeforeBytes, mainPayload.Bytes.Length, profile.Top16Coverage, category, targetW, targetH,
                    isGraphics ? "FlateDecode" : $"DCTDecode(q={trace.AppliedQuality})",
                    trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote),
                mainPayload,
                smaskPayload), disposedBmp);
        }

        if (!isGraphics && trace.FallbackNote == "aborted_quality_floor")
        {
            return (new ImageWorkResult(
                WorkOutcomeKind.AlreadySmall,
                new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
                    profile.DistinctColors, "skipped:quality_floor_failed", item.BeforeBytes, item.BeforeBytes,
                    profile.Top16Coverage, category, targetW, targetH, $"DCTDecode(q={settings.JpegQuality})",
                    trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote)), disposedBmp);
        }

        return (null, disposedBmp);
    }

    private static ImageWorkResult RecompressJpegWorkItem(
        ImageWorkItem item,
        IBitmapImage bmp,
        BitmapColorProfile profile,
        string category,
        PdfCompressionSettings settings,
        IBitmapService bitmapService,
        CancellationToken cancellationToken)
    {
        var (encodedOk, mainPayload, trace) = TryEncodeRecompressed(
            bmp, item.Width, item.Height, item.Channels, useJpeg: true, settings.JpegQuality,
            DefaultJpegRecompressMinSavingsRatio, item.BeforeBytes, bitmapService, cancellationToken);
        if (encodedOk)
        {
            return new ImageWorkResult(
                WorkOutcomeKind.Compressed,
                new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
                    profile.DistinctColors, "recompressed_jpeg", item.BeforeBytes, mainPayload.Bytes.Length,
                    profile.Top16Coverage, category, item.Width, item.Height,
                    $"DCTDecode(q={trace.AppliedQuality})", trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote),
                mainPayload);
        }

        return new ImageWorkResult(
            WorkOutcomeKind.AlreadySmall,
            new(item.ObjectId.ObjectNumber, item.Width, item.Height, item.FilterDesc, item.Channels, item.EffDpi,
                profile.DistinctColors, "skipped:jpeg_savings_below_threshold", item.BeforeBytes, item.BeforeBytes,
                profile.Top16Coverage, category, item.Width, item.Height,
                $"DCTDecode(q={trace.AppliedQuality})", trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote));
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
        IList<ImageProcessDecision>? decisions,
        ref int compressed,
        ref int failed,
        ref int unsupportedSkipped,
        ref int alreadySmallSkipped)
    {
        if (result.Outcome == WorkOutcomeKind.Compressed && result.MainStream.HasValue)
        {
            ApplyEncodedStream(document, item.Dictionary, result.MainStream.Value);
            if (result.SMaskStream.HasValue && item.SMask != null)
                ApplySMaskPayload(document, item.Dictionary, item.SMask, result.SMaskStream.Value, smaskRefCounts);
            compressed++;
        }
        else if (result.Outcome == WorkOutcomeKind.Unsupported)
        {
            unsupportedSkipped++;
        }
        else if (result.Outcome == WorkOutcomeKind.Failed)
        {
            failed++;
        }
        else
        {
            alreadySmallSkipped++;
        }

        decisions?.Add(result.Decision);
    }

    private static void ApplyEncodedStream(PdfDocument document, PdfDictionary dict, EncodedStreamPayload payload)
    {
        dict.Stream!.Value = payload.Bytes;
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
            targetDict.Elements.SetName(KeySubtype, "/Image");
            targetDict.Elements.SetName(KeyColorSpace, "/DeviceGray");
            targetDict.Elements.SetInteger(KeyBitsPerComponent, 8);
            targetDict.CreateStream(payload.Bytes);
            document.Internals.AddObject(targetDict);
            imgDict.Elements.SetReference(KeySMask, targetDict);
            smaskRefCounts[smask.ObjectId] = refs - 1;
        }
        else
        {
            targetDict.Stream!.Value = payload.Bytes;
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

    private static (bool Success, EncodedStreamPayload Payload, QualityFloorTrace Trace) TryEncodeRecompressed(
        IBitmapImage image,
        int targetW,
        int targetH,
        int channels,
        bool useJpeg,
        int jpegQuality,
        double minSavingsRatio,
        long originalLen,
        IBitmapService bitmapService,
        CancellationToken cancellationToken)
    {
        QualityFloorTrace trace = default;
        cancellationToken.ThrowIfCancellationRequested();

        if (useJpeg)
        {
            var (jpgBytes, jpegTrace) = EncodeJpegWithQualityFloor(bitmapService, image, channels, jpegQuality, cancellationToken);
            trace = jpegTrace;
            if (jpgBytes.Length > 0 && jpgBytes.Length < originalLen
                && (minSavingsRatio <= 0 || (originalLen - jpgBytes.Length) >= originalLen * minSavingsRatio))
            {
                return (true, new EncodedStreamPayload(jpgBytes, targetW, targetH, channels, IsJpeg: true, Predictor: 0), trace);
            }
            if (minSavingsRatio > 0)
                return (false, default, trace);
        }

        cancellationToken.ThrowIfCancellationRequested();
        byte[] raw = bitmapService.EncodeRawPixels(image, channels);
        var flate = new FlateDecode();
        byte[] encoded = PdfLosslessStreamOptimizer.EncodeBestFlateWithOptionalPredictor(
            raw, targetW, targetH, channels, flate, out int predictor, cancellationToken);
        if (encoded.Length >= originalLen)
            return (false, default, trace);
        if (minSavingsRatio > 0 && (originalLen - encoded.Length) < originalLen * minSavingsRatio)
            return (false, default, trace);

        return (true, new EncodedStreamPayload(encoded, targetW, targetH, channels, IsJpeg: false, predictor), trace);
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

    private static bool TryExtractImagePayload(
        PdfDocument document,
        PdfDictionary imgDict,
        int w,
        int h,
        out int channels,
        out bool isJpeg,
        out byte[] payload,
        out string skipReason)
    {
        channels = 0;
        isJpeg = false;
        payload = Array.Empty<byte>();
        skipReason = "";

        if (imgDict.Elements.GetBoolean("/ImageMask") || imgDict.Elements.ContainsKey("/Mask"))
        {
            skipReason = "image_or_color_key_mask";
            return false;
        }

        int bpc = imgDict.Elements.GetInteger(KeyBitsPerComponent);
        if (bpc != 8)
        {
            skipReason = $"unsupported_bpc:{bpc}";
            return false;
        }

        channels = ResolveSupportedColorChannels(document, imgDict.Elements[KeyColorSpace]);
        if (channels is not (1 or 3))
        {
            skipReason = "unsupported_colorspace";
            return false;
        }

        if (!IsStandardDecodeArray(imgDict.Elements["/Decode"], channels))
        {
            skipReason = "unsupported_decode_array";
            return false;
        }

        string? filter = DescribeSingleFilter(imgDict.Elements[KeyFilter]);
        if (filter == "/DCTDecode" || filter == "/DCT")
        {
            byte[] jpegBytes = imgDict.Stream!.Value;
            if (!IsSupportedJpegStream(jpegBytes, channels))
            {
                skipReason = "unsupported_jpeg_transform_or_channels";
                return false;
            }
            payload = jpegBytes;
            isJpeg = true;
            return true;
        }

        if (filter is null or "/FlateDecode" or "/Fl")
        {
            byte[] raw = Array.Empty<byte>();
            try
            {
                raw = imgDict.Stream!.UnfilteredValue;
            }
            catch
            {
                skipReason = "flate_decode_failed";
                return false;
            }
            if (raw.Length != checked(w * h * channels))
            {
                skipReason = "unexpected_raw_pixel_length";
                return false;
            }
            payload = raw;
            return true;
        }

        skipReason = $"unsupported_filter:{filter}";
        return false;
    }

    private static int ResolveSupportedColorChannels(PdfDocument document, PdfItem? colorSpace)
    {
        if (colorSpace is PdfReference r) colorSpace = r.Value;
        if (colorSpace is PdfName n)
        {
            return n.Value switch
            {
                "/DeviceGray" => 1,
                "/DeviceRGB" => 3,
                _ => 0,
            };
        }

        if (colorSpace is PdfArray arr && arr.Elements.Count > 0 && arr.Elements[0] is PdfName first)
        {
            if (first.Value == "/CalGray") return 1;
            if (first.Value == "/CalRGB") return 3;
            if (first.Value == "/ICCBased" && arr.Elements.Count > 1)
            {
                PdfItem? icc = arr.Elements[1];
                if (icc is PdfReference iccRef) icc = iccRef.Value;
                if (icc is PdfDictionary iccDict)
                {
                    int nComp = iccDict.Elements.GetInteger("/N");
                    return nComp is 1 or 3 ? nComp : 0;
                }
            }
        }
        return 0;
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
        while (i < data.Length - 1)
        {
            if (data[i] != 0xFF)
            {
                i++;
                continue;
            }
            while (i < data.Length && data[i] == 0xFF)
                i++;
            if (i >= data.Length)
                break;

            byte marker = data[i++];
            if (marker == 0xD9 || marker == 0xDA) // EOI or SOS
                break;
            if (IsStandaloneJpegMarker(marker))
                continue;
            if (i + 1 >= data.Length)
                break;

            int segLen = (data[i] << 8) | data[i + 1];
            if (segLen < 2 || i + segLen > data.Length)
                break;

            if (marker is 0xC0 or 0xC1 or 0xC2 && segLen >= 8)
                sofComponents = data[i + 7];
            else if (IsAdobeApp14Marker(data, marker, i, segLen))
                adobeTransform = data[i + 13];

            i += segLen;
        }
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
            if (obj is PdfDictionary dict && dict.Elements.GetName(KeySubtype) == "/Image"
                && dict.Elements[KeySMask] is PdfReference smRef)
            {
                counts[smRef.ObjectID] = counts.TryGetValue(smRef.ObjectID, out int c) ? c + 1 : 1;
            }
        }
        return counts;
    }
}
