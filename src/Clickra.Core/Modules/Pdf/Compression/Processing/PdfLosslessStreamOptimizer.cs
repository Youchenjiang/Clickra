using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Filters;

namespace Clickra.Core.Modules.Pdf.Compression.Processing;

/// <summary>
/// Lossless PDF stream recompression (Item A) and image/SMask XObject deduplication (Item B).
/// Never alters pixel values or page rendering.
/// </summary>
internal static class PdfLosslessStreamOptimizer
{
    private const string KeyType = "/Type";
    private const string KeySubtype = "/Subtype";
    private const string KeyFilter = "/Filter";
    private const string KeyDecodeParms = "/DecodeParms";
    private const string KeyDecompressAlias = "/DP";
    private const string KeyWidth = "/Width";
    private const string KeyHeight = "/Height";
    private const string KeyBitsPerComponent = "/BitsPerComponent";
    private const string KeyColorSpace = "/ColorSpace";
    private const string KeySMask = "/SMask";

    private sealed class FlateStreamWorkItem
    {
        public required PdfDictionary Dict { get; init; }
        public required byte[] OriginalEncoded;
        public required bool HasDecodeParms { get; init; }
        public required byte[] Decoded;
        public required int Width { get; init; }
        public required int Height { get; init; }
        public required int Colors { get; init; }
        public byte[]? BestBytes { get; set; }
        public int BestPredictor { get; set; }
    }

    public static void RecompressFlateStreams(
        PdfDocument document,
        CancellationToken cancellationToken = default,
        Action<int, int>? onProgress = null,
        int maxDegreeOfParallelism = 0)
    {
        var candidates = new List<PdfDictionary>();
        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (obj is not PdfDictionary dict || dict.Stream?.Value == null)
                continue;

            string typeName = dict.Elements.GetName(KeyType);
            if (typeName == "/Metadata" || typeName == "/ObjStm" || typeName == "/XRef")
                continue;

            if (!IsRecompressibleFilter(dict))
                continue;

            candidates.Add(dict);
        }

        if (candidates.Count == 0)
            return;

        int total = candidates.Count;
        int completedCount = 0;
        int dop = maxDegreeOfParallelism > 0
            ? maxDegreeOfParallelism
            : Math.Clamp(Environment.ProcessorCount / 2, 2, 4);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = dop,
            CancellationToken = cancellationToken
        };

        const long maxBatchDecodedBytes = 64 * 1024 * 1024L;
        var batch = new List<FlateStreamWorkItem>(32);
        int idx = 0;

        while (idx < total)
        {
            cancellationToken.ThrowIfCancellationRequested();
            batch.Clear();
            long batchDecodedBytes = 0;

            while (idx < total)
            {
                cancellationToken.ThrowIfCancellationRequested();
                FlateStreamWorkItem? item = TryPrepareWorkItem(document, candidates[idx++]);
                if (item != null)
                {
                    batch.Add(item);
                    batchDecodedBytes += item.Decoded.Length;
                    if (batchDecodedBytes >= maxBatchDecodedBytes)
                        break;
                }
                else
                {
                    int done = Interlocked.Increment(ref completedCount);
                    onProgress?.Invoke(done, total);
                }
            }

            if (batch.Count == 0)
                continue;

            Parallel.For(0, batch.Count, parallelOptions, i =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                FlateStreamWorkItem item = batch[i];
                int bestPredictor = 0;
                byte[] bestBytes = item.HasDecodeParms || item.Width <= 0
                    ? CompressZlibBest(item.Decoded, cancellationToken)
                    : EncodeBestFlateWithOptionalPredictor(
                        item.Decoded, item.Width, item.Height, item.Colors, null, out bestPredictor, cancellationToken);

                if (bestBytes.Length < item.OriginalEncoded.Length)
                {
                    item.BestBytes = bestBytes;
                    item.BestPredictor = bestPredictor;
                }

                int completed = Interlocked.Increment(ref completedCount);
                onProgress?.Invoke(completed, total);
            });

            for (int i = 0; i < batch.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                FlateStreamWorkItem item = batch[i];
                if (item.BestBytes != null)
                    ApplyRecompressedStream(document, item);
            }
        }
    }

    private static bool IsRecompressibleFilter(PdfDictionary dict)
    {
        PdfItem? filter = dict.Elements[KeyFilter];
        if (filter == null)
            return !dict.Elements.ContainsKey(KeyDecodeParms)
                && !dict.Elements.ContainsKey(KeyDecompressAlias)
                && dict.Elements.GetName(KeySubtype) == "/Image";

        if (filter is PdfName name)
            return name.Value == "/FlateDecode" || name.Value == "/Fl";

        return false;
    }

    private static FlateStreamWorkItem? TryPrepareWorkItem(PdfDocument document, PdfDictionary dict)
    {
        byte[] originalEncoded = dict.Stream!.Value;
        if (originalEncoded.Length == 0)
            return null;

        bool hasDecodeParms = dict.Elements.ContainsKey(KeyDecodeParms) || dict.Elements.ContainsKey(KeyDecompressAlias);
        byte[] decoded = Array.Empty<byte>();
        try
        {
            decoded = hasDecodeParms ? DecompressZlibRaw(originalEncoded) : dict.Stream.UnfilteredValue;
        }
        catch
        {
            return null;
        }

        if (decoded.Length == 0)
            return null;

        int width = 0;
        int height = 0;
        int colors = 0;

        if (!hasDecodeParms
            && dict.Elements.GetName(KeySubtype) == "/Image"
            && dict.Elements.GetInteger(KeyBitsPerComponent) == 8)
        {
            int w = dict.Elements.GetInteger(KeyWidth);
            int h = dict.Elements.GetInteger(KeyHeight);
            int c = ResolveColorChannelCount(document, dict.Elements[KeyColorSpace]);
            if (w > 0 && h > 0 && w <= 32768 && h <= 32768 && c > 0
                && (long)w * h * c == decoded.Length)
            {
                width = w;
                height = h;
                colors = c;
            }
        }

        return new FlateStreamWorkItem
        {
            Dict = dict,
            OriginalEncoded = originalEncoded,
            HasDecodeParms = hasDecodeParms,
            Decoded = decoded,
            Width = width,
            Height = height,
            Colors = colors
        };
    }

    private static void ApplyRecompressedStream(PdfDocument document, FlateStreamWorkItem item)
    {
        PdfDictionary dict = item.Dict;
        dict.Stream!.Value = item.BestBytes!;
        dict.Elements.SetName(KeyFilter, "/FlateDecode");
        if (item.HasDecodeParms)
            return;

        dict.Elements.Remove(KeyDecompressAlias);

        if (item.BestPredictor > 0)
        {
            var decodeParms = new PdfDictionary(document);
            decodeParms.Elements.SetInteger("/Predictor", item.BestPredictor);
            decodeParms.Elements.SetInteger("/Colors", item.Colors);
            decodeParms.Elements.SetInteger(KeyBitsPerComponent, 8);
            decodeParms.Elements.SetInteger("/Columns", item.Width);
            dict.Elements[KeyDecodeParms] = decodeParms;
        }
        else
        {
            dict.Elements.Remove(KeyDecodeParms);
        }
    }

    internal static byte[] CompressZlibBest(byte[] raw, CancellationToken cancellationToken = default)
        => CompressZlibBest(raw, raw.Length, cancellationToken);

    private static byte[] CompressZlibBest(byte[] raw, int length, CancellationToken cancellationToken)
    {
        using var ms = new MemoryStream();
        using (var zlib = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            const int chunkSize = 262_144;
            for (int offset = 0; offset < length; offset += chunkSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(chunkSize, length - offset);
                zlib.Write(raw, offset, count);
            }
        }
        return ms.ToArray();
    }

    private static long CompressZlibFastestLength(byte[] raw, int length, CancellationToken cancellationToken = default)
    {
        using var counter = new ByteCountingStream();
        using (var zlib = new ZLibStream(counter, CompressionLevel.Fastest, leaveOpen: true))
        {
            const int chunkSize = 262_144;
            for (int offset = 0; offset < length; offset += chunkSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = Math.Min(chunkSize, length - offset);
                zlib.Write(raw, offset, count);
            }
        }
        return counter.Length;
    }

    private sealed class ByteCountingStream : Stream
    {
        private long _length;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _length;
        public override long Position { get => _length; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => _length += count;
        public override void Write(ReadOnlySpan<byte> buffer) => _length += buffer.Length;
    }

    private static byte[] DecompressZlibRaw(byte[] encoded)
    {
        using var input = new MemoryStream(encoded);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    internal static byte[] EncodeBestFlateWithOptionalPredictor(
        byte[] raw, int width, int height, int colors, FlateDecode? flate, out int bestPredictor,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (width > 0 && height > 0 && width <= 32768 && height <= 32768 && colors > 0
            && (long)width * height * colors == raw.Length)
        {
            var (bytes, predictor) = TryPngPredictors(raw, width, height, colors, cancellationToken);
            bestPredictor = predictor;
            return bytes;
        }

        bestPredictor = 0;
        return CompressZlibBest(raw, cancellationToken);
    }

    private static (byte[] Bytes, int BestPredictor) TryPngPredictors(
        byte[] raw, int width, int height, int colors,
        CancellationToken cancellationToken)
    {
        // Two-stage predictor selection: rank raw / PNG Up (12) / PNG Optimum (15) with Fastest zlib,
        // then run SmallestSize zlib only once on the winning representation.
        long bestEst = CompressZlibFastestLength(raw, raw.Length, cancellationToken);
        int bestPredictor = 0;
        byte[] winningBuffer = raw;
        int winningLen = raw.Length;

        int filteredLen = height * ((width * colors) + 1);
        byte[]? upFiltered = null;
        byte[]? optFiltered = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            upFiltered = ArrayPool<byte>.Shared.Rent(filteredLen);
            EncodePngUp(raw, width, height, colors, upFiltered, cancellationToken);
            long upEst = CompressZlibFastestLength(upFiltered, filteredLen, cancellationToken);
            if (upEst < bestEst)
            {
                bestEst = upEst;
                bestPredictor = 12;
                winningBuffer = upFiltered;
                winningLen = filteredLen;
            }
            else
            {
                ArrayPool<byte>.Shared.Return(upFiltered);
                upFiltered = null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            optFiltered = ArrayPool<byte>.Shared.Rent(filteredLen);
            EncodePngOptimum(raw, width, height, colors, optFiltered, cancellationToken);
            long optEst = CompressZlibFastestLength(optFiltered, filteredLen, cancellationToken);
            if (optEst < bestEst)
            {
                bestPredictor = 15;
                winningBuffer = optFiltered;
                winningLen = filteredLen;
            }
            else
            {
                ArrayPool<byte>.Shared.Return(optFiltered);
                optFiltered = null;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return (CompressZlibBest(winningBuffer, winningLen, cancellationToken), bestPredictor);
        }
        finally
        {
            if (upFiltered != null)
                ArrayPool<byte>.Shared.Return(upFiltered);
            if (optFiltered != null)
                ArrayPool<byte>.Shared.Return(optFiltered);
        }
    }

    private static void EncodePngUp(byte[] raw, int width, int height, int bpp, byte[] output, CancellationToken cancellationToken)
    {
        int stride = width * bpp;
        for (int y = 0; y < height; y++)
        {
            if ((y & 31) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            int srcRow = y * stride;
            int prevRow = (y - 1) * stride;
            int dstRow = y * (stride + 1);
            output[dstRow] = 2; // PNG Up filter type
            for (int x = 0; x < stride; x++)
            {
                byte up = y > 0 ? raw[prevRow + x] : (byte)0;
                output[dstRow + 1 + x] = (byte)(raw[srcRow + x] - up);
            }
        }
    }

    private static void EncodePngOptimum(byte[] raw, int width, int height, int bpp, byte[] output, CancellationToken cancellationToken)
    {
        int stride = width * bpp;
        byte[] candidate = ArrayPool<byte>.Shared.Rent(stride);
        byte[] bestRow = ArrayPool<byte>.Shared.Rent(stride);
        try
        {
            for (int y = 0; y < height; y++)
            {
                if ((y & 15) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                int srcRow = y * stride;
                int prevRow = (y - 1) * stride;
                int dstRow = y * (stride + 1);

                byte bestType = 0;
                int bestScore = int.MaxValue;

                for (byte filterType = 0; filterType <= 4; filterType++)
                {
                    int score = ApplyRowFilter(raw, srcRow, prevRow, y, stride, bpp, filterType, candidate);
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestType = filterType;
                        Buffer.BlockCopy(candidate, 0, bestRow, 0, stride);
                    }
                }

                output[dstRow] = bestType;
                Buffer.BlockCopy(bestRow, 0, output, dstRow + 1, stride);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(candidate);
            ArrayPool<byte>.Shared.Return(bestRow);
        }
    }

    private static int ApplyRowFilter(
        byte[] raw, int srcRow, int prevRow, int y, int stride, int bpp, byte filterType, byte[] dst)
    {
        int score = 0;
        for (int x = 0; x < stride; x++)
        {
            byte cur = raw[srcRow + x];
            byte left = x >= bpp ? raw[srcRow + x - bpp] : (byte)0;
            byte up = y > 0 ? raw[prevRow + x] : (byte)0;
            byte upLeft = (y > 0 && x >= bpp) ? raw[prevRow + x - bpp] : (byte)0;

            byte pred = filterType switch
            {
                0 => 0,
                1 => left,
                2 => up,
                3 => (byte)((left + up) >> 1),
                _ => PaethPredictor(left, up, upLeft),
            };

            byte val = (byte)(cur - pred);
            dst[x] = val;
            score += (sbyte)val < 0 ? -(sbyte)val : (sbyte)val;
        }
        return score;
    }

    private static byte PaethPredictor(byte a, byte b, byte c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a);
        int pb = Math.Abs(p - b);
        int pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static int ResolveColorChannelCount(PdfDocument document, PdfItem? colorSpace)
    {
        if (colorSpace is PdfReference csRef)
            colorSpace = csRef.Value;

        if (colorSpace is PdfName name)
        {
            return name.Value switch
            {
                "/DeviceGray" => 1,
                "/DeviceRGB" => 3,
                "/DeviceCMYK" => 4,
                _ => 0,
            };
        }

        if (colorSpace is PdfArray arr && arr.Elements.Count > 0 && arr.Elements[0] is PdfName first)
        {
            switch (first.Value)
            {
                case "/CalGray":
                    return 1;
                case "/CalRGB":
                    return 3;
                case "/Indexed":
                    return 1;
                case "/ICCBased" when arr.Elements.Count > 1:
                {
                    PdfItem? iccItem = arr.Elements[1];
                    if (iccItem is PdfReference iccRef) iccItem = iccRef.Value;
                    if (iccItem is PdfDictionary iccDict)
                        return iccDict.Elements.GetInteger("/N");
                    break;
                }
                default:
                    return 0;
            }
        }
        return 0;
    }

    public static void DeduplicateImages(PdfDocument document)
    {
        // Pass 1: Deduplicate /SMask streams referenced by image XObjects.
        DeduplicateSMasks(document);

        // Pass 2: Deduplicate main /Subtype /Image XObjects in page & Form /Resources /XObject.
        DeduplicateMainImageXObjects(document);
    }

    private static void DeduplicateSMasks(PdfDocument document)
    {
        var canonicalByKey = new Dictionary<string, PdfReference>(StringComparer.Ordinal);
        var duplicates = new List<PdfReference>();

        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            if (obj is not PdfDictionary imgDict || imgDict.Elements.GetName(KeySubtype) != "/Image")
                continue;

            if (imgDict.Elements[KeySMask] is not PdfReference smRef || smRef.Value is not PdfDictionary smDict)
                continue;
            if (smDict.Stream?.Value == null)
                continue;

            string key = BuildImageKey(smDict, smaskObjectNumber: 0);
            if (!canonicalByKey.TryGetValue(key, out PdfReference? canonical))
            {
                canonicalByKey[key] = smRef;
            }
            else if (canonical.ObjectID != smRef.ObjectID)
            {
                imgDict.Elements[KeySMask] = canonical;
                duplicates.Add(smRef);
            }
        }

        RemoveUnreferencedObjects(document, duplicates);
    }

    private static void DeduplicateMainImageXObjects(PdfDocument document)
    {
        var canonicalByKey = new Dictionary<string, PdfReference>(StringComparer.Ordinal);
        var duplicates = new List<PdfReference>();

        foreach (PdfDictionary xobjects in EnumerateXObjectDictionaries(document))
        {
            foreach (string keyName in xobjects.Elements.KeyNames.Select(n => n.Value).ToList())
            {
                if (xobjects.Elements[keyName] is not PdfReference imgRef || imgRef.Value is not PdfDictionary imgDict)
                    continue;
                if (imgDict.Elements.GetName(KeySubtype) != "/Image" || imgDict.Stream?.Value == null)
                    continue;

                int smaskObjNum = imgDict.Elements[KeySMask] is PdfReference smRef ? smRef.ObjectNumber : 0;
                string key = BuildImageKey(imgDict, smaskObjNum);

                if (!canonicalByKey.TryGetValue(key, out PdfReference? canonical))
                {
                    canonicalByKey[key] = imgRef;
                }
                else if (canonical.ObjectID != imgRef.ObjectID)
                {
                    xobjects.Elements[keyName] = canonical;
                    duplicates.Add(imgRef);
                }
            }
        }

        RemoveUnreferencedObjects(document, duplicates);
    }

    private static IEnumerable<PdfDictionary> EnumerateXObjectDictionaries(PdfDocument document)
    {
        var seen = new HashSet<PdfObjectID>();
        foreach (PdfPage page in document.Pages)
        {
            if (page.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/XObject") is PdfDictionary pageXObj
                && seen.Add(PdfInternals.GetObjectID(pageXObj)))
            {
                yield return pageXObj;
            }
        }

        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            if (obj is PdfDictionary dict
                && dict.Elements.GetName(KeySubtype) == "/Form"
                && dict.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/XObject") is PdfDictionary formXObj
                && seen.Add(PdfInternals.GetObjectID(formXObj)))
            {
                yield return formXObj;
            }
        }
    }

    private static string BuildImageKey(PdfDictionary imgDict, int smaskObjectNumber)
    {
        byte[] streamHash = SHA256.HashData(imgDict.Stream!.Value);
        var sb = new StringBuilder(128);
        sb.Append(Convert.ToHexString(streamHash));
        sb.Append('|').Append(smaskObjectNumber);
        foreach (string k in new[] { KeyWidth, KeyHeight, KeyBitsPerComponent, KeyColorSpace, KeyFilter, KeyDecodeParms, "/Decode", "/ImageMask", "/Interpolate", "/Matte" })
        {
            sb.Append('|').Append(k).Append('=').Append(CanonicalizeItem(imgDict.Elements[k], depth: 0));
        }
        return sb.ToString();
    }

    private static string CanonicalizeItem(PdfItem? item, int depth)
    {
        if (item == null || depth > 4)
            return "";
        if (item is PdfReference r)
            return r.Value != null ? CanonicalizeItem(r.Value, depth + 1) : $"ref:{r.ObjectNumber}";
        if (item is PdfDictionary d)
        {
            if (d.Stream?.Value != null)
                return "stream:" + Convert.ToHexString(SHA256.HashData(d.Stream.Value));
            var parts = d.Elements.KeyNames.Select(k => k.Value).OrderBy(k => k, StringComparer.Ordinal)
                .Select(k => $"{k}:{CanonicalizeItem(d.Elements[k], depth + 1)}");
            return "{" + string.Join(",", parts) + "}";
        }
        if (item is PdfArray a)
            return "[" + string.Join(",", a.Elements.Select(e => CanonicalizeItem(e, depth + 1))) + "]";
        return item.ToString() ?? "";
    }

    private static void RemoveUnreferencedObjects(PdfDocument document, List<PdfReference> candidates)
    {
        if (candidates.Count == 0)
            return;

        var referencedIds = new HashSet<PdfObjectID>();
        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            if (obj is PdfDictionary dict)
                CollectRefs(dict, referencedIds);
            else if (obj is PdfArray arr)
                CollectRefs(arr, referencedIds);
        }

        foreach (PdfReference cand in candidates.DistinctBy(c => c.ObjectID))
        {
            if (!referencedIds.Contains(cand.ObjectID) && cand.Value != null)
                document.Internals.RemoveObject(cand.Value);
        }
    }

    private static void CollectRefs(PdfDictionary dict, HashSet<PdfObjectID> refs)
    {
        foreach (PdfName key in dict.Elements.KeyNames)
        {
            PdfItem? item = dict.Elements[key.Value];
            if (item is PdfReference r)
                refs.Add(r.ObjectID);
            else if (item is PdfDictionary subDict)
                CollectRefs(subDict, refs);
            else if (item is PdfArray subArr)
                CollectRefs(subArr, refs);
        }
    }

    private static void CollectRefs(PdfArray arr, HashSet<PdfObjectID> refs)
    {
        for (int i = 0; i < arr.Elements.Count; i++)
        {
            PdfItem item = arr.Elements[i];
            if (item is PdfReference r)
                refs.Add(r.ObjectID);
            else if (item is PdfDictionary subDict)
                CollectRefs(subDict, refs);
            else if (item is PdfArray subArr)
                CollectRefs(subArr, refs);
        }
    }
}
