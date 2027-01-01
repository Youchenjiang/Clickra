using System;
using System.Collections.Generic;
using System.Linq;
using Clickra.Core.Modules.Pdf.Shared.Layout;
using Clickra.Core.Modules.Pdf.Translation.Model;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

public static class PdfAnnotationTextMatcher
{
    public static int ScoreAnnotationParagraph(
        PdfParagraph para,
        List<PdfLetter> overlappingLetters,
        double annotCenterX,
        double annotCenterY)
    {
        return PdfAnnotationSpatialMatcher.ScoreAnnotationParagraph(
            para,
            overlappingLetters,
            annotCenterX,
            annotCenterY);
    }

    /// <summary>Finds the drawn characters a link of the source paragraph belongs to after translation.</summary>
    public static List<RenderedChar>? FindAnnotationCharacters(
        List<RenderedChar> renderedChars,
        ParagraphAnnotationInfo annotation,
        PdfParagraph para)
    {
        if (renderedChars == null || renderedChars.Count == 0) return null;

        var cleanRendered = renderedChars.Where(rc => !char.IsWhiteSpace(rc.Character)).ToList();
        if (cleanRendered.Count == 0) return null;

        var target = new AnnotationTarget(
            para.X0 + annotation.RelCenterX * para.Width,
            para.Y0 + annotation.RelCenterY * para.Height,
            annotation.OccurrenceIndex,
            annotation.FigureOccurrenceIndex >= 0 ? annotation.FigureOccurrenceIndex : annotation.OccurrenceIndex);

        return FindFigureNumber(cleanRendered, annotation.Text, target) ??
            FindSearchPattern(cleanRendered, annotation.Text, target) ??
            FindSectionNumeral(cleanRendered, annotation.Text, target) ??
            FindNearTarget(cleanRendered, target, annotation.RelWidth, para.Width);
    }

    /// <summary>Where the link sat in the source, and which of several equal texts it was.</summary>
    private readonly record struct AnnotationTarget(double X, double Y, int Occurrence, int FigureOccurrence);

    private static List<RenderedChar>? FindFigureNumber(
        List<RenderedChar> chars, string searchText, AnnotationTarget target)
    {
        string digits = new string(searchText.Where(char.IsDigit).ToArray());
        if (digits.Length is 0 or > 2) return null;

        var figures = PdfAnnotationOccurrenceFinder.FindFigureRefOccurrences(
            chars, digits, includeClosingParen: searchText.Contains(')'));
        if (figures.Count > 0) return PickNearest(figures, target, target.FigureOccurrence);
        if (digits.Length != 1) return null;

        var looseFigures = PdfAnnotationOccurrenceFinder.FindLooseFigureDigitOccurrences(chars, digits);
        if (looseFigures.Count > 0) return PickNearest(looseFigures, target, target.FigureOccurrence);

        var numbers = PdfAnnotationOccurrenceFinder.FindTextOccurrences(chars, digits);
        return numbers.Count > 0 ? PickNearest(numbers, target, target.Occurrence) : null;
    }

    private static List<RenderedChar>? FindSearchPattern(
        List<RenderedChar> chars, string searchText, AnnotationTarget target)
    {
        foreach (string pattern in PdfAnnotationPatternBuilder.BuildAnnotationSearchPatterns(searchText))
        {
            var occurrences = PdfAnnotationOccurrenceFinder.FindTextOccurrences(chars, pattern);
            if (occurrences.Count > 0)
            {
                return PickNearest(
                    occurrences, target, target.Occurrence, PdfAnnotationPatternBuilder.PrefersVerticalAlignment(pattern));
            }
        }
        return null;
    }

    private static List<RenderedChar>? FindSectionNumeral(
        List<RenderedChar> chars, string searchText, AnnotationTarget target)
    {
        string roman = PdfAnnotationPatternBuilder.ExtractRomanSectionNumeral(searchText);
        var occurrences = PdfAnnotationOccurrenceFinder.FindSectionRomanOccurrences(chars, roman);
        return occurrences.Count > 0 ? PickNearest(occurrences, target, target.Occurrence) : null;
    }

    private static List<RenderedChar>? FindNearTarget(
        List<RenderedChar> chars, AnnotationTarget target, double relWidth, double paraWidth)
    {
        var nearest = PdfAnnotationSpatialMatcher.MapRenderedCharsBySpatialPosition(
            chars, target.X, target.Y, relWidth, paraWidth);
        if (nearest == null || nearest.Count == 0) return null;

        double dx = nearest.Average(rc => (rc.Left + rc.Right) / 2.0) - target.X;
        double dy = nearest.Average(rc => (rc.Bottom + rc.Top) / 2.0) - target.Y;
        return Math.Sqrt(dx * dx + dy * dy) <= Math.Max(24.0, paraWidth * 0.15) ? nearest : null;
    }

    private static List<RenderedChar>? PickNearest(
        List<List<RenderedChar>> occurrences, AnnotationTarget target, int occurrenceIndex, bool preferVertical = true) =>
        PdfAnnotationSpatialMatcher.PickOccurrenceBySpatialPosition(
            occurrences, target.X, target.Y, occurrenceIndex, preferVertical);

    public static string NormalizeAnnotationSearchText(string raw)
    {
        return PdfAnnotationPatternBuilder.NormalizeAnnotationSearchText(raw);
    }
}
