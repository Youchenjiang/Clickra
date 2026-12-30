using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// The two formats of Word documents. Clickra reads and writes the current one by itself; the older one has to be
/// saved as the current one by Word or LibreOffice first.
/// </summary>
internal static class WordDocumentFormat
{
    public const string Extension = ".docx";
    public const string OldExtension = ".doc";
    public const string WordApp = "Word";

    public static bool IsOld(string path) => Path.GetExtension(path).Equals(OldExtension, StringComparison.OrdinalIgnoreCase);

    public static void SaveAsCurrent(
        string input,
        string output,
        string language,
        OfficeConversionSettings settings,
        OfficeConversionStrategyResolver engines,
        CancellationToken cancellationToken)
    {
        if (!OfficeEngineDetector.IsSelectedEngineReady(
                settings.Engine,
                engines.MicrosoftStrategy.IsReady(WordApp, settings),
                engines.LibreOfficeStrategy.IsReady(WordApp, settings)))
        {
            throw new InvalidOperationException(
                ExecutionLocalizationOptions.Text(language, OfficeEngineDetector.GetUnavailableErrorKey(settings.Engine)));
        }

        engines.ExecuteConversion(new OfficeConversionRequest(WordApp, input, output, 0, 1), settings, null, cancellationToken);
    }

    /// <summary>The error for a document that cannot be read, which says so when a password is the reason.</summary>
    public static InvalidOperationException CreateReadError(string document, string language, Exception cause) => new(
        ExecutionLocalizationOptions.Text(language, IsEncrypted(document) ? "core_word_document_password" : "core_word_document_unreadable"),
        cause);

    /// <summary>A document with a password is not a ZIP file but the container of the older Office formats.</summary>
    private static bool IsEncrypted(string document)
    {
        using var file = new FileStream(document, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Span<byte> start = stackalloc byte[4];
        return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length &&
               start.SequenceEqual<byte>([0xD0, 0xCF, 0x11, 0xE0]);
    }
}
