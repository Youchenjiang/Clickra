using System;
using System.Collections.Generic;
using System.Linq;
using Clickra.Core.Modules.Pdf.Translation.Model;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Graphics;
using UglyToad.PdfPig.Graphics.Colors;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfGrayPromptRegionBuilder
{
    /// <summary>Shaded vector rects that wrap gray System Message / Prompt / Example boxes (either column).</summary>
    public static List<TableMaskRegion> GetGrayPromptShadedRegions(
        IReadOnlyList<TableMaskRegion> diagramRegions, double pageWidth,
        IReadOnlyList<PdfParagraph>? pageList = null)
    {
        var result = new List<TableMaskRegion>();
        if (pageList == null || ContainsWorkDivision(pageList)) return result;

        double center = pageWidth / 2.0;
        double maxColWidth = pageWidth * 0.52;
        foreach (var r in diagramRegions)
        {
            double h = r.Y1 - r.Y0;
            if (h < 70 || h > 320 || !ContainsPromptTitle(r, pageList)) continue;

            // Merged workflow + gray-box paths (e.g. PentestAgent p6): split by column.
            TableMaskRegion[] parts = r.X1 - r.X0 > maxColWidth
                ?
                [
                    new TableMaskRegion(r.X0, r.Y0, Math.Min(r.X1, center - 5), r.Y1),
                    new TableMaskRegion(Math.Max(r.X0, center + 5), r.Y0, r.X1, r.Y1)
                ]
                : [r];
            result.AddRange(parts.Where(part => part.X1 - part.X0 >= 180 && part.X1 - part.X0 <= maxColWidth));
        }
        return result;
    }

    private static bool ContainsWorkDivision(IReadOnlyList<PdfParagraph> pageList) =>
        pageList.Any(p => p.TextWithPlaceholders.Contains("WORK DIVISION", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A diagram bounding box is not evidence of a gray prompt.
    /// Workflow figures (for example ASTER Figure 3) often have
    /// the same column-sized geometry.  Only treat it as a shaded
    /// prompt region when a prompt title is actually present; real
    /// gray fills are detected separately by GetGrayVectorFillRegions.
    /// </summary>
    private static bool ContainsPromptTitle(TableMaskRegion region, IReadOnlyList<PdfParagraph> pageList) =>
        pageList.Any(p =>
            PdfGrayPromptClassifier.IsGrayPromptBoxParagraph(p) &&
            PdfGrayPromptGeometry.ParagraphCenterInsideAnyRegion(p, [region]));

    /// <summary>Union of vector gray boxes, gray path fills, and clustered gray-prompt paragraph bboxes.</summary>
    public static List<TableMaskRegion> BuildEffectiveGrayMaskRegions(
        Page pigPage,
        IReadOnlyList<TableMaskRegion> diagramMaskRegions,
        IReadOnlyList<PdfParagraph> pageList,
        double pageWidth,
        Func<PdfParagraph, IReadOnlyList<TableMaskRegion>, bool> paragraphCenterInsideAnyRegion)
    {
        if (ContainsWorkDivision(pageList)) return new List<TableMaskRegion>();

        var combined = new List<TableMaskRegion>();
        combined.AddRange(GetGrayPromptShadedRegions(diagramMaskRegions, pageWidth, pageList));
        combined.AddRange(GetGrayVectorFillRegions(pigPage));
        combined.AddRange(BuildGrayPromptBoxUnionRegions(pageList, pageWidth));
        combined = MergeOverlappingGrayRegions(combined, pageWidth);
        return FilterSpuriousEffectiveGrayRegions(combined, pageList, paragraphCenterInsideAnyRegion);
    }

    /// <summary>Drop vector gray boxes that sit on translatable body prose without any gray-prompt paragraph inside.</summary>
    public static List<TableMaskRegion> FilterSpuriousEffectiveGrayRegions(
        List<TableMaskRegion> regions,
        IReadOnlyList<PdfParagraph> pageList,
        Func<PdfParagraph, IReadOnlyList<TableMaskRegion>, bool> paragraphCenterInsideAnyRegion)
    {
        if (regions.Count == 0) return regions;
        var filtered = new List<TableMaskRegion>();
        foreach (var region in regions)
        {
            bool hasGrayPrompt = pageList.Any(p =>
            {
                return (p.IsGrayPromptContent || PdfGrayPromptClassifier.IsGrayPromptCodeParagraph(p)) &&
                       paragraphCenterInsideAnyRegion(p, new[] { region });
            });
            if (hasGrayPrompt)
            {
                filtered.Add(region);
                continue;
            }
            bool overlapsBodyProse = pageList.Any(p =>
                !p.IsBypassed &&
                !p.IsGrayPromptContent &&
                !PdfGrayPromptClassifier.IsGrayPromptCodeParagraph(p) &&
                (PdfParagraphRoleClassifier.IsTranslatableBodyProse(p) ||
                 PdfParagraphSemanticClassifier.IsHeadingParagraph(p) ||
                 PdfParagraphRoleClassifier.IsTranslatableCalloutProse(p)) &&
                paragraphCenterInsideAnyRegion(p, new[] { region }));
            if (!overlapsBodyProse)
                filtered.Add(region);
        }
        return filtered;
    }

    /// <summary>Detect light-gray filled vector rectangles (prompt box backgrounds).</summary>
    public static List<TableMaskRegion> GetGrayVectorFillRegions(Page pigPage)
    {
        var result = new List<TableMaskRegion>();
        try
        {
            foreach (var path in pigPage.Paths)
            {
                var rectOpt = path.GetBoundingRectangle();
                if (!rectOpt.HasValue) continue;
                var b = rectOpt.Value;
                if (b.Width < 50 || b.Height < 20) continue;
                if (b.Width > pigPage.Width * 0.92 || b.Height > pigPage.Height * 0.92) continue;

                bool grayFill = TryGetPathGrayFill(path, out double r, out double g, out double blue) &&
                                IsLightGrayRgb(r, g, blue);
                if (!grayFill) continue;
                result.Add(new TableMaskRegion(b.Left, b.Bottom, b.Right, b.Top));
            }
        }
        catch (Exception ex)
        {
            PdfTranslationFallbackLog.Skipped("Using the gray boxes found before the page's drawing data failed", ex);
        }
        return result;
    }

    public static bool TryGetPathGrayFill(PdfPath path, out double r, out double g, out double b)
    {
        r = g = b = 0;
        return path.IsFilled && path.FillColor != null && TryExtractRgb(path.FillColor, out r, out g, out b);
    }

    public static bool TryExtractRgb(IColor color, out double r, out double g, out double b)
    {
        r = g = b = 0;
        if (color is not RGBColor rgb) return false;

        r = rgb.R; g = rgb.G; b = rgb.B;
        return true;
    }

    public static bool IsLightGrayRgb(double r, double g, double b)
    {
        if (r > 1.5) { r /= 255.0; g /= 255.0; b /= 255.0; }
        return r >= 0.68 && r <= 0.96 && g >= 0.68 && g <= 0.96 && b >= 0.68 && b <= 0.98 &&
               Math.Abs(r - g) < 0.1 && Math.Abs(g - b) < 0.1;
    }

    /// <summary>Merge flagged gray-prompt paragraphs into contiguous box bboxes per column.</summary>
    public static List<TableMaskRegion> BuildGrayPromptBoxUnionRegions(
        IReadOnlyList<PdfParagraph> paragraphs, double pageWidth)
    {
        double center = pageWidth / 2.0;
        var grayParas = paragraphs
            .Where(p => p.IsGrayPromptContent || PdfGrayPromptClassifier.IsGrayPromptCodeParagraph(p))
            .ToList();
        if (grayParas.Count == 0) return new List<TableMaskRegion>();

        var result = new List<TableMaskRegion>();
        foreach (bool leftCol in new[] { true, false })
        {
            var colParas = grayParas
                .Where(p => leftCol
                    ? (p.X0 + p.X1) / 2.0 < center - 5
                    : (p.X0 + p.X1) / 2.0 > center + 5)
                .OrderByDescending(p => p.Y1)
                .ToList();
            if (colParas.Count == 0) continue;

            var cluster = new List<PdfParagraph> { colParas[0] };
            for (int i = 1; i < colParas.Count; i++)
            {
                var prev = cluster[^1];
                var curr = colParas[i];
                double gap = prev.Y0 - curr.Y1;
                if (gap > 55)
                {
                    result.Add(UnionParagraphBboxes(cluster, 4.0));
                    cluster = new List<PdfParagraph>();
                }
                cluster.Add(curr);
            }
            result.Add(UnionParagraphBboxes(cluster, 4.0));
        }
        return result;
    }

    public static TableMaskRegion UnionParagraphBboxes(IReadOnlyList<PdfParagraph> paras, double pad)
    {
        return new TableMaskRegion(
            paras.Min(p => p.X0) - pad,
            paras.Min(p => p.Y0) - pad,
            paras.Max(p => p.X1) + pad,
            paras.Max(p => p.Y1) + pad);
    }

    public static List<TableMaskRegion> MergeOverlappingGrayRegions(
        List<TableMaskRegion> rawBounds, double pageWidth = 0)
    {
        if (rawBounds.Count <= 1) return rawBounds;

        double center = pageWidth / 2.0;
        bool IsInLeftColumn(TableMaskRegion region) =>
            pageWidth <= 0 || (region.X0 + region.X1) / 2.0 < center - 5;

        var merged = new List<TableMaskRegion>();
        var remaining = rawBounds.ToList();
        while (remaining.Count > 0)
        {
            var region = remaining[0];
            remaining.RemoveAt(0);
            bool leftColumn = IsInLeftColumn(region);

            int FindNeighbor() => remaining.FindIndex(o => IsInLeftColumn(o) == leftColumn && AreClose(region, o));

            for (int next = FindNeighbor(); next >= 0; next = FindNeighbor())
            {
                region = Union(region, remaining[next]);
                remaining.RemoveAt(next);
            }
            merged.Add(region);
        }
        return merged;
    }

    private static bool AreClose(TableMaskRegion a, TableMaskRegion b) =>
        b.X0 <= a.X1 + 12 && b.X1 >= a.X0 - 12 &&
        b.Y0 <= a.Y1 + 12 && b.Y1 >= a.Y0 - 12;

    private static TableMaskRegion Union(TableMaskRegion a, TableMaskRegion b) =>
        new(Math.Min(a.X0, b.X0), Math.Min(a.Y0, b.Y0), Math.Max(a.X1, b.X1), Math.Max(a.Y1, b.Y1));

    public static List<TableMaskRegion> ExpandGrayShadedRegions(
        IReadOnlyList<TableMaskRegion> grayRegions, double inset = 3.0)
    {
        return grayRegions
            .Select(r => new TableMaskRegion(r.X0 - inset, r.Y0 - inset, r.X1 + inset, r.Y1 + inset))
            .ToList();
    }

    /// <summary>Union bbox of flagged gray-prompt paragraphs (covers p7 workflow pages without vector gray rects).</summary>
    public static List<TableMaskRegion> BuildGrayPromptParagraphMaskRegions(
        IReadOnlyList<PdfParagraph> paragraphs, double pad = 2.0)
    {
        var regions = new List<TableMaskRegion>();
        foreach (var para in paragraphs)
        {
            if (!para.IsGrayPromptContent && !PdfGrayPromptClassifier.IsGrayPromptCodeParagraph(para)) continue;
            regions.Add(new TableMaskRegion(
                para.X0 - pad, para.Y0 - pad, para.X1 + pad, para.Y1 + pad));
        }
        return regions;
    }

    public static List<TableMaskRegion> CombineGrayMaskRegions(
        IReadOnlyList<TableMaskRegion> shadedRegions,
        IReadOnlyList<TableMaskRegion> paragraphRegions)
    {
        var combined = new List<TableMaskRegion>();
        if (shadedRegions.Count > 0) combined.AddRange(shadedRegions);
        if (paragraphRegions.Count > 0) combined.AddRange(paragraphRegions);
        return combined;
    }
}
