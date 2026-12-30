using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using UglyToad.PdfPig;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>Opens a PDF and reads its pages as lists of drawn objects.</summary>
internal sealed class PdfPageReader : IDisposable
{
    private readonly PdfDocument _document;
    private readonly IReadOnlySet<string> _hiddenLayers;

    public PdfPageReader(string path)
    {
        _document = PdfDocument.Open(path, new ParsingOptions { SkipMissingFonts = true, UseLenientParsing = true });
        _document.AddPageFactory<PageContent, PageContentFactory>();
        _hiddenLayers = LayerRanges.ReadHiddenNames(_document);
    }

    public int PageCount => _document.NumberOfPages;

    /// <summary>Reads a page (counted from 1) without hidden layers and without anything outside the page.</summary>
    public PageContent Read(int pageNumber)
    {
        PageContent page = _document.GetPage<PageContent>(pageNumber);
        PageItem[] visible = page.Items
            .Where((item, index) => !page.Layers.IsHidden(index, _hiddenLayers) && IsVisible(item, page.Bounds))
            .ToArray();
        return page with { Items = visible };
    }

    public void Dispose() => _document.Dispose();

    private static bool IsVisible(PageItem item, RectD page) => item switch
    {
        GlyphItem { Text.Length: 0 } => false,
        GlyphItem glyph => Reaches(page, [glyph.Origin, glyph.Origin + glyph.Direction * glyph.Advance], glyph.Size),
        PathItem path => Reaches(page, path.Outlines.SelectMany(outline => outline.Flatten()), path.Stroke?.Width ?? 0),
        PictureItem picture => Reaches(
            page,
            [
                picture.Origin,
                picture.Origin + picture.XAxis,
                picture.Origin + picture.YAxis,
                picture.Origin + picture.XAxis + picture.YAxis,
            ],
            0),
        _ => true,
    };

    private static bool Reaches(RectD page, IEnumerable<PointD> points, double margin)
    {
        RectD bounds = RectD.Around(points);
        return bounds.X0 - margin < page.X1 && bounds.X1 + margin > page.X0 &&
               bounds.Y0 - margin < page.Y1 && bounds.Y1 + margin > page.Y0;
    }
}
