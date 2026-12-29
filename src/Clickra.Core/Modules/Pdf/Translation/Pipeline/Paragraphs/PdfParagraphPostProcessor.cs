using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.Translation.Model;
using Clickra.Core.Modules.Pdf.Translation.Pipeline.TextProcessing;
using Clickra.Core.Modules.Pdf.Translation.Translation;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfParagraphPostProcessor
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    public static void MergeVerticallyAdjacentParagraphs(
        List<PdfParagraph> paragraphs,
        Func<PdfParagraph, bool> isHeadingParagraph)
    {
        // A merged paragraph is taller, so the pairs are looked up again from the top of the page.
        bool merged;
        do
        {
            merged = TryMergeOneVerticalPair(paragraphs, isHeadingParagraph);
        }
        while (merged);
    }

    private static bool TryMergeOneVerticalPair(
        List<PdfParagraph> paragraphs, Func<PdfParagraph, bool> isHeadingParagraph)
    {
        // Sort by Y1 descending (top to bottom on the page)
        var sorted = paragraphs.OrderByDescending(p => p.Y1).ToList();
        for (int i = 0; i < sorted.Count - 1; i++)
        {
            var upper = sorted[i];
            if (!CanStartVerticalMerge(upper, isHeadingParagraph)) continue;

            var lower = sorted.Skip(i + 1).FirstOrDefault(candidate => CanMergeVerticalPair(upper, candidate));
            if (lower == null) continue;

            upper.MergeWith(lower);
            paragraphs.Remove(lower);
            return true;
        }
        return false;
    }

    private static bool CanStartVerticalMerge(PdfParagraph paragraph, Func<PdfParagraph, bool> isHeadingParagraph)
    {
        if (paragraph.IsBypassed || string.IsNullOrWhiteSpace(paragraph.TextWithPlaceholders) ||
            isHeadingParagraph(paragraph)) return false;

        string text = paragraph.TextWithPlaceholders.Trim();
        return !text.EndsWith('.') && !text.EndsWith('?') && !text.EndsWith('!') &&
               !text.EndsWith(':') && !text.EndsWith('。') && !text.EndsWith('」') &&
               !text.EndsWith('"');
    }

    private static bool CanMergeVerticalPair(PdfParagraph upper, PdfParagraph lower)
    {
        if (lower.IsBypassed || string.IsNullOrWhiteSpace(lower.TextWithPlaceholders)) return false;

        double minWidth = Math.Min(upper.Width, lower.Width);
        if (minWidth <= 0) return false;
        double overlap = Math.Min(upper.X1, lower.X1) - Math.Max(upper.X0, lower.X0);
        if (overlap / minWidth <= 0.6) return false;

        // Tight gap prevents merging ordinary adjacent paragraphs.
        double gap = upper.Y0 - lower.Y1;
        if (gap > 6 || gap < -10) return false;
        if (PdfParagraphBlockMerger.StartsNewParagraphOrSection(lower.TextWithPlaceholders)) return false;

        bool upperIsReferenceOrList = ReferenceSectionDetector.IsReferenceParagraph(upper) ||
                                      PdfParagraphBlockMerger.StartsNewParagraphOrSection(upper.TextWithPlaceholders);
        bool lowerIsReferenceOrList = ReferenceSectionDetector.IsReferenceParagraph(lower) ||
                                      PdfParagraphBlockMerger.StartsNewParagraphOrSection(lower.TextWithPlaceholders);
        return upperIsReferenceOrList || lowerIsReferenceOrList;
    }

    /// <summary>
    /// Joins visual line fragments that Docstrum split at a wrapped line's
    /// right edge.  Acknowledgement text and running-header continuations
    /// are ordinary paragraphs, not separate paragraphs; leaving each
    /// line as an independent translation unit makes the renderer apply
    /// the height reflow (and its fallback font size) independently.
    /// </summary>
    public static void MergeWrappedLineFragments(
        List<PdfParagraph> paragraphs,
        Func<PdfParagraph, bool> isHeadingParagraph,
        double pageHeight)
    {
        if (paragraphs.Count <= 1) return;

        bool mergedAny = true;
        while (mergedAny)
        {
            mergedAny = false;
            var sorted = paragraphs.OrderByDescending(p => p.Y1).ToList();
            foreach (var upper in sorted)
            {
                // Pages are two-column; choose the nearest lower fragment
                // in the same visual column rather than the next global
                // item (which is often a right-column reference).
                var lower = sorted
                    .Where(candidate => candidate != upper && candidate.Y1 <= upper.Y0 + 1.0)
                    .OrderByDescending(candidate => candidate.Y1)
                    .FirstOrDefault(candidate => CanMergeWrappedFragment(
                        upper, candidate, isHeadingParagraph, pageHeight));
                if (lower == null) continue;

                upper.MergeWith(lower);
                paragraphs.Remove(lower);
                mergedAny = true;
                break;
            }
        }
    }

    /// <summary>
    /// Rejoins a technical identifier that PdfPig split across two visual
    /// lines (for example <c>Cop-</c> + <c>peliaSim</c>). The mixed-case or
    /// digit shape is the safety signal: ordinary compounds such as
    /// <c>long-</c> + <c>term</c> retain their meaningful hyphen.
    /// </summary>
    public static void MergeHyphenatedTechnicalLineFragments(
        List<PdfParagraph> paragraphs,
        Func<PdfParagraph, bool> isHeadingParagraph,
        double pageHeight)
    {
        if (paragraphs.Count <= 1) return;

        bool mergedAny = true;
        while (mergedAny)
        {
            mergedAny = false;
            var sorted = paragraphs.OrderByDescending(paragraph => paragraph.Y1).ToList();
            foreach (PdfParagraph upper in sorted)
            {
                PdfParagraph? lower = sorted
                    .Where(candidate => candidate != upper && candidate.Y1 <= upper.Y0 + 1.0)
                    .OrderByDescending(candidate => candidate.Y1)
                    .FirstOrDefault(candidate => CanMergeHyphenatedTechnicalFragment(
                        upper,
                        candidate,
                        isHeadingParagraph,
                        pageHeight));
                if (lower == null) continue;

                upper.TextWithPlaceholders = RemoveTerminalLineBreakHyphen(upper.TextWithPlaceholders);
                upper.TranslationTextWithStyles = RemoveTerminalLineBreakHyphen(
                    upper.TranslationTextWithStyles);
                upper.MergeWith(lower, string.Empty);
                paragraphs.Remove(lower);
                mergedAny = true;
                break;
            }
        }
    }

    private static bool CanMergeHyphenatedTechnicalFragment(
        PdfParagraph upper,
        PdfParagraph lower,
        Func<PdfParagraph, bool> isHeadingParagraph,
        double pageHeight)
    {
        if (IsProtectedHyphenatedPair(upper, lower, isHeadingParagraph))
            return false;
        if (!HasMatchingHyphenatedColumn(upper, lower, pageHeight))
            return false;

        double gap = upper.Y0 - lower.Y1;
        if (gap < -1.0 || gap > 8.0)
            return false;

        Match upperFragment = Regex.Match(
            upper.TextWithPlaceholders.Trim(),
            @"(?<fragment>[A-Za-z][A-Za-z0-9]{1,})-$",
            RegexOptions.None,
            RegexTimeout);
        Match lowerFragment = Regex.Match(
            lower.TextWithPlaceholders.TrimStart(),
            @"^(?<fragment>[a-z][A-Za-z0-9]{1,})",
            RegexOptions.None,
            RegexTimeout);
        if (!upperFragment.Success || !lowerFragment.Success)
            return false;

        string combined = upperFragment.Groups["fragment"].Value +
                          lowerFragment.Groups["fragment"].Value;
        return TranslationSourcePreservationClassifier.IsHighConfidenceTechnicalLabel(combined);
    }

    private static bool IsProtectedHyphenatedPair(
        PdfParagraph upper,
        PdfParagraph lower,
        Func<PdfParagraph, bool> isHeadingParagraph)
    {
        if (upper.IsBypassed || lower.IsBypassed || upper.IsTable || lower.IsTable ||
            upper.IsDiagram || lower.IsDiagram || upper.IsCode || lower.IsCode ||
            upper.IsGrayPromptContent || lower.IsGrayPromptContent ||
            string.IsNullOrWhiteSpace(upper.TextWithPlaceholders) ||
            string.IsNullOrWhiteSpace(lower.TextWithPlaceholders))
            return true;

        // The lower fragment can end in a colon and therefore resemble a
        // label heading. Its lowercase lexical continuation is evaluated
        // after this guard and is the stronger signal for this one path.
        return isHeadingParagraph(upper) ||
               PdfParagraphRoleClassifier.IsFigureTableCaptionParagraph(upper) ||
               PdfParagraphRoleClassifier.IsFigureTableCaptionParagraph(lower) ||
               PdfParagraphBlockMerger.StartsNewParagraphOrSection(upper.TextWithPlaceholders);
    }

    private static bool HasMatchingHyphenatedColumn(
        PdfParagraph upper,
        PdfParagraph lower,
        double pageHeight)
    {
        if (PdfParagraphRoleClassifier.IsRunningHeaderOrFooter(upper, pageHeight) !=
            PdfParagraphRoleClassifier.IsRunningHeaderOrFooter(lower, pageHeight))
            return false;

        double minimumWidth = Math.Min(upper.Width, lower.Width);
        if (minimumWidth <= 0 || Math.Abs(upper.X0 - lower.X0) > 12.0)
            return false;

        double overlap = Math.Min(upper.X1, lower.X1) - Math.Max(upper.X0, lower.X0);
        return overlap / minimumWidth >= 0.8;
    }

    private static bool HasMatchingColumn(PdfParagraph upper, PdfParagraph lower, double pageHeight)
    {
        if (PdfParagraphRoleClassifier.IsRunningHeaderOrFooter(upper, pageHeight) !=
            PdfParagraphRoleClassifier.IsRunningHeaderOrFooter(lower, pageHeight))
            return false;

        double centerUpper = (upper.X0 + upper.X1) / 2.0;
        double centerLower = (lower.X0 + lower.X1) / 2.0;
        return Math.Abs(upper.X0 - lower.X0) <= 12.0 &&
               Math.Abs(centerUpper - centerLower) <=
               Math.Max(24.0, Math.Min(upper.Width, lower.Width) * 0.25);
    }

    private static string RemoveTerminalLineBreakHyphen(string value) =>
        Regex.Replace(
            value,
            @"-(?=(?:\{/b\})?\s*$)",
            string.Empty,
            RegexOptions.None,
            RegexTimeout);

    private static bool CanMergeWrappedFragment(
        PdfParagraph upper,
        PdfParagraph lower,
        Func<PdfParagraph, bool> isHeadingParagraph,
        double pageHeight)
    {
        if (IsProtectedOrHeading(upper, lower, isHeadingParagraph))
            return false;

        if (!HasMatchingColumnAndTypography(upper, lower, pageHeight))
            return false;

        double gap = upper.Y0 - lower.Y1;
        if (gap < -1.0 || gap > 8.0)
            return false;

        string upperText = upper.TextWithPlaceholders.Trim();
        return !upperText.EndsWith('.') && !upperText.EndsWith('?') && !upperText.EndsWith('!') &&
               !upperText.EndsWith(':') && !upperText.EndsWith('。') && !upperText.EndsWith('」') &&
               !upperText.EndsWith('"');
    }

    private static bool IsProtectedOrHeading(PdfParagraph upper, PdfParagraph lower, Func<PdfParagraph, bool> isHeadingParagraph)
    {
        if (upper.IsBypassed || lower.IsBypassed || upper.IsTable || lower.IsTable ||
            upper.IsDiagram || lower.IsDiagram || upper.IsCode || lower.IsCode ||
            upper.IsGrayPromptContent || lower.IsGrayPromptContent ||
            string.IsNullOrWhiteSpace(upper.TextWithPlaceholders) ||
            string.IsNullOrWhiteSpace(lower.TextWithPlaceholders))
            return true;

        return isHeadingParagraph(upper) || isHeadingParagraph(lower) ||
               PdfParagraphRoleClassifier.IsFigureTableCaptionParagraph(upper) ||
               PdfParagraphRoleClassifier.IsFigureTableCaptionParagraph(lower) ||
               PdfParagraphBlockMerger.StartsNewParagraphOrSection(upper.TextWithPlaceholders) ||
               PdfParagraphBlockMerger.StartsNewParagraphOrSection(lower.TextWithPlaceholders);
    }

    private static bool HasMatchingColumnAndTypography(PdfParagraph upper, PdfParagraph lower, double pageHeight)
    {
        if (!HasMatchingColumn(upper, lower, pageHeight))
            return false;

        double upperFont = upper.SourceVisualFontSize > 0 ? upper.SourceVisualFontSize : upper.AverageFontSize;
        double lowerFont = lower.SourceVisualFontSize > 0 ? lower.SourceVisualFontSize : lower.AverageFontSize;
        return upperFont > 0 && lowerFont > 0 && Math.Abs(upperFont - lowerFont) <= 0.75;
    }
}
