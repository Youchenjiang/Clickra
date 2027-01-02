using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing;

/// <summary>Reads the pages of a PDF and finds out what is on them.</summary>
internal static class PdfLayoutReader
{
    /// <param name="onPage">Hears the number of each page that was read and how many there are.</param>
    public static List<PageLayout> Read(PdfObjectReader reader, Action<int, int>? onPage = null, CancellationToken cancellationToken = default)
    {
        var pages = new List<PageObjects>();
        for (int number = 1; number <= reader.PageCount; number++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pages.Add(reader.Read(number));
            onPage?.Invoke(number, reader.PageCount);
        }

        List<Columns> columns = ColumnFinder.ForPages(pages.ConvertAll(ColumnFinder.FindStretches), pages.ConvertAll(page => page.Width));
        List<List<TextLine>> lines = pages.Select((page, index) => LineBuilder.Build(page.Glyphs, columns[index])).ToList();
        PageFurniture.Remove(lines, pages.ConvertAll(page => page.Height));
        PageFurniture.RemoveDrawings(pages);
        return pages.Select((page, index) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return PageAnalyzer.Analyze(page, columns[index], lines[index]);
        }).ToList();
    }
}
