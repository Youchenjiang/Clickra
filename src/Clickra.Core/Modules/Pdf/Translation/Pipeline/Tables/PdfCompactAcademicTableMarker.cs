using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.Translation.Model;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfCompactAcademicTableMarker
{
    public static void Mark(
        List<PdfParagraph> pageList,
        double pageWidth,
        Func<PdfParagraph, bool> isFigureTableCaption,
        Func<PdfParagraph, bool> isHeading,
        Func<PdfParagraph, bool> isAppendixSectionHeading)
    {
        var captions = pageList.Where(para =>
            Regex.IsMatch(
                para.TextWithPlaceholders.Trim(),
                @"^TABLE\s+[IVXLCDM]+\s*$",
                RegexOptions.IgnoreCase,
                TimeSpan.FromSeconds(1)))
            .ToList();

        foreach (var caption in captions)
        {
            foreach (var para in pageList)
            {
                if (!IsBelowCaption(para, caption, pageWidth)) continue;
                if (isFigureTableCaption(para) || isHeading(para) || isAppendixSectionHeading(para)) continue;

                para.IsDiagram = false;
                para.IsGrayPromptContent = false;
                para.IsCode = false;
                para.IsTable = true;
                para.IsBypassed = true;
            }
        }
    }

    private static bool IsBelowCaption(PdfParagraph para, PdfParagraph caption, double pageWidth)
    {
        if (ReferenceEquals(para, caption)) return false;

        bool captionInLeftColumn = caption.X0 + caption.Width / 2 < pageWidth / 2;
        bool paraInLeftColumn = para.X0 + para.Width / 2 < pageWidth / 2;
        return paraInLeftColumn == captionInLeftColumn &&
               para.Y1 <= caption.Y0 - 15 && para.Y0 >= caption.Y0 - 115;
    }
}
