using UglyToad.PdfPig.Core;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>PDF files count from the bottom of the page. Here everything is counted from the top.</summary>
internal static class PageGeometry
{
    public static Box ToBox(PdfRectangle rectangle, double pageHeight)
    {
        PdfPoint[] corners = [rectangle.TopLeft, rectangle.TopRight, rectangle.BottomLeft, rectangle.BottomRight];
        double left = double.MaxValue, right = double.MinValue, low = double.MaxValue, high = double.MinValue;
        foreach (PdfPoint corner in corners)
        {
            (left, right) = (Math.Min(left, corner.X), Math.Max(right, corner.X));
            (low, high) = (Math.Min(low, corner.Y), Math.Max(high, corner.Y));
        }
        return new Box(left, pageHeight - high, right, pageHeight - low);
    }
}
