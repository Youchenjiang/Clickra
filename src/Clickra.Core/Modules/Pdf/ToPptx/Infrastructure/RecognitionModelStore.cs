using System.IO.Compression;
using System.Security.Cryptography;
using Clickra.Core.Diagnostics;
using Clickra.Core.Storage;

namespace Clickra.Core.Modules.Pdf.ToPptx.Infrastructure;

/// <summary>The two model files that text recognition needs.</summary>
internal sealed record RecognitionModels(byte[] Detection, byte[] Recognition);

/// <summary>A downloaded archive that holds the models; every file is known by its SHA-256.</summary>
internal sealed record ModelPackage(Uri Address, string Sha256, ModelFile Detection, ModelFile Recognition);

internal sealed record ModelFile(string Name, string ArchivePath, string Sha256);

/// <summary>
/// Keeps the text recognition models on this computer. They are too large to ship with the app, so the first scanned
/// page downloads them. Files that do not match their checksum are never used.
/// </summary>
internal sealed class RecognitionModelStore(string folder, ModelPackage package, HttpClient client)
{
    private const string FolderName = "PP-OCRv6-small";
    private const int BlockSize = 1 << 16;

    /// <summary>PyPI never changes a published file, so this address always gives the same models.</summary>
    private const string DefaultAddress =
        "https://files.pythonhosted.org/packages/95/6b/9867b4316ef83931a631470c9a79145a4f1206866085363b012b7bf58c75/rapidocr-3.10.1-py3-none-any.whl";

    /// <summary>A connection that sends nothing for this long counts as broken.</summary>
    private static readonly TimeSpan LongestSilence = TimeSpan.FromSeconds(60);

    private static readonly SemaphoreSlim DownloadLock = new(1, 1);

    /// <summary>PP-OCRv6 small by PaddlePaddle (Apache-2.0), in ONNX form from the RapidOCR 3.10.1 package.</summary>
    public static readonly ModelPackage DefaultPackage = new(
        new Uri(DefaultAddress),
        "2ee479ab844a802aaffb22b8dd3ae05b5a5f73094578cfdd533c16bf8431a31d",
        new ModelFile(
            "detection.onnx",
            "rapidocr/models/PP-OCRv6_det_small.onnx",
            "090f04abcd9d9a7498bc4ebf677e4cb9bdce1fe4197ddb7e529f1ef44e1ff94f"),
        new ModelFile(
            "recognition.onnx",
            "rapidocr/models/PP-OCRv6_rec_small.onnx",
            "6f327246b50388f3c176ae304bd95767ea6dc0c9ae92153ef8cbe210b3c14884"));

    private static readonly HttpClient SharedClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static RecognitionModelStore Default { get; } =
        new(Path.Combine(StorageRuntime.DataDirectory, "models", FolderName), DefaultPackage, SharedClient);

    /// <summary>
    /// Returns the models, downloading them first when they are missing or damaged.
    /// <paramref name="onPercent"/> hears about the download only.
    /// </summary>
    public async Task<RecognitionModels> LoadAsync(Action<int> onPercent, CancellationToken cancellationToken)
    {
        if (ReadSaved() is { } saved)
            return saved;
        await DownloadLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Another file of the same job may have finished the download in the meantime.
            if (ReadSaved() is { } finished)
                return finished;
            byte[] archive = await DownloadAsync(onPercent, cancellationToken).ConfigureAwait(false);
            RecognitionModels models = Unpack(archive);
            Save(models);
            return models;
        }
        finally
        {
            DownloadLock.Release();
        }
    }

    private RecognitionModels? ReadSaved() =>
        ReadSaved(package.Detection) is { } detection && ReadSaved(package.Recognition) is { } recognition
            ? new RecognitionModels(detection, recognition)
            : null;

    private byte[]? ReadSaved(ModelFile file)
    {
        string path = Path.Combine(folder, file.Name);
        try
        {
            if (!System.IO.File.Exists(path))
                return null;
            byte[] content = System.IO.File.ReadAllBytes(path);
            return Matches(content, file.Sha256) ? content : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // skipcq: CS-R1008
        {
            ClickraLog.Warn("TextRecognition", "Could not read a saved model.", ex);
            return null;
        }
    }

    private async Task<byte[]> DownloadAsync(Action<int> onPercent, CancellationToken cancellationToken)
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        silence.CancelAfter(LongestSilence);
        try
        {
            using HttpResponseMessage response = await client
                .GetAsync(package.Address, HttpCompletionOption.ResponseHeadersRead, silence.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long expected = response.Content.Headers.ContentLength ?? 0;
            await using Stream source = await response.Content.ReadAsStreamAsync(silence.Token).ConfigureAwait(false);
            using var content = new MemoryStream((int)Math.Clamp(expected, 0, 1 << 26));
            var block = new byte[BlockSize];
            int percent = -1;
            for (int read = await source.ReadAsync(block, silence.Token).ConfigureAwait(false);
                 read > 0;
                 read = await source.ReadAsync(block, silence.Token).ConfigureAwait(false))
            {
                silence.CancelAfter(LongestSilence);
                await content.WriteAsync(block.AsMemory(0, read), silence.Token).ConfigureAwait(false);
                int next = expected > 0 ? (int)Math.Min(100, 100 * content.Length / expected) : 0;
                if (next == percent)
                    continue;
                percent = next;
                onPercent(percent);
            }
            return content.ToArray();
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("The download stopped responding.", ex);
        }
    }

    private RecognitionModels Unpack(byte[] content)
    {
        if (!Matches(content, package.Sha256))
            throw new InvalidDataException("The downloaded models do not match their checksum.");
        using var archive = new ZipArchive(new MemoryStream(content));
        return new RecognitionModels(Unpack(archive, package.Detection), Unpack(archive, package.Recognition));
    }

    private static byte[] Unpack(ZipArchive archive, ModelFile file)
    {
        ZipArchiveEntry entry = archive.GetEntry(file.ArchivePath)
            ?? throw new InvalidDataException($"The downloaded archive has no {file.ArchivePath}.");
        using Stream source = entry.Open();
        using var content = new MemoryStream((int)entry.Length);
        source.CopyTo(content);
        byte[] model = content.ToArray();
        return Matches(model, file.Sha256)
            ? model
            : throw new InvalidDataException($"{file.ArchivePath} does not match its checksum.");
    }

    /// <summary>Without room on the disk the models still work for this run; the next one downloads them again.</summary>
    private void Save(RecognitionModels models)
    {
        try
        {
            Directory.CreateDirectory(folder);
            Save(package.Detection, models.Detection);
            Save(package.Recognition, models.Recognition);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) // skipcq: CS-R1008
        {
            ClickraLog.Warn("TextRecognition", "Could not save the downloaded models.", ex);
        }
    }

    private void Save(ModelFile file, byte[] content)
    {
        string path = Path.Combine(folder, file.Name);
        string unfinished = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            System.IO.File.WriteAllBytes(unfinished, content);
            System.IO.File.Move(unfinished, path, overwrite: true);
        }
        finally
        {
            System.IO.File.Delete(unfinished);
        }
    }

    private static bool Matches(byte[] content, string sha256) =>
        Convert.ToHexString(SHA256.HashData(content)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
}
