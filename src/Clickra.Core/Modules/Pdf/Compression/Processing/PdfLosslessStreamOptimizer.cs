using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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

    public static void RecompressFlateStreams(PdfDocument document)
    {
        var flate = new FlateDecode();
        foreach (PdfObject obj in document.Internals.GetAllObjects())
        {
            if (obj is not PdfDictionary dict || dict.Stream?.Value == null)
                continue;

            string typeName = dict.Elements.GetName(KeyType);
            if (typeName == "/Metadata" || typeName == "/ObjStm" || typeName == "/XRef")
                continue;

            if (!IsRecompressibleFilter(dict))
                continue;

            TryRecompressSingleStream(document, dict, flate);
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

    private static void TryRecompressSingleStream(PdfDocument document, PdfDictionary dict, FlateDecode flate)
    {
        byte[] originalEncoded = dict.Stream.Value;
        if (originalEncoded.Length == 0)
            return;

        bool hasDecodeParms = dict.Elements.ContainsKey(KeyDecodeParms) || dict.Elements.ContainsKey(KeyDecompressAlias);
        byte[] decoded = Array.Empty<byte>();
        try
        {
            decoded = hasDecodeParms ? DecompressZlibRaw(originalEncoded) : dict.Stream.UnfilteredValue;
        }
        catch
        {
            return;
        }

        if (decoded.Length == 0)
            return;

        int bestPredictor = 0;
        int bestColors = 0;
        int bestWidth = 0;
        byte[] bestBytes;

        if (hasDecodeParms)
        {
            // Keep existing /DecodeParms (/Predictor) and predictor-encoded bytes intact; only recompress zlib at best level.
            bestBytes = CompressZlibBest(decoded);
        }
        else if (dict.Elements.GetName(KeySubtype) == "/Image"
            && dict.Elements.GetInteger(KeyBitsPerComponent) == 8)
        {
            int w = dict.Elements.GetInteger(KeyWidth);
            int h = dict.Elements.GetInteger(KeyHeight);
            int colors = ResolveColorChannelCount(document, dict.Elements[KeyColorSpace]);
            if (w > 0 && h > 0 && w <= 32768 && h <= 32768 && colors > 0
                && (long)w * h * colors == decoded.Length)
            {
                bestBytes = EncodeBestFlateWithOptionalPredictor(decoded, w, h, colors, flate, out bestPredictor);
                bestColors = colors;
                bestWidth = w;
            }
            else
            {
                bestBytes = CompressZlibBest(decoded);
            }
        }
        else
        {
            bestBytes = CompressZlibBest(decoded);
        }

        if (bestBytes.Length >= originalEncoded.Length)
            return;

        dict.Stream.Value = bestBytes;
        dict.Elements.SetName(KeyFilter, "/FlateDecode");
        if (hasDecodeParms)
            return;

        dict.Elements.Remove(KeyDecompressAlias);

        if (bestPredictor > 0)
        {
            var decodeParms = new PdfDictionary(document);
            decodeParms.Elements.SetInteger("/Predictor", bestPredictor);
            decodeParms.Elements.SetInteger("/Colors", bestColors);
            decodeParms.Elements.SetInteger(KeyBitsPerComponent, 8);
            decodeParms.Elements.SetInteger("/Columns", bestWidth);
            dict.Elements[KeyDecodeParms] = decodeParms;
        }
        else
        {
            dict.Elements.Remove(KeyDecodeParms);
        }
    }

    internal static byte[] CompressZlibBest(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var zlib = new ZLibStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
            zlib.Write(raw, 0, raw.Length);
        return ms.ToArray();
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
        byte[] raw, int width, int height, int colors, FlateDecode flate, out int bestPredictor)
    {
        byte[] bestBytes = CompressZlibBest(raw);
        bestPredictor = 0;
        if (width > 0 && height > 0 && width <= 32768 && height <= 32768 && colors > 0
            && (long)width * height * colors == raw.Length)
        {
            TryPngPredictors(raw, width, height, colors, flate, ref bestBytes, ref bestPredictor);
        }
        return bestBytes;
    }

    private static void TryPngPredictors(
        byte[] raw, int width, int height, int colors, FlateDecode flate,
        ref byte[] bestBytes, ref int bestPredictor)
    {
        // Predictor 12: PNG Up (fast and effective for alpha masks / smooth gradients)
        byte[] upFiltered = EncodePngUp(raw, width, height, colors);
        byte[] upCompressed = CompressZlibBest(upFiltered);
        if (upCompressed.Length < bestBytes.Length)
        {
            bestBytes = upCompressed;
            bestPredictor = 12;
        }

        // Predictor 15: PNG Optimum (per-row best of None/Sub/Up/Average/Paeth)
        byte[] optFiltered = EncodePngOptimum(raw, width, height, colors);
        byte[] optCompressed = CompressZlibBest(optFiltered);
        if (optCompressed.Length < bestBytes.Length)
        {
            bestBytes = optCompressed;
            bestPredictor = 15;
        }
    }

    private static byte[] EncodePngUp(byte[] raw, int width, int height, int bpp)
    {
        int stride = width * bpp;
        byte[] output = new byte[height * (stride + 1)];
        for (int y = 0; y < height; y++)
        {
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
        return output;
    }

    private static byte[] EncodePngOptimum(byte[] raw, int width, int height, int bpp)
    {
        int stride = width * bpp;
        byte[] output = new byte[height * (stride + 1)];
        byte[] candidate = new byte[stride];
        byte[] bestRow = new byte[stride];

        for (int y = 0; y < height; y++)
        {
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
        return output;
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
                    // Other color spaces return 0 below.
                    break;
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
