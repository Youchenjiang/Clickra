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
    private const string LogArea = "ChineseText";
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
            string document = unfinished + WordDocumentFormat.Extension;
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
            throw WordDocumentFormat.CreateReadError(document, request.Language, ex);
        }
    }

    /// <summary>Returns false when Word is not there or could not do it, so that Clickra's own words are used.</summary>
    private bool TryConvertWithWord(
        ChineseConversionRequest request,
        string output,
        ReportStep report,
        CancellationToken cancellationToken)
    {
        if (settings.Engine.Equals(ClickraSettings.OfficeEngineLibreOffice, StringComparison.OrdinalIgnoreCase) ||
            !_engines.MicrosoftStrategy.IsReady(WordDocumentFormat.WordApp, settings))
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
        if (!WordDocumentFormat.IsOld(request.InputPath))
        {
            System.IO.File.Copy(request.InputPath, output);
            // A copy of a write-protected file is write-protected too.
            System.IO.File.SetAttributes(output, FileAttributes.Normal);
            return;
        }

        report(EngineProgress, "core_word_progress_opening_old_format");
        WordDocumentFormat.SaveAsCurrent(request.InputPath, output, request.Language, settings, _engines, cancellationToken);
    }

    private static OfficeConversionRequest CreateOfficeRequest(ChineseConversionRequest request, string output) =>
        new(WordDocumentFormat.WordApp, request.InputPath, output, 0, 1);
}
