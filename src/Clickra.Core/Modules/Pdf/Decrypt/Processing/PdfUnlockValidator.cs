using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Clickra.Core.Diagnostics;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Writer;

namespace Clickra.Core.Modules.Pdf.Decrypt.Processing;

using File = System.IO.File;

[Flags]
internal enum PdfFallbackLostFeatures
{
    None = 0,
    Bookmarks = 1,
    FormFields = 2,
    Attachments = 4
}

/// <summary>
/// Verifies that unlocked or decrypted PDF outputs are genuinely unencrypted and readable,
/// and provides a PdfPig page-copy fallback when PDFsharp cannot decode an encryption variant.
/// </summary>
internal static partial class PdfUnlockValidator
{
    private const int TrailerScanWindowBytes = 65536;
    private const long MaxValidatedStreamBytes = 64L * 1024 * 1024;

    [GeneratedRegex(@"/Encrypt\s*<<", RegexOptions.CultureInvariant)]
    private static partial Regex InlineEncryptRegex();

    [GeneratedRegex(@"/V\s+(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"/R\s+(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex RevisionRegex();

    /// <summary>
    /// Re-opens <paramref name="outputPath"/> with PdfPig to verify it is unencrypted,
    /// preserves the expected page count, and can decode the first, middle, and last page streams.
    /// Deletes <paramref name="outputPath"/> and logs a warning if validation fails.
    /// </summary>
    public static bool ValidateUnlockedOutput(
        string sourcePath,
        int expectedPageCount,
        string outputPath,
        out string? failureReason)
    {
        try
        {
            if (!File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
            {
                return Fail(sourcePath, outputPath, "output missing or empty", out failureReason);
            }

            using var doc = PdfDocument.Open(outputPath);
            if (doc.IsEncrypted)
            {
                return Fail(sourcePath, outputPath, "output is still encrypted", out failureReason);
            }

            int pageCount = doc.NumberOfPages;
            if (pageCount <= 0 || (expectedPageCount > 0 && pageCount != expectedPageCount))
            {
                return Fail(
                    sourcePath,
                    outputPath,
                    $"page count mismatch (expected={expectedPageCount}, actual={pageCount})",
                    out failureReason);
            }

            foreach (int pageNumber in GetSamplePageNumbers(pageCount))
            {
                var page = doc.GetPage(pageNumber);
                VerifyPageContentStreamsDecodable(doc, page);
            }

            failureReason = null;
            return true;
        }
        catch (Exception ex)
        {
            return Fail(sourcePath, outputPath, $"{ex.GetType().Name}: {ex.Message}", out failureReason);
        }
    }

    /// <summary>
    /// Attempts to decrypt <paramref name="sourcePath"/> by reading pages with PdfPig
    /// and writing an unencrypted copy via <see cref="PdfDocumentBuilder"/>.
    /// </summary>
    public static bool TryDecryptWithPdfPig(
        string sourcePath,
        string? password,
        string outputPath,
        out bool wrongPassword,
        CancellationToken cancellationToken = default) =>
        TryDecryptWithPdfPig(sourcePath, password, outputPath, out wrongPassword, out _, cancellationToken);

    public static bool TryDecryptWithPdfPig(
        string sourcePath,
        string? password,
        string outputPath,
        out bool wrongPassword,
        out PdfFallbackLostFeatures lostFeatures,
        CancellationToken cancellationToken = default)
    {
        wrongPassword = false;
        lostFeatures = PdfFallbackLostFeatures.None;
        string stagedPath = $"{outputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            var options = string.IsNullOrEmpty(password)
                ? new ParsingOptions()
                : new ParsingOptions { Password = password };

            using var doc = PdfDocument.Open(sourcePath, options);
            lostFeatures = DetectLostFeatures(doc);
            using var builder = new PdfDocumentBuilder();
            int pageCount = doc.NumberOfPages;
            for (int pageNumber = 1; pageNumber <= pageCount; pageNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                builder.AddPage(doc, pageNumber);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.WriteAllBytes(stagedPath, builder.Build());
            if (!ValidateUnlockedOutput(sourcePath, pageCount, stagedPath, out _))
            {
                return false;
            }

            int moveRetries = 3;
            while (true)
            {
                try
                {
                    File.Move(stagedPath, outputPath, overwrite: true);
                    break;
                }
                catch (IOException) when (moveRetries-- > 0)
                {
                    Thread.Sleep(50);
                }
            }
            ClickraLog.Info(
                "PdfUnlock",
                $"PdfPig fallback succeeded (lostFeatures={(lostFeatures == PdfFallbackLostFeatures.None ? "none" : lostFeatures.ToString())}).");
            return true;
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(stagedPath);
            throw;
        }
        catch (PdfDocumentEncryptedException)
        {
            wrongPassword = true;
            TryDeleteFile(stagedPath);
            return false;
        }
        catch (Exception ex)
        {
            ClickraLog.Warn("PdfUnlock", $"PdfPig fallback failed ({InspectEncryptionSummary(sourcePath)}): {ex.GetType().Name}");
            TryDeleteFile(stagedPath);
            return false;
        }
    }

    private static PdfFallbackLostFeatures DetectLostFeatures(PdfDocument doc)
    {
        PdfFallbackLostFeatures lost = PdfFallbackLostFeatures.None;
        DictionaryToken catalog = doc.Structure.Catalog.CatalogDictionary;
        if (HasBookmarks(doc, catalog)) lost |= PdfFallbackLostFeatures.Bookmarks;
        if (HasFormFields(doc, catalog)) lost |= PdfFallbackLostFeatures.FormFields;
        if (HasAttachments(doc, catalog)) lost |= PdfFallbackLostFeatures.Attachments;
        return lost;
    }

    private static bool HasBookmarks(PdfDocument doc, DictionaryToken catalog)
    {
        try
        {
            return doc.TryGetBookmarks(out var bookmarks) && bookmarks.Roots.Count > 0;
        }
        catch
        {
            return catalog.ContainsKey(NameToken.Outlines);
        }
    }

    private static bool HasFormFields(PdfDocument doc, DictionaryToken catalog)
    {
        try
        {
            return doc.TryGetForm(out var form) && form.Fields.Count > 0;
        }
        catch
        {
            return catalog.ContainsKey(NameToken.AcroForm);
        }
    }

    private static bool HasAttachments(PdfDocument doc, DictionaryToken catalog)
    {
        try
        {
            if (!catalog.TryGet(NameToken.Names, out IToken? namesToken))
                return false;

            DictionaryToken? namesDict = namesToken switch
            {
                DictionaryToken d => d,
                IndirectReferenceToken ir => doc.Structure.GetObject(ir.Data)?.Data as DictionaryToken,
                _ => null
            };
            return namesDict is not null && namesDict.ContainsKey(NameToken.Create("EmbeddedFiles"));
        }
        catch
        {
            return false;
        }
    }

    private static void VerifyPageContentStreamsDecodable(PdfDocument doc, UglyToad.PdfPig.Content.Page page)
    {
        if (!page.Dictionary.TryGet(NameToken.Contents, out IToken? contentsToken) || contentsToken is null)
        {
            return; // Blank page with no /Contents stream is valid.
        }

        IToken resolved = ResolveToken(doc, contentsToken);
        if (resolved is ArrayToken array)
        {
            foreach (IToken item in array.Data)
            {
                DecodeStreamToken(doc, item);
            }
            return;
        }

        DecodeStreamToken(doc, resolved);
    }

    private static IToken ResolveToken(PdfDocument doc, IToken token) =>
        token is IndirectReferenceToken irt
            ? (doc.Structure.GetObject(irt.Data)?.Data ?? token)
            : token;

    private static void DecodeStreamToken(PdfDocument doc, IToken token)
    {
        IToken resolved = ResolveToken(doc, token);
        if (resolved is not StreamToken stream)
        {
            throw new InvalidDataException($"Malformed PDF /Contents token: expected stream, found {resolved.GetType().Name}.");
        }

        if (HasSingleFlateFilter(stream))
        {
            VerifyBoundedFlateStream(stream);
            return;
        }

        _ = stream.Decode(DefaultFilterProvider.Instance);
    }

    private static void VerifyBoundedFlateStream(StreamToken stream)
    {
        if (stream.Data.IsEmpty) return;

        byte[] raw = stream.Data.ToArray();
        using var ms = new MemoryStream(raw);
        using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
        byte[] scratch = new byte[4096];
        long totalRead = 0;
        int bytesRead = 0;
        while ((bytesRead = zlib.Read(scratch, 0, scratch.Length)) > 0)
        {
            totalRead += bytesRead;
            if (totalRead > MaxValidatedStreamBytes)
            {
                throw new InvalidDataException($"Decoded PDF content stream exceeded {MaxValidatedStreamBytes} bytes.");
            }
        }
    }

    private static bool HasSingleFlateFilter(StreamToken stream)
    {
        if (!stream.StreamDictionary.TryGet(NameToken.Filter, out IToken? filter) || filter is null)
            return false;

        return filter is NameToken name && string.Equals(name.Data, NameToken.FlateDecode.Data, StringComparison.Ordinal);
    }

    internal static IReadOnlyList<int> GetSamplePageNumbers(int pageCount)
    {
        if (pageCount <= 1) return [1];
        if (pageCount == 2) return [1, 2];
        int middle = (pageCount + 1) / 2;
        return [1, middle, pageCount];
    }

    internal static string InspectEncryptionSummary(string sourcePath)
    {
        try
        {
            if (!File.Exists(sourcePath)) return "source=missing";
            using var fs = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long length = fs.Length;
            int tailLen = (int)Math.Min(length, TrailerScanWindowBytes);
            byte[] buffer = new byte[tailLen];
            fs.Seek(Math.Max(0, length - tailLen), SeekOrigin.Begin);
            int read = fs.Read(buffer, 0, tailLen);
            string text = Encoding.ASCII.GetString(buffer, 0, read);

            bool inlineEncrypt = InlineEncryptRegex().IsMatch(text);
            string v = VersionRegex().Match(text) is { Success: true } vm ? vm.Groups[1].Value : "?";
            string r = RevisionRegex().Match(text) is { Success: true } rm ? rm.Groups[1].Value : "?";
            return $"V={v} R={r} inlineEncrypt={inlineEncrypt}";
        }
        catch
        {
            return "V=? R=? inlineEncrypt=?";
        }
    }

    private static bool Fail(string sourcePath, string outputPath, string reason, out string? failureReason)
    {
        TryDeleteFile(outputPath);
        string encSummary = InspectEncryptionSummary(sourcePath);
        ClickraLog.Warn("PdfUnlock", $"Unlocked output validation failed ({encSummary}): {reason}");
        failureReason = reason;
        return false;
    }

    internal static void TryDeleteFile(string path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        try { File.Delete(path); }
        catch { /* Best-effort cleanup */ }
    }
}
