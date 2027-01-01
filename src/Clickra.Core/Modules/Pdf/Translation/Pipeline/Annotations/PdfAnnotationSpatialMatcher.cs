using System;
using System.Collections.Generic;
using System.Linq;
using Clickra.Core.Modules.Pdf.Shared.Layout;
using Clickra.Core.Modules.Pdf.Translation.Model;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfAnnotationSpatialMatcher
{
    public static int ScoreAnnotationParagraph(
        PdfParagraph para,
        List<PdfLetter> overlappingLetters,
        double annotCenterX,
        double annotCenterY)
    {
        int score = overlappingLetters.Count;
        bool centerInside = annotCenterX >= para.X0 && annotCenterX <= para.X1 &&
                            annotCenterY >= para.Y0 && annotCenterY <= para.Y1;
        if (centerInside) score += 1000;
        if (para.IsBypassed || para.IsCode) score += 2000;
        if (!para.IsBypassed && !para.IsCode && overlappingLetters.Count <= 4) score -= 300;
        return score;
    }

    public static List<RenderedChar>? PickOccurrenceBySpatialPosition(
        List<List<RenderedChar>> occurrences,
        double targetPdfX,
        double targetPdfY,
        int occurrenceIdx,
        bool preferVerticalAlignment = false)
    {
        if (occurrences.Count == 1) return occurrences[0];

        int bestIdx = 0;
        double minDist = double.MaxValue;
        for (int i = 0; i < occurrences.Count; i++)
        {
            double dist = GetOccurrenceCenterDistance(
                occurrences[i], targetPdfX, targetPdfY, preferVerticalAlignment);
            if (dist < minDist)
            {
                minDist = dist;
                bestIdx = i;
            }
        }

        // Translation can change line breaks enough that the original
        // geometric anchor is no longer close to the matching text. When
        // the source occurrence ordinal is known, it is the stable
        // identity of a citation/figure reference and must win over a
        // stale spatial distance.
        if (occurrenceIdx >= 0 && occurrenceIdx < occurrences.Count)
        {
            double occurrenceDist = GetOccurrenceCenterDistance(
                occurrences[occurrenceIdx], targetPdfX, targetPdfY, preferVerticalAlignment);
            if (occurrenceDist <= minDist * 2.0)
            {
                bestIdx = occurrenceIdx;
            }
        }

        return occurrences[bestIdx];
    }

    public static List<RenderedChar>? MapRenderedCharsBySpatialPosition(
        List<RenderedChar> cleanRendered,
        double targetPdfX,
        double targetPdfY,
        double relWidth,
        double paraWidth)
    {
        if (cleanRendered.Count == 0) return null;

        double targetWidth = Math.Max(8.0, paraWidth * Math.Max(relWidth, 0.02));
        if (relWidth < 0.08)
        {
            targetWidth = Math.Min(targetWidth, 14.0);
        }
        double bestLineY = cleanRendered
            .OrderBy(rc => Math.Abs(((rc.Bottom + rc.Top) / 2.0) - targetPdfY))
            .Select(rc => (rc.Bottom + rc.Top) / 2.0)
            .First();
        double lineTolerance = 4.0;

        var lineChars = cleanRendered
            .Where(rc => Math.Abs(((rc.Bottom + rc.Top) / 2.0) - bestLineY) <= lineTolerance)
            .ToList();

        List<RenderedChar>? best = null;
        double minDist = double.MaxValue;
        for (int start = 0; start < lineChars.Count; start++)
        {
            var run = TakeWidth(lineChars, start, targetWidth);
            double dx = run.Average(rc => (rc.Left + rc.Right) / 2.0) - targetPdfX;
            double dy = run.Average(rc => (rc.Bottom + rc.Top) / 2.0) - targetPdfY;
            double dist = dx * dx + dy * dy;
            if (dist < minDist)
            {
                minDist = dist;
                best = run;
            }
        }
        return best;
    }

    /// <summary>The characters from <paramref name="start"/> on that together fill the wanted width.</summary>
    private static List<RenderedChar> TakeWidth(List<RenderedChar> chars, int start, double width)
    {
        var run = new List<RenderedChar>();
        double used = 0;
        for (int i = start; i < chars.Count && used < width; i++)
        {
            run.Add(chars[i]);
            used += chars[i].Right - chars[i].Left;
        }
        return run;
    }

    private static double GetOccurrenceCenterDistance(
        List<RenderedChar> occurrence,
        double targetPdfX,
        double targetPdfY,
        bool preferVerticalAlignment = false)
    {
        double cx = occurrence.Average(rc => (rc.Left + rc.Right) / 2.0);
        double cy = occurrence.Average(rc => (rc.Bottom + rc.Top) / 2.0);
        double dx = cx - targetPdfX;
        double dy = cy - targetPdfY;
        if (preferVerticalAlignment)
        {
            return Math.Abs(dy) * 4.0 + Math.Abs(dx);
        }
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
