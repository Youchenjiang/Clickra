using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing;

/// <summary>
/// Tells pages that are one flat picture from pages with their own text. Invisible text over a scan does not count as
/// text: it comes from an earlier recognition and only its picture is what the reader sees.
/// </summary>
internal static class ScannedPageDetector
{
    private const double PictureShare = 0.8;

    public static bool IsScanned(PageContent page)
    {
        if (page.Items.OfType<GlyphItem>().Any(glyph => !string.IsNullOrWhiteSpace(glyph.Text)))
            return false;
        // A picture in a format that cannot be read, such as a fax scan: PDFium can still draw it.
        if (page.Issues.Contains(ReadingIssue.ImageSkipped))
            return true;
        double covered = page.Items.OfType<PictureItem>().Sum(picture => VisibleArea(picture, page));
        return covered > PictureShare * page.Width * page.Height;
    }

    private static double VisibleArea(PictureItem picture, PageContent page)
    {
        RectD bounds = RectD.Around(
            [picture.Origin, picture.Origin + picture.XAxis, picture.Origin + picture.YAxis, picture.Origin + picture.XAxis + picture.YAxis]);
        double width = Math.Min(bounds.X1, page.Width) - Math.Max(bounds.X0, 0);
        double height = Math.Min(bounds.Y1, page.Height) - Math.Max(bounds.Y0, 0);
        return Math.Max(width, 0) * Math.Max(height, 0);
    }
}
