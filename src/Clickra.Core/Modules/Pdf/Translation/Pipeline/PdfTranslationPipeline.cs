using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.Shared.Layout;
using Clickra.Core.Modules.Pdf.Translation.Model;
using Clickra.Core.Modules.Pdf.Translation.Pipeline.TextProcessing;
using Clickra.Core.Modules.Pdf.Translation.Translation;
using PdfSharp.Pdf.IO;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

/// <summary>One PDF to translate: where it is, where the result goes, and which service does the work.</summary>
public sealed record PdfTranslationRequest(string InputPath, string OutputPath, string TargetLanguage)
{
    /// <summary>Language of progress and error messages.</summary>
    public string Language { get; init; } = ClickraSettings.DefaultEmpty;

    /// <summary>The service the caller picked; null uses the saved one.</summary>
    public TranslationEngineChoice? Engine { get; init; }
}

public static class PdfTranslationPipeline
{
    /// <summary>Structured paragraph flags after the translation layout pipeline for one page.</summary>
    public static TranslationPageDiagnostics AnalyzePageParagraphDiagnostics(string inputPath, int pageNum)
    {
        return PdfTranslationDiagnosticsAnalyzer.AnalyzePageParagraphDiagnostics(
            inputPath,
            pageNum,
            CreateDiagnosticsDependencies());
    }

    private static PdfTranslationDiagnosticsDependencies CreateDiagnosticsDependencies() => new()
    {
        BuildPageParagraphs = PdfPageParagraphBuilder.BuildPageParagraphs,
        ApplyReferencesSectionBypass = (pages, widths) =>
            PdfReferenceSectionBypasser.Apply(pages, widths, PdfPageReadingOrder.GetPageReadingOrder),
        BuildTableMaskRegions = PdfTableMaskPlanner.BuildTableMaskRegions,
        BuildProcessedDiagramMaskRegions = PdfDiagramMaskBuilder.BuildProcessedDiagramMaskRegions,
        GetEffectiveDiagramMaskRegions = PdfDiagramRegionGeometry.GetEffectiveDiagramMaskRegions,
        GetFigureClipRegions = PdfOverlayMaskPlanner.GetFigureClipRegions,
        GetGrayPromptShadedRegions = PdfGrayPromptRegionBuilder.GetGrayPromptShadedRegions,
        BuildEffectiveGrayMaskRegions = (page, diagrams, paragraphs, pageWidth) =>
            PdfGrayPromptRegionBuilder.BuildEffectiveGrayMaskRegions(
                page,
                diagrams,
                paragraphs,
                pageWidth,
                PdfGrayPromptGeometry.ParagraphCenterInsideAnyRegion),
        IsTranslatableBodyProse = PdfParagraphRoleClassifier.IsTranslatableBodyProse,
        IsTranslatableCalloutProse = PdfParagraphRoleClassifier.IsTranslatableCalloutProse,
        IsHeadingParagraph = PdfParagraphSemanticClassifier.IsHeadingParagraph,
        ParagraphOverlapsAnyTableMask = (x0, y0, x1, y1, regions) =>
            PdfTableMaskPlanner.ParagraphOverlapsAnyTableMask(x0, y0, x1, y1, regions),
        ShouldProtectDiagramRegionFromParagraph = PdfOverlayMaskPlanner.ShouldProtectDiagramRegionFromParagraph
    };

    public static void TranslatePdf(PdfTranslationRequest request, Action<int, int, string>? onProgress = null, CancellationToken cancellationToken = default)
    {
        string inputPath = request.InputPath;
        string targetLang = request.TargetLanguage;
        string language = request.Language;
        ClickraDebug.Clear();
        string finalOutputPath = Path.GetFullPath(request.OutputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(finalOutputPath) ?? ".");
        string partialOutputPath = finalOutputPath + ".partial";
        string healthPath = Path.Combine(
            Path.GetDirectoryName(finalOutputPath) ?? ".",
            Path.GetFileNameWithoutExtension(finalOutputPath) + "_health.json");
        PdfTranslationStageReport? stageReport = null;
        PdfTranslationLayoutSummary? layoutSummary = null;
        string providerName = string.Empty;
        int sourcePages = 0;

        UseClickraFonts();
        try
        {
            using var deadlineCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadlineCts.CancelAfter(TimeSpan.FromMinutes(10));
            CancellationToken operationToken = deadlineCts.Token;

            onProgress?.Invoke(10, 100, Localization.T("pdf_progress_analyzing", language));
            using var pigDoc = OpenPigDocument(inputPath);
            sourcePages = pigDoc.NumberOfPages;
            var pageParagraphs = new List<List<PdfParagraph>>();

            var pageWidths = new double[sourcePages];
            for (int p = 1; p <= sourcePages; p++)
            {
                operationToken.ThrowIfCancellationRequested();
                var page = pigDoc.GetPage(p);
                pageWidths[p - 1] = page.Width;
                pageParagraphs.Add(PdfPageParagraphBuilder.BuildPageParagraphs(page));
            }

            PdfReferenceSectionBypasser.Apply(pageParagraphs, pageWidths, PdfPageReadingOrder.GetPageReadingOrder);

            onProgress?.Invoke(30, 100, Localization.T("pdf_progress_translating", language));
            ITranslationEngine translator = TranslationEngineFactory.Create(request.Engine);
            providerName = translator.Name;
            stageReport = PdfParagraphTranslationStage.TranslatePages(
                pageParagraphs, translator, targetLang, language, onProgress, operationToken);

            if (System.IO.File.Exists(partialOutputPath)) System.IO.File.Delete(partialOutputPath);
            layoutSummary = PdfTranslatedPdfRebuilder.Rebuild(
                new PdfTranslationRebuildRequest(
                    inputPath,
                    partialOutputPath,
                    targetLang,
                    language,
                    pigDoc,
                    pageParagraphs),
                onProgress,
                operationToken);

            int outputPages = 0;
            using (var rebuiltDoc = PdfReader.Open(partialOutputPath, PdfDocumentOpenMode.Import))
            {
                outputPages = rebuiltDoc.PageCount;
            }

            var debugLines = ClickraDebug.GetLinesSnapshot();
            int renderEntries = debugLines.Count(line => line.Contains(" RENDER ", StringComparison.Ordinal));
            // LogRender uses invariant boolean formatting (True/False). Keep the
            // health report case-insensitive so a real guard clip cannot be
            // reported as zero merely because of casing.
            int guardClipEntries = debugLines.Count(line => line.Contains("guardClip=true", StringComparison.OrdinalIgnoreCase));
            int overflowEntries = debugLines.Count(line => line.Contains("overflow=true", StringComparison.OrdinalIgnoreCase));
            if (outputPages != sourcePages)
                throw new InvalidOperationException($"PDF page count changed from {sourcePages} to {outputPages}.");
            var layoutWarnings = CollectLayoutWarnings(layoutSummary, overflowEntries, guardClipEntries);

            var healthReport = new PdfTranslationHealthReport
            {
                InputPath = Path.GetFullPath(inputPath),
                OutputPath = finalOutputPath,
                Provider = stageReport.Provider,
                SourcePages = sourcePages,
                OutputPages = outputPages,
                TranslatedParagraphs = stageReport.TranslatedParagraphs,
                BypassedParagraphs = stageReport.BypassedParagraphs,
                RenderEntries = renderEntries,
                GuardClipEntries = guardClipEntries,
                OverflowEntries = overflowEntries,
                HeadingCount = layoutSummary.HeadingCount,
                MinimumHeadingFontRatio = layoutSummary.MinimumHeadingFontRatio,
                MaximumAlignmentAnchorShift = layoutSummary.MaximumAlignmentAnchorShift,
                MinimumBodyFontRatio = layoutSummary.MinimumBodyFontRatio,
                MaximumBodyFontRatio = layoutSummary.MaximumBodyFontRatio,
                MaximumBodyLineSpacingMultiplier = layoutSummary.MaximumBodyLineSpacingMultiplier,
                MaximumInterParagraphGap = layoutSummary.MaximumInterParagraphGap,
                MaximumFlowRegionResidualWhitespace = layoutSummary.MaximumFlowRegionResidualWhitespace,
                ShiftedParagraphCount = layoutSummary.ShiftedParagraphCount,
                FixedRegionCollisionCount = layoutSummary.FixedCollisionCount,
                BottomOverflowCount = layoutSummary.BottomOverflowCount,
                LayoutFailureReason = string.Join(" ", layoutWarnings),
                PreservedTechnicalLabels = stageReport.PreservedTechnicalLabels,
                TranslationFailures = stageReport.Failures,
                Succeeded = true
            };
            healthReport.Save(healthPath);
            System.IO.File.Move(partialOutputPath, finalOutputPath, overwrite: true);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            WriteFailureHealthReport(new FailureHealthReportConfig(
                healthPath, inputPath, finalOutputPath, sourcePages, stageReport, providerName,
                Localization.T("pdf_error_deadline", language), layoutSummary));
            throw new TimeoutException(Localization.T("pdf_error_deadline", language), ex);
        }
        catch (Exception ex)
        {
            // Keep the full stack in the health report so a deterministic
            // layout failure can be fixed from the artifact without asking
            // the user to reproduce it under a debugger.
            var planningFailure = ex as PdfLayoutPlanningException;
            WriteFailureHealthReport(new FailureHealthReportConfig(
                healthPath, inputPath, finalOutputPath, sourcePages, stageReport, providerName,
                ex.ToString(), layoutSummary, planningFailure?.FixedCollisionCount, planningFailure?.BottomOverflowCount));
            throw;
        }
        finally
        {
            if (System.IO.File.Exists(partialOutputPath))
            {
                try { System.IO.File.Delete(partialOutputPath); } catch (IOException) { /* Ignore transient cleanup error */ }
            }
        }
    }

    /// <summary>PDFsharp accepts a font resolver only once, before its first font is used.</summary>
    private static void UseClickraFonts()
    {
        if (PdfSharp.Fonts.GlobalFontSettings.FontResolver is ClickraFontResolver) return;
        try
        {
            PdfSharp.Fonts.GlobalFontSettings.FontResolver = new ClickraFontResolver();
        }
        catch (Exception ex)
        {
            PdfTranslationFallbackLog.Skipped("Using the fonts PDFsharp already has", ex);
        }
    }

    /// <summary>Collects human-readable layout warnings from the rebuilt document
    /// diagnostics, one entry per violated health threshold.</summary>
    private static List<string> CollectLayoutWarnings(PdfTranslationLayoutSummary layoutSummary, int overflowEntries, int guardClipEntries)
    {
        var warnings = new List<string>();
        if (overflowEntries > 0)
            warnings.Add($"PDF layout still has {overflowEntries} overflowing paragraph(s).");
        if (guardClipEntries > 0)
            warnings.Add($"PDF layout still uses {guardClipEntries} guard clip(s).");
        if (layoutSummary.BottomOverflowCount > 0)
            warnings.Add($"PDF layout has {layoutSummary.BottomOverflowCount} paragraph(s) below the page bottom.");
        if (layoutSummary.MinimumBodyFontRatio < PdfTranslationHealthReport.MinimumAllowedBodyFontRatio - 0.01)
            warnings.Add($"PDF body font ratio fell to {layoutSummary.MinimumBodyFontRatio:F3}; the minimum is {PdfTranslationHealthReport.MinimumAllowedBodyFontRatio:F2}.");
        if (layoutSummary.MaximumBodyFontRatio > PdfTranslationHealthReport.MaximumAllowedBodyFontRatio + 0.01)
            warnings.Add($"PDF body font ratio grew to {layoutSummary.MaximumBodyFontRatio:F3}; the maximum is {PdfTranslationHealthReport.MaximumAllowedBodyFontRatio:F2}.");
        if (layoutSummary.MaximumBodyLineSpacingMultiplier > PdfTranslationHealthReport.MaximumAllowedBodyLineSpacingMultiplier + 0.01)
            warnings.Add($"PDF body line spacing grew to {layoutSummary.MaximumBodyLineSpacingMultiplier:F3}; the maximum is {PdfTranslationHealthReport.MaximumAllowedBodyLineSpacingMultiplier:F2}.");
        if (layoutSummary.MaximumFlowRegionResidualWhitespace > PdfTranslationHealthReport.MaximumAllowedFlowRegionResidualWhitespace)
            warnings.Add($"PDF flow region retained {layoutSummary.MaximumFlowRegionResidualWhitespace:F1}pt of undistributed whitespace; the maximum is {PdfTranslationHealthReport.MaximumAllowedFlowRegionResidualWhitespace:F1}pt.");
        return warnings;
    }

    private readonly record struct FailureHealthReportConfig(
        string HealthPath,
        string InputPath,
        string OutputPath,
        int SourcePages,
        PdfTranslationStageReport? StageReport,
        string ProviderName,
        string Error,
        PdfTranslationLayoutSummary? LayoutSummary = null,
        int? FixedCollisionCount = null,
        int? BottomOverflowCount = null);

    private static void WriteFailureHealthReport(FailureHealthReportConfig cfg)
    {
        try
        {
            var debugLines = ClickraDebug.GetLinesSnapshot();
            new PdfTranslationHealthReport
            {
                InputPath = Path.GetFullPath(cfg.InputPath),
                OutputPath = cfg.OutputPath,
                Provider = cfg.StageReport?.Provider ?? cfg.ProviderName,
                SourcePages = cfg.SourcePages,
                OutputPages = 0,
                TranslatedParagraphs = cfg.StageReport?.TranslatedParagraphs ?? 0,
                BypassedParagraphs = cfg.StageReport?.BypassedParagraphs ?? 0,
                RenderEntries = debugLines.Count(line => line.Contains(" RENDER ", StringComparison.Ordinal)),
                GuardClipEntries = debugLines.Count(line => line.Contains("guardClip=true", StringComparison.OrdinalIgnoreCase)),
                OverflowEntries = debugLines.Count(line => line.Contains("overflow=true", StringComparison.OrdinalIgnoreCase)),
                HeadingCount = cfg.LayoutSummary?.HeadingCount ?? 0,
                MinimumHeadingFontRatio = cfg.LayoutSummary?.MinimumHeadingFontRatio ?? 1.0,
                MaximumAlignmentAnchorShift = cfg.LayoutSummary?.MaximumAlignmentAnchorShift ?? 0,
                MinimumBodyFontRatio = cfg.LayoutSummary?.MinimumBodyFontRatio ?? 1.0,
                MaximumBodyFontRatio = cfg.LayoutSummary?.MaximumBodyFontRatio ?? 1.0,
                MaximumBodyLineSpacingMultiplier = cfg.LayoutSummary?.MaximumBodyLineSpacingMultiplier ?? 0,
                MaximumInterParagraphGap = cfg.LayoutSummary?.MaximumInterParagraphGap ?? 0,
                MaximumFlowRegionResidualWhitespace = cfg.LayoutSummary?.MaximumFlowRegionResidualWhitespace ?? 0,
                ShiftedParagraphCount = cfg.LayoutSummary?.ShiftedParagraphCount ?? 0,
                FixedRegionCollisionCount = cfg.LayoutSummary?.FixedCollisionCount ?? cfg.FixedCollisionCount ?? 0,
                BottomOverflowCount = cfg.LayoutSummary?.BottomOverflowCount ?? cfg.BottomOverflowCount ?? 0,
                LayoutFailureReason = cfg.Error,
                PreservedTechnicalLabels = cfg.StageReport is null
                    ? Array.Empty<PdfTranslationPreservation>()
                    : cfg.StageReport.PreservedTechnicalLabels,
                TranslationFailures = new[] { cfg.Error },
                Succeeded = false
            }.Save(cfg.HealthPath);
        }
        catch (IOException)
        {
            // Ignore non-fatal diagnostic report write errors
        }
    }

    public static string PostProcessTranslation(string originalText, string translatedText, string targetLang) =>
        TranslationPostProcessor.PostProcessTranslation(originalText, translatedText, targetLang);

    private static UglyToad.PdfPig.PdfDocument OpenPigDocument(string inputPath)
    {
        try
        {
            return UglyToad.PdfPig.PdfDocument.Open(inputPath);
        }
        catch (UglyToad.PdfPig.Exceptions.PdfDocumentEncryptedException ex)
        {
            throw new PdfEncryptedException("PdfEncrypted", inputPath, innerException: ex);
        }
        catch (Exception ex) when (ex is not PdfEncryptedException && (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase)))
        {
            throw new PdfEncryptedException("PdfEncrypted", inputPath, innerException: ex);
        }
    }
}
