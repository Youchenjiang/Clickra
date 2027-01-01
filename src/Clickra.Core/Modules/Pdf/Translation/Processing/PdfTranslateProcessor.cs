using System;
using System.Collections.Generic;
using System.Threading;
using Clickra.Core.Modules.Pdf.Shared.Layout;
using Clickra.Core.Modules.Pdf.Translation.Model;
using Clickra.Core.Modules.Pdf.Translation.Pipeline;
using Clickra.Core.Modules.Pdf.Translation.Pipeline.TextProcessing;
using Clickra.Core.Modules.Pdf.Translation.Translation;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.Translation.Processing;

public class PdfTranslateProcessor : SingleFileProcessorBase
{
    /// <summary>Holds the <see cref="TranslationEngineChoice"/> of this run; without it, the saved service is used.</summary>
    internal const string EngineChoiceKey = "translation_engine_choice";

    protected override string GetOutputSuffix() => "_translated.pdf";

    protected override void ProcessSingleFile(
        string fullPath,
        string targetOutputPath,
        int fileIndex,
        int totalFiles,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        string targetLang = "zh-TW";
        if (options?.TryGetValue("targetLang", out var langObj) == true &&
            langObj is string langStr &&
            !string.IsNullOrWhiteSpace(langStr))
        {
            targetLang = langStr;
        }
        PdfTranslationPipeline.TranslatePdf(
            new PdfTranslationRequest(fullPath, targetOutputPath, targetLang)
            {
                Language = ExecutionLocalizationOptions.ReadLanguage(options),
                Engine = options?.GetValueOrDefault(EngineChoiceKey) as TranslationEngineChoice
            },
            onProgress,
            cancellationToken);
    }

    public static TranslationPageDiagnostics AnalyzePageParagraphDiagnostics(string inputPath, int pageNum) =>
        PdfTranslationPipeline.AnalyzePageParagraphDiagnostics(inputPath, pageNum);

    public static string PostProcessTranslation(string originalText, string translatedText, string targetLang) =>
        PdfTranslationPipeline.PostProcessTranslation(originalText, translatedText, targetLang);

    public static string RemoveDuplicateFormulaLiterals(string text, IReadOnlyList<MathFormula> formulas) =>
        FormulaLiteralCleaner.RemoveDuplicateFormulaLiterals(text, formulas);

    public static bool StartsNewParagraphOrSection(string text) =>
        PdfParagraphBlockMerger.StartsNewParagraphOrSection(text);

    public static bool IsHeadingLine(UglyToad.PdfPig.DocumentLayoutAnalysis.TextLine line) =>
        PdfParagraphBlockMerger.IsHeadingLine(line);

    public static List<PdfParagraphBlockMerger.MergedBlock> GetMergedBlocks(
        IEnumerable<UglyToad.PdfPig.DocumentLayoutAnalysis.TextBlock> docstrumBlocks,
        double pageWidth,
        bool isTablePage = false) =>
        PdfParagraphBlockMerger.GetMergedBlocks(docstrumBlocks, pageWidth, isTablePage);
}
