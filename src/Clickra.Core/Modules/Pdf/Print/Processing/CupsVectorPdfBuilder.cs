using System;
using System.Collections.Generic;
using Clickra.Core.Modules.Pdf.Print.Application;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Clickra.Core.Modules.Pdf.Print.Processing;

/// <summary>
/// Generates a vector layout PDF directly from <see cref="PrintLayoutPlanner"/> sheets
/// using <see cref="XPdfForm"/> so source PDF vector graphics and text are preserved without rasterization.
/// </summary>
internal static class CupsVectorPdfBuilder
{
    public static void Build(
        string sourcePdfPath,
        IReadOnlyList<PrintSheet> sheets,
        float portraitWidthPt,
        float portraitHeightPt,
        PrintPdfOptions options,
        string outputPdfPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePdfPath);
        ArgumentNullException.ThrowIfNull(sheets);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPdfPath);

        using var outDoc = new PdfDocument();
        using var xForm = XPdfForm.FromFile(sourcePdfPath);
        var borderPen = options.PageBorder && options.PagesPerSheet >= 2
            ? new XPen(XColor.FromArgb(180, 180, 180), 0.5)
            : null;

        foreach (PrintSheet sheet in sheets)
        {
            RenderSheetToPage(outDoc, xForm, sheet, portraitWidthPt, portraitHeightPt, borderPen);
        }

        outDoc.Save(outputPdfPath);
    }

    private static void RenderSheetToPage(
        PdfDocument outDoc,
        XPdfForm xForm,
        PrintSheet sheet,
        float portraitWidthPt,
        float portraitHeightPt,
        XPen? borderPen)
    {
        double sheetW = sheet.Landscape ? portraitHeightPt : portraitWidthPt;
        double sheetH = sheet.Landscape ? portraitWidthPt : portraitHeightPt;

        PdfPage outPage = outDoc.AddPage();
        outPage.Width = XUnit.FromPoint(sheetW);
        outPage.Height = XUnit.FromPoint(sheetH);

        using XGraphics gfx = XGraphics.FromPdfPage(outPage);
        foreach (PrintCell cell in sheet.Cells)
        {
            if (cell.PageNumber < 1 || cell.PageNumber > xForm.PageCount)
            {
                continue;
            }

            xForm.PageNumber = cell.PageNumber;
            XGraphicsState state = gfx.Save();
            try
            {
                gfx.IntersectClip(new XRect(cell.Cell.X, cell.Cell.Y, cell.Cell.Width, cell.Cell.Height));
                gfx.DrawImage(xForm, new XRect(cell.Page.X, cell.Page.Y, cell.Page.Width, cell.Page.Height));
                if (borderPen is not null)
                {
                    gfx.DrawRectangle(borderPen, new XRect(cell.Page.X, cell.Page.Y, cell.Page.Width, cell.Page.Height));
                }
            }
            finally
            {
                gfx.Restore(state);
            }
        }
    }
}
