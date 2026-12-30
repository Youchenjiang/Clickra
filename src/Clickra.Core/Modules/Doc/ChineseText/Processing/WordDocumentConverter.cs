using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.ChineseText.Processing;

/// <summary>Reports a step of the conversion of one file, with the name of its message.</summary>
internal delegate void ReportStep(int percent, string messageKey, params (string Name, object? Value)[] values);

/// <summary>
/// Converts Word documents: with the converter of Word when it is installed, and otherwise with Clickra's own words.
/// </summary>
internal sealed class WordDocumentConverter(OfficeConversionSettings settings, OfficeConversionStrategyResolver? engines = null)
{
    public const string Extension = ".docx";
    public const string OldExtension = ".doc";

    private const string LogArea = "ChineseText";
    private const string WordApp = "Word";
    private const int EngineProgress = 20;
    private const int TextProgress = 80;

    private readonly OfficeConversionStrategyResolver _engines = engines ?? OfficeConversionStrategyResolver.Default;

    /// <summary>Returns whether the text changed.</summary>
    public bool Convert(ChineseConversionRequest request, ReportStep report, CancellationToken cancellationToken)
    {
        bool changed = false;
        request.WriteOutput(unfinished =>
        {
            // Word and LibreOffice go by the extension of the file they write.
            string document = unfinished + Extension;
            try
            {
                bool convertedByWord = TryConvertWithWord(request, document, report, cancellationToken);
                if (!convertedByWord) CopyAsCurrentFormat(request, document, report, cancellationToken);

                report(TextProgress, "core_chinese_progress_converting");
                // Word leaves out some places, such as text boxes in a header, SmartArt and list numbers.
                changed = ConvertText(request, document, onlyMissed: convertedByWord, cancellationToken) || convertedByWord;
                System.IO.File.Move(document, unfinished);
            }
            finally
            {
                System.IO.File.Delete(document);
            }
        });
        return changed;
    }

    private static bool ConvertText(
        ChineseConversionRequest request,
        string document,
        bool onlyMissed,
        CancellationToken cancellationToken)
    {
        try
        {
            return WordDocumentText.Convert(document, request.Target, request.Converter, onlyMissed, cancellationToken);
        }
        catch (InvalidDataException ex)
        {
            string messageKey = IsEncrypted(document) ? "core_chinese_document_password" : "core_chinese_document_unreadable";
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(request.Language, messageKey), ex);
        }
    }

    /// <summary>A document with a password is not a ZIP file but the container of the older Office formats.</summary>
    private static bool IsEncrypted(string document)
    {
        using FileStream file = System.IO.File.OpenRead(document);
        Span<byte> start = stackalloc byte[4];
        return file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length &&
               start.SequenceEqual<byte>([0xD0, 0xCF, 0x11, 0xE0]);
    }

    /// <summary>Returns false when Word is not there or could not do it, so that Clickra's own words are used.</summary>
    private bool TryConvertWithWord(
        ChineseConversionRequest request,
        string output,
        ReportStep report,
        CancellationToken cancellationToken)
    {
        if (settings.Engine.Equals(ClickraSettings.OfficeEngineLibreOffice, StringComparison.OrdinalIgnoreCase) ||
            !_engines.MicrosoftStrategy.IsReady(WordApp, settings))
        {
            return false;
        }

        report(EngineProgress, "core_chinese_progress_with_word");
        try
        {
            _engines.MicrosoftStrategy.Convert(
                CreateOfficeRequest(request, output) with { Chinese = new ChineseRewrite(request.Target, request.WithWording) },
                settings,
                null,
                cancellationToken);
            return true;
        }
        catch (Exception ex) when (OfficeConversionStrategyResolver.IsRecoverableMicrosoftOfficeFailure(ex))
        {
            ClickraLog.Warn(LogArea, "Word could not convert the document; using the word lists instead.", ex);
            return false;
        }
    }

    /// <summary>The older format has to be saved as .docx by Word or LibreOffice first.</summary>
    private void CopyAsCurrentFormat(
        ChineseConversionRequest request,
        string output,
        ReportStep report,
        CancellationToken cancellationToken)
    {
        if (!Path.GetExtension(request.InputPath).Equals(OldExtension, StringComparison.OrdinalIgnoreCase))
        {
            System.IO.File.Copy(request.InputPath, output);
            // A copy of a write-protected file is write-protected too.
            System.IO.File.SetAttributes(output, FileAttributes.Normal);
            return;
        }

        if (!OfficeEngineDetector.IsSelectedEngineReady(
                settings.Engine,
                _engines.MicrosoftStrategy.IsReady(WordApp, settings),
                _engines.LibreOfficeStrategy.IsReady(WordApp, settings)))
        {
            throw new InvalidOperationException(
                ExecutionLocalizationOptions.Text(request.Language, OfficeEngineDetector.GetUnavailableErrorKey(settings.Engine)));
        }

        report(EngineProgress, "core_chinese_progress_opening_old_format");
        _engines.ExecuteConversion(CreateOfficeRequest(request, output), settings, null, cancellationToken);
    }

    private static OfficeConversionRequest CreateOfficeRequest(ChineseConversionRequest request, string output) =>
        new(WordApp, request.InputPath, output, 0, 1);
}
