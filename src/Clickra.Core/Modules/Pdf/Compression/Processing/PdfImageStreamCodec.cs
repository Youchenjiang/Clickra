using System;
using System.Collections.Generic;
using System.Linq;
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
        bool allowDownsampleGraphics = true)
    {
        if (settings.Level == PdfCompressionLevel.HighQuality || settings.TargetDpi <= 0)
            return default;

        Dictionary<PdfObjectID, PdfDrawnImageAnalyzer.DrawnSize> drawnSizes = PdfDrawnImageAnalyzer.MeasureDrawnSizes(document);
        Dictionary<PdfObjectID, int> smaskRefCounts = CountSMaskReferences(document);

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

        int compressed = 0;
        int failed = 0;
        int totalImages = 0;
        int unsupportedSkipped = 0;
        int alreadySmallSkipped = 0;
        IBitmapService bitmapService = BitmapServiceProvider.Current;

        foreach (PdfObject obj in document.Internals.GetAllObjects().ToList())
        {
            if (obj is not PdfDictionary imgDict || imgDict.Elements.GetName(KeySubtype) != "/Image" || imgDict.Stream?.Value == null)
                continue;

            PdfObjectID oid = PdfInternals.GetObjectID(imgDict);
            if (smaskIds.Contains(oid))
                continue;

            totalImages++;
            ProcessSingleImage(
                document, imgDict, oid, settings, drawnSizes, smaskRefCounts,
                bitmapService, graphicsColorThreshold, allowDownsampleGraphics, decisions,
                ref compressed, ref failed, ref unsupportedSkipped, ref alreadySmallSkipped);
        }

        PdfCompressionNoSavingsReason noSavingsReason = PdfCompressionNoSavingsReason.None;
        if (compressed == 0)
        {
            if (totalImages == 0)
                noSavingsReason = PdfCompressionNoSavingsReason.MainlyTextOrVectors;
            else if (unsupportedSkipped > 0 && alreadySmallSkipped == 0)
                noSavingsReason = PdfCompressionNoSavingsReason.UnsupportedImageFormats;
            else if (alreadySmallSkipped > 0 || unsupportedSkipped > 0)
                noSavingsReason = alreadySmallSkipped >= unsupportedSkipped
                    ? PdfCompressionNoSavingsReason.ImagesAlreadySmall
                    : PdfCompressionNoSavingsReason.UnsupportedImageFormats;
        }

        return new PdfCompressionOptimizationReport(compressed, failed, noSavingsReason);
    }

    private static void ProcessSingleImage(
        PdfDocument document,
        PdfDictionary imgDict,
        PdfObjectID oid,
        PdfCompressionSettings settings,
        Dictionary<PdfObjectID, PdfDrawnImageAnalyzer.DrawnSize> drawnSizes,
        Dictionary<PdfObjectID, int> smaskRefCounts,
        IBitmapService bitmapService,
        int graphicsColorThreshold,
        bool allowDownsampleGraphics,
        IList<ImageProcessDecision>? decisions,
        ref int compressed,
        ref int failed,
        ref int unsupportedSkipped,
        ref int alreadySmallSkipped)
    {
        int w = imgDict.Elements.GetInteger(KeyWidth);
        int h = imgDict.Elements.GetInteger(KeyHeight);
        long beforeBytes = imgDict.Stream!.Value.Length;
        string filterDesc = DescribeSingleFilter(imgDict.Elements[KeyFilter]) ?? "(none)";

        if (w <= 0 || h <= 0)
        {
            unsupportedSkipped++;
            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, 0, null, 0, "skipped:invalid_dimensions", beforeBytes, beforeBytes));
            return;
        }

        if (!drawnSizes.TryGetValue(oid, out PdfDrawnImageAnalyzer.DrawnSize drawn) || drawn.WidthPt <= 0 || drawn.HeightPt <= 0)
        {
            alreadySmallSkipped++;
            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, 0, null, 0, "skipped:no_drawn_size", beforeBytes, beforeBytes));
            return;
        }

        double dpiX = (w / drawn.WidthPt) * 72.0;
        double dpiY = (h / drawn.HeightPt) * 72.0;
        double effDpi = Math.Max(dpiX, dpiY);
        if (double.IsNaN(effDpi) || double.IsInfinity(effDpi))
        {
            unsupportedSkipped++;
            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, 0, effDpi, 0, "skipped:invalid_dpi", beforeBytes, beforeBytes));
            return;
        }

        if (!TryDecodeImage(document, imgDict, w, h, bitmapService, out IBitmapImage? bmp, out int channels, out bool isJpeg, out string decodeSkip))
        {
            unsupportedSkipped++;
            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, 0, $"skipped:{decodeSkip}", beforeBytes, beforeBytes));
            return;
        }

        try
        {
            using (bmp!)
            {
                int effectiveColorThreshold = channels == 1 ? Math.Min(graphicsColorThreshold, 32) : graphicsColorThreshold;
                BitmapColorProfile profile = bitmapService.AnalyzeColorProfile(bmp!, effectiveColorThreshold + 1);
                int distinctColors = profile.DistinctColors;
                bool isGraphics = distinctColors <= effectiveColorThreshold || profile.Top16Coverage >= DefaultScreenshotTop16Threshold;
                string category = isGraphics ? "graphics" : "photo";
                bool shouldDownsample = effDpi > settings.TargetDpi * DefaultDpiBufferMultiplier;

                if (shouldDownsample && (!isGraphics || allowDownsampleGraphics))
                {
                    double minScaleByFactor = 1.0 / MaxDownscaleFactor;
                    int minSide = Math.Min(w, h);
                    double minScaleByDim = minSide > MinDownsampledDimension ? (double)MinDownsampledDimension / minSide : 1.0;
                    double scale = Math.Max(settings.TargetDpi / effDpi, Math.Max(minScaleByFactor, minScaleByDim));
                    int targetW = Math.Max(1, (int)Math.Round(w * scale));
                    int targetH = Math.Max(1, (int)Math.Round(h * scale));
                    if (targetW < w && targetH < h)
                    {
                        byte[] srcPixels = bitmapService.EncodeRawPixels(bmp!, channels);
                        byte[] dstPixels = ManagedPixelResizer.ResizeArea(srcPixels, w, h, targetW, targetH, channels);
                        using IBitmapImage resized = bitmapService.LoadFromRawPixels(targetW, targetH, channels, dstPixels);
                        bool adopted = TryWriteReencodedStream(document, imgDict, resized, targetW, targetH, channels, useJpeg: !isGraphics, settings.JpegQuality, minSavingsRatio: 0.0, bitmapService, out long afterBytes, out QualityFloorTrace trace);
                        if (adopted)
                        {
                            ResizeSMaskIfPresent(document, imgDict, targetW, targetH, smaskRefCounts);
                            compressed++;
                            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, distinctColors,
                                isGraphics ? $"downsampled_lossless:{targetW}x{targetH}" : $"downsampled_jpeg:{targetW}x{targetH}",
                                beforeBytes, afterBytes, profile.Top16Coverage, category, targetW, targetH,
                                isGraphics ? "FlateDecode" : $"DCTDecode(q={trace.AppliedQuality})",
                                trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote));
                            return;
                        }
                        if (!isGraphics && trace.FallbackNote == "aborted_quality_floor")
                        {
                            alreadySmallSkipped++;
                            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, distinctColors,
                                "skipped:quality_floor_failed", beforeBytes, beforeBytes,
                                profile.Top16Coverage, category, targetW, targetH,
                                $"DCTDecode(q={settings.JpegQuality})",
                                trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote));
                            return;
                        }
                    }
                }

                // Item E: evaluate JPEG recompression for non-oversized photo JPEGs.
                if (isJpeg && !isGraphics)
                {
                    bool adopted = TryWriteReencodedStream(document, imgDict, bmp!, w, h, channels, useJpeg: true, settings.JpegQuality,
                        minSavingsRatio: DefaultJpegRecompressMinSavingsRatio, bitmapService, out long afterBytes, out QualityFloorTrace trace);
                    if (adopted)
                    {
                        compressed++;
                        decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, distinctColors,
                            "recompressed_jpeg", beforeBytes, afterBytes, profile.Top16Coverage, category, w, h,
                            $"DCTDecode(q={trace.AppliedQuality})", trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote));
                        return;
                    }
                    alreadySmallSkipped++;
                    decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, distinctColors,
                        "skipped:jpeg_savings_below_threshold", beforeBytes, beforeBytes, profile.Top16Coverage, category, w, h,
                        $"DCTDecode(q={trace.AppliedQuality})", trace.PsnrDb, trace.Ssim, trace.Passed, trace.FallbackNote));
                    return;
                }

                alreadySmallSkipped++;
                decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, distinctColors,
                    isGraphics ? "kept:graphics_lossless" : "skipped:within_target_dpi", beforeBytes, beforeBytes,
                    profile.Top16Coverage, category, w, h, filterDesc));
            }
        }
        catch (PlatformNotSupportedException)
        {
            unsupportedSkipped++;
            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, 0, "skipped:unsupported_grayscale_jpeg_platform", beforeBytes, beforeBytes));
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine($"[Warning] Failed to process image #{oid.ObjectNumber}: {ex.Message}");
            decisions?.Add(new(oid.ObjectNumber, w, h, filterDesc, channels, effDpi, 0, $"failed:{ex.Message}", beforeBytes, beforeBytes));
        }
    }

    private readonly record struct QualityFloorTrace(
        int AppliedQuality,
        double PsnrDb,
        double Ssim,
        bool Passed,
        string FallbackNote);

    private static bool TryWriteReencodedStream(
        PdfDocument document,
        PdfDictionary imgDict,
        IBitmapImage image,
        int targetW,
        int targetH,
        int channels,
        bool useJpeg,
        int jpegQuality,
        double minSavingsRatio,
        IBitmapService bitmapService,
        out long afterBytes,
        out QualityFloorTrace trace)
    {
        long originalLen = imgDict.Stream!.Value.Length;
        afterBytes = originalLen;
        trace = default;

        if (useJpeg)
        {
            byte[] jpgBytes = EncodeJpegWithQualityFloor(bitmapService, image, channels, jpegQuality, out trace);
            if (jpgBytes.Length > 0 && jpgBytes.Length < originalLen
                && (minSavingsRatio <= 0 || (originalLen - jpgBytes.Length) >= originalLen * minSavingsRatio))
            {
                imgDict.Stream.Value = jpgBytes;
                imgDict.Elements.SetInteger(KeyWidth, targetW);
                imgDict.Elements.SetInteger(KeyHeight, targetH);
                imgDict.Elements.SetName(KeyFilter, "/DCTDecode");
                imgDict.Elements.Remove(KeyDecodeParms);
                imgDict.Elements.Remove(KeyDecompressAlias);
                afterBytes = jpgBytes.Length;
                return true;
            }
            if (minSavingsRatio > 0)
                return false;
        }

        byte[] raw = bitmapService.EncodeRawPixels(image, channels);
        var flate = new FlateDecode();
        byte[] encoded = PdfLosslessStreamOptimizer.EncodeBestFlateWithOptionalPredictor(
            raw, targetW, targetH, channels, flate, out int predictor);
        if (encoded.Length >= originalLen)
            return false;
        if (minSavingsRatio > 0 && (originalLen - encoded.Length) < originalLen * minSavingsRatio)
            return false;

        imgDict.Stream.Value = encoded;
        imgDict.Elements.SetInteger(KeyWidth, targetW);
        imgDict.Elements.SetInteger(KeyHeight, targetH);
        imgDict.Elements.SetName(KeyFilter, "/FlateDecode");
        imgDict.Elements.SetInteger(KeyBitsPerComponent, 8);
        imgDict.Elements.Remove(KeyDecompressAlias);
        if (predictor > 0)
        {
            var decodeParms = new PdfDictionary(document);
            decodeParms.Elements.SetInteger("/Predictor", predictor);
            decodeParms.Elements.SetInteger("/Colors", channels);
            decodeParms.Elements.SetInteger(KeyBitsPerComponent, 8);
            decodeParms.Elements.SetInteger("/Columns", targetW);
            imgDict.Elements[KeyDecodeParms] = decodeParms;
        }
        else
        {
            imgDict.Elements.Remove(KeyDecodeParms);
        }
        afterBytes = encoded.Length;
        return true;
    }

    private static byte[] EncodeJpegWithQualityFloor(
        IBitmapService bitmapService,
        IBitmapImage image,
        int channels,
        int jpegQuality,
        out QualityFloorTrace trace)
    {
        byte[] refPixels = bitmapService.EncodeRawPixels(image, channels);
        byte[] jpgBytes = bitmapService.EncodeJpeg(image, channels, jpegQuality);
        if (MeetsQualityFloor(bitmapService, jpgBytes, refPixels, channels, out double psnr, out double ssim))
        {
            trace = new QualityFloorTrace(jpegQuality, psnr, ssim, true, "none");
            return jpgBytes;
        }

        int fallbackQuality = Math.Max(jpegQuality, 92);
        if (fallbackQuality > jpegQuality)
        {
            byte[] conservative = bitmapService.EncodeJpeg(image, channels, fallbackQuality);
            if (MeetsQualityFloor(bitmapService, conservative, refPixels, channels, out double fbPsnr, out double fbSsim))
            {
                trace = new QualityFloorTrace(fallbackQuality, fbPsnr, fbSsim, true, $"fallback_q{fallbackQuality}(initial_q{jpegQuality}:{psnr:F2}dB/{ssim:F4})");
                return conservative;
            }
            trace = new QualityFloorTrace(fallbackQuality, fbPsnr, fbSsim, false, "aborted_quality_floor");
            return Array.Empty<byte>();
        }
        trace = new QualityFloorTrace(jpegQuality, psnr, ssim, false, "aborted_quality_floor");
        return Array.Empty<byte>();
    }

    private static bool MeetsQualityFloor(
        IBitmapService bitmapService,
        byte[] jpgBytes,
        byte[] refPixels,
        int channels,
        out double psnr,
        out double ssim)
    {
        psnr = 0;
        ssim = 0;
        using IBitmapImage decoded = bitmapService.LoadFromBytes(jpgBytes);
        byte[] testPixels = bitmapService.EncodeRawPixels(decoded, channels);
        if (testPixels.Length != refPixels.Length || refPixels.Length == 0)
            return false;

        double sumSq = 0, sumX = 0, sumY = 0, sumX2 = 0, sumY2 = 0, sumXY = 0;
        for (int i = 0; i < refPixels.Length; i++)
        {
            double x = refPixels[i];
            double y = testPixels[i];
            double d = x - y;
            sumSq += d * d;
            sumX += x; sumY += y;
            sumX2 += x * x; sumY2 += y * y; sumXY += x * y;
        }

        double mse = sumSq / refPixels.Length;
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

    private static void ResizeSMaskIfPresent(
        PdfDocument document,
        PdfDictionary imgDict,
        int targetW,
        int targetH,
        Dictionary<PdfObjectID, int> smaskRefCounts)
    {
        if (imgDict.Elements[KeySMask] is not PdfReference smRef || smRef.Value is not PdfDictionary smDict)
            return;
        if (smDict.Stream?.Value == null || smDict.Elements.GetName(KeySubtype) != "/Image")
            return;
        if (smDict.Elements.GetInteger(KeyBitsPerComponent) != 8)
            return;

        string? smFilter = DescribeSingleFilter(smDict.Elements[KeyFilter]);
        if (smFilter is not (null or "/FlateDecode" or "/Fl"))
            return;

        int smW = smDict.Elements.GetInteger(KeyWidth);
        int smH = smDict.Elements.GetInteger(KeyHeight);
        if (smW <= 0 || smH <= 0)
            return;

        byte[] rawMask = Array.Empty<byte>();
        try
        {
            rawMask = smDict.Stream.UnfilteredValue;
        }
        catch
        {
            return;
        }

        if (rawMask.Length != smW * smH)
            return;

        byte[] resizedRaw = ManagedPixelResizer.ResizeArea(rawMask, smW, smH, targetW, targetH, channels: 1);

        var flate = new FlateDecode();
        byte[] encodedMask = PdfLosslessStreamOptimizer.EncodeBestFlateWithOptionalPredictor(
            resizedRaw, targetW, targetH, 1, flate, out int predictor);

        if (encodedMask.Length >= smDict.Stream.Value.Length)
            return;

        PdfDictionary targetDict = smDict;
        if (smaskRefCounts.TryGetValue(smRef.ObjectID, out int refs) && refs > 1)
        {
            targetDict = new PdfDictionary(document);
            targetDict.Elements.SetName("/Type", "/XObject");
            targetDict.Elements.SetName(KeySubtype, "/Image");
            targetDict.Elements.SetName(KeyColorSpace, "/DeviceGray");
            targetDict.Elements.SetInteger(KeyBitsPerComponent, 8);
            targetDict.CreateStream(encodedMask);
            document.Internals.AddObject(targetDict);
            imgDict.Elements.SetReference(KeySMask, targetDict);
            smaskRefCounts[smRef.ObjectID] = refs - 1;
        }
        else
        {
            targetDict.Stream.Value = encodedMask;
        }

        targetDict.Elements.SetInteger(KeyWidth, targetW);
        targetDict.Elements.SetInteger(KeyHeight, targetH);
        targetDict.Elements.SetName(KeyFilter, "/FlateDecode");
        targetDict.Elements.SetName(KeyColorSpace, "/DeviceGray");
        targetDict.Elements.SetInteger(KeyBitsPerComponent, 8);
        targetDict.Elements.Remove(KeyDecompressAlias);
        if (predictor > 0)
        {
            var decodeParms = new PdfDictionary(document);
            decodeParms.Elements.SetInteger("/Predictor", predictor);
            decodeParms.Elements.SetInteger("/Colors", 1);
            decodeParms.Elements.SetInteger(KeyBitsPerComponent, 8);
            decodeParms.Elements.SetInteger("/Columns", targetW);
            targetDict.Elements[KeyDecodeParms] = decodeParms;
        }
        else
        {
            targetDict.Elements.Remove(KeyDecodeParms);
        }
    }

    private static bool TryDecodeImage(
        PdfDocument document,
        PdfDictionary imgDict,
        int w,
        int h,
        IBitmapService bitmapService,
        out IBitmapImage? bmp,
        out int channels,
        out bool isJpeg,
        out string skipReason)
    {
        bmp = null;
        channels = 0;
        isJpeg = false;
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
            bmp = bitmapService.LoadFromBytes(jpegBytes);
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
            bmp = bitmapService.LoadFromRawPixels(w, h, channels, raw);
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
