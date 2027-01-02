using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>Reads the pages of a PDF as text, lines and pictures with their places.</summary>
internal sealed class PdfObjectReader : IDisposable
{
    private const double PointsPerInch = 72;
    private const double SmallestPicture = 4;

    private readonly PdfDocument _document;

    public PdfObjectReader(string path) =>
        _document = PdfDocument.Open(path, new ParsingOptions { SkipMissingFonts = true, UseLenientParsing = true });

    public int PageCount => _document.NumberOfPages;

    public PageObjects Read(int number)
    {
        Page page = _document.GetPage(number);
        (List<Glyph> glyphs, List<Box> turned) = GlyphReader.Read(page);
        (List<Rule> rules, List<Box> drawings) = DrawingReader.Read(page);
        return new PageObjects(number, page.Width, page.Height, glyphs, turned, rules, drawings, ReadPictures(page));
    }

    public void Dispose() => _document.Dispose();

    private static List<PagePicture> ReadPictures(Page page)
    {
        var area = new Box(0, 0, page.Width, page.Height);
        var pictures = new List<PagePicture>();
        foreach (IPdfImage image in page.GetImages())
        {
            Box box = PageGeometry.ToBox(image.BoundingBox, page.Height);
            if (box.Width <= 0 || box.Height <= 0) continue;
            double dots = Math.Max(image.WidthInSamples / box.Width, image.HeightInSamples / box.Height) * PointsPerInch;
            Box visible = box.Limit(area);
            if (visible.Width >= SmallestPicture && visible.Height >= SmallestPicture) pictures.Add(new PagePicture(visible, dots));
        }
        return pictures;
    }
}
