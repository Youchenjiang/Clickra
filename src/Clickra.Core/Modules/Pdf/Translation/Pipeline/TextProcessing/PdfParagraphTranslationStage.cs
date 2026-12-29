using Clickra.Core.Modules.Pdf.Translation.Model;
using Clickra.Core.Modules.Pdf.Translation.Translation;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline.TextProcessing;

internal static class PdfParagraphTranslationStage
{
    public static PdfTranslationStageReport TranslatePages(
        IReadOnlyList<List<PdfParagraph>> pageParagraphs,
        ITranslationEngine translator,
        string targetLang,
        string language,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        var report = new PdfTranslationStageReport { Provider = translator.Name };
        int totalPages = pageParagraphs.Count;

        for (int p = 0; p < totalPages; p++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var paragraphs = pageParagraphs[p];
            if (paragraphs.Count == 0) continue;

            onProgress?.Invoke(
                30 + (int)(p * 40.0 / totalPages),
                100,
                Localization.Format("pdf_progress_translating_page", language, ("current", p + 1), ("total", totalPages)));

            var units = CollectTranslationUnits(paragraphs, report);
            if (units.Count == 0) continue;

            try
            {
                var results = PdfTranslationBatchRunner.TranslatePageBatches(
                    translator,
                    units.ConvertAll(unit => unit.Source),
                    targetLang,
                    new PdfTranslationBatchContext(p, totalPages, onProgress, language),
                    cancellationToken);
                if (results.Count != units.Count)
                    throw new InvalidOperationException(Localization.T("pdf_error_mismatched_batch", language));

                for (int i = 0; i < results.Count; i++)
                {
                    string place = $"paragraph {i + 1} on page {p + 1}";
                    ApplyTranslation(units[i], results[i], new TranslationTarget(translator.Name, targetLang, p + 1, place), report);
                }
            }
            catch (Exception ex)
            {
                Diagnostics.ClickraLog.Error("Translate", $"page {p + 1} failed", ex);
                report.Failures.Add($"page {p + 1}: {ex.Message}");
                if (TranslationProviderLimits.IsLimit(ex))
                    throw PdfTranslationBatchRunner.ProviderLimitedError(p, language, ex);
                throw new InvalidOperationException(
                    Localization.Format("pdf_error_translation_failed_page", language, ("page", p + 1)),
                    ex);
            }
        }

        return report;
    }

    /// <summary>One paragraph and the text sent to the translation service for it.</summary>
    private readonly record struct TranslationUnit(PdfParagraph Paragraph, string Source);

    private readonly record struct TranslationTarget(string Provider, string Language, int Page, string Place);

    /// <summary>Keeps the source text of protected paragraphs and returns the others.</summary>
    private static List<TranslationUnit> CollectTranslationUnits(
        List<PdfParagraph> paragraphs, PdfTranslationStageReport report)
    {
        var units = new List<TranslationUnit>();
        foreach (var para in paragraphs)
        {
            if (para.IsBypassed)
            {
                para.TranslatedText = para.TextWithPlaceholders;
                report.BypassedParagraphs++;
                continue;
            }

            units.Add(new TranslationUnit(para, string.IsNullOrWhiteSpace(para.TranslationTextWithStyles)
                ? para.TextWithPlaceholders
                : para.TranslationTextWithStyles));
        }
        return units;
    }

    private static void ApplyTranslation(
        TranslationUnit unit, string rawResult, TranslationTarget target, PdfTranslationStageReport report)
    {
        // A blank provider response is a hard failure. Never
        // substitute source text here: doing so creates a PDF
        // that looks complete while silently leaving one
        // paragraph untranslated.
        if (string.IsNullOrWhiteSpace(rawResult))
        {
            throw new InvalidOperationException(
                $"Translation provider returned an empty result for {target.Place}.");
        }

        string? qualityProblem = target.Provider.Equals("synthetic-cjk", StringComparison.OrdinalIgnoreCase)
            ? null
            : TranslationResultQualityGuard.FindProblem(unit.Source, rawResult, target.Language);
        if (qualityProblem != null)
        {
            throw new InvalidOperationException(
                $"Translation provider returned unsafe output for {target.Place}: {qualityProblem}.");
        }

        string sourceText = unit.Paragraph.TextWithPlaceholders;
        bool preservedTechnicalLabel =
            PdfParagraphSemanticClassifier.IsHeadingParagraph(unit.Paragraph) &&
            TranslationSourcePreservationClassifier.IsHighConfidenceTechnicalLabel(sourceText) &&
            TranslationSourcePreservationClassifier.IsUnchanged(unit.Source, rawResult);

        unit.Paragraph.TranslatedText = PostProcessor.Process(
            sourceText,
            PdfParagraphMarkerNormalizer.RestoreTranslatedMarkers(sourceText, rawResult),
            target.Language);

        if (!preservedTechnicalLabel)
        {
            report.TranslatedParagraphs++;
            return;
        }
        report.PreservedTechnicalLabels.Add(new PdfTranslationPreservation
        {
            Page = target.Page,
            Text = sourceText,
            Action = "preserved",
            Reason = "section heading containing a technical label"
        });
    }
}

internal sealed class PdfTranslationStageReport
{
    public string Provider { get; init; } = string.Empty;
    public int TranslatedParagraphs { get; set; }
    public int BypassedParagraphs { get; set; }
    public List<PdfTranslationPreservation> PreservedTechnicalLabels { get; } = new();
    public List<string> Failures { get; } = new();
}
