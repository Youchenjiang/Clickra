using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing;

/// <summary>Writes the objects of a normal PDF page onto a slide, from back to front.</summary>
internal static class PageConverter
{
    public static void Convert(PageContent page, SlideBuilder slide, FontSubstitution fonts)
    {
        List<TextBlock> blocks = TextAssembler.GroupBlocks(TextAssembler.BuildLines(page.Items.OfType<GlyphItem>()));
        foreach (GlyphItem glyph in page.Items.OfType<GlyphItem>())
            fonts.Note(glyph.Font.Family, glyph.Text);

        IEnumerable<(int Sequence, Action Write)> texts = blocks.Select(block =>
            (block.Sequence, (Action)(() => TextBoxWriter.Write(slide, block, fonts))));
        IEnumerable<(int Sequence, Action Write)> drawings = page.Items.Where(item => item is not GlyphItem).Select(item =>
            (item.Sequence, (Action)(() => Write(slide, item, page))));
        foreach (var entry in texts.Concat(drawings).OrderBy(entry => entry.Sequence))
            entry.Write();
    }

    private static void Write(SlideBuilder slide, PageItem item, PageContent page)
    {
        if (item is PathItem path)
            ShapeWriter.Write(slide, path, page.Bounds);
        else if (item is PictureItem picture && !PictureWriter.Write(slide, picture))
            page.Issues.Add(ReadingIssue.ImageSkipped);
    }
}
