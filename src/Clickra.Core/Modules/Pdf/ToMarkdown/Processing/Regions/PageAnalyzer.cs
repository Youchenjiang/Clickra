using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Sorts out what on a page is text, a figure, a table, program code or a formula.</summary>
internal sealed class PageAnalyzer
{
    private const double SmallestPicture = 24;
    private const double HalfPage = 0.5;
    private const int FewestLetters = 20;
    private const int ManyDrawings = 100;
    private const double WholePicture = 0.85;

    private readonly PageObjects _page;
    private readonly Columns _columns;
    private readonly List<TextLine> _lines;
    private readonly List<Caption> _captions;
    private readonly List<PageBlock> _blocks = [];
    private readonly List<Box> _used = [];

    private PageAnalyzer(PageObjects page, Columns columns, List<TextLine> lines)
    {
        (_page, _columns, _lines) = (page, columns, lines);
        foreach (TextLine line in lines.Where(line => line.Text.Contains('√', StringComparison.Ordinal)))
            line.Rules = page.Rules.FindAll(rule => rule.IsHorizontal && line.Bounds.Grow(0, 3).Holds(rule.Box));
        _captions = CaptionFinder.Find(lines, page.Rules);
    }

    public static PageLayout Analyze(PageObjects page, Columns columns, List<TextLine> lines) => new PageAnalyzer(page, columns, lines).Analyze();

    private PageLayout Analyze()
    {
        if (IsScanned())
        {
            double dots = _page.Pictures.Select(picture => picture.DotsPerInch).DefaultIfEmpty(0).Max();
            return new PageLayout(_page, _columns, [new PictureBlock(PictureKind.Page, _page.Area, _page.Area, null, dots, _page.Pictures.Count > 0, _page.Area, 0)], true);
        }
        foreach (Caption caption in _captions.FindAll(caption => caption.Kind is CaptionKind.Algorithm or CaptionKind.Listing)) AddCode(caption);
        var tables = new TableFinder(_page, _columns, _lines, _captions);
        foreach (Caption caption in _captions.FindAll(caption => caption.Kind == CaptionKind.Table)) AddTable(tables, caption);
        AddFigures();
        foreach (Box area in tables.FindWithoutCaption(_used)) AddTable(area);
        AddOtherPictures();
        foreach (Caption caption in _captions.FindAll(StandsBesideText))
        {
            _blocks.Add(new CaptionBlock(caption, caption.Bounds, caption.Column));
            _lines.RemoveAll(caption.Lines.Contains);
        }
        foreach (List<TextLine> code in CodeFinder.FindWithoutCaption(_lines)) AddCode(code, null);
        List<PageBlock> formulas = new FormulaFinder(_page, _columns).Take(_lines);
        _blocks.AddRange(formulas);
        _blocks.AddRange(InlineFractions.Join(_lines, _page.Rules).Select(line => new LineBlock(line)));
        return new PageLayout(_page, _columns, _blocks);
    }

    /// <summary>A caption whose figure was not found, with lines of the text at the same height.</summary>
    private bool StandsBesideText(Caption caption) => caption.Kind is CaptionKind.Figure or CaptionKind.Table && caption.Lines.TrueForAll(_lines.Contains) && _lines.Exists(line =>
        line.Column == caption.Column && !caption.Lines.Contains(line) && line.Bounds.SharedHeight(caption.Bounds) > 0 && line.Bounds.SharedWidth(caption.Bounds) < 0);

    /// <summary>A page without text is a scan, or its letters were turned into drawings.</summary>
    private bool IsScanned()
    {
        if (_page.Glyphs.Count >= FewestLetters) return false;
        double covered = _page.Pictures.Sum(picture => picture.Box.Area);
        return covered > HalfPage * _page.Area.Area || _page.Glyphs.Count == 0 && _page.Drawings.Count > ManyDrawings;
    }

    private void AddCode(Caption caption)
    {
        List<TextLine> lines = new CodeFinder(_page, _columns).FindLines(caption, _lines);
        if (lines.Count > 0) AddCode(lines, caption);
    }

    private void AddCode(List<TextLine> lines, Caption? caption)
    {
        bool isCode = lines.Where(line => line.IsFixed).Sum(line => line.Glyphs.Count) > lines.Sum(line => line.Glyphs.Count) / 2;
        string text = isCode ? CodeReader.ReadCode(lines) : CodeReader.ReadAlgorithm(lines, _page.Rules);
        Box area = Box.Around(lines.Select(line => line.Bounds));
        Box bounds = caption is null ? area : area.Join(caption.Bounds);
        _blocks.Add(new CodeBlock(text, caption, bounds, FindColumn(bounds)));
        Use(area, lines, caption);
    }

    private void AddTable(TableFinder finder, Caption caption)
    {
        if (finder.Find(caption) is not { } area || _used.Exists(area.Overlaps)) return;
        Box bounds = area.Join(caption.Bounds);
        int column = FindColumn(bounds);
        PageBlock block = TableReader.Read(area, _page, caption, bounds, column) as PageBlock ?? CreatePicture(area, caption);
        _blocks.Add(block);
        Use(area, _lines.FindAll(line => area.HoldsCenterOf(line.Bounds)), caption);
    }

    private void AddTable(Box area)
    {
        if (TableReader.Read(area, _page, null, area, FindColumn(area)) is not { } table) return;
        _blocks.Add(table);
        Use(area, _lines.FindAll(line => area.HoldsCenterOf(line.Bounds)), null);
    }

    private void AddFigures()
    {
        List<Caption> figures = _captions.FindAll(caption => caption.Kind == CaptionKind.Figure);
        List<Caption> without = _captions.FindAll(caption => caption.Kind == CaptionKind.Table && !_blocks.Exists(block => HasCaption(block, caption)));
        var finder = new FigureFinder(WithoutUsed(), _columns, _lines, _captions);
        foreach (Caption caption in figures.Concat(without))
        {
            if (finder.Find(caption) is not { } area || _used.Exists(used => used.SharedHeight(area) > 5 && used.SharedWidth(area) > 5)) continue;
            _blocks.Add(CreatePicture(area, caption));
            Use(area, _lines.FindAll(line => area.HoldsCenterOf(line.Bounds) && !_captions.Exists(other => other.Lines.Contains(line))), caption);
        }
    }

    private static bool HasCaption(PageBlock block, Caption caption) => block switch
    {
        TableBlock table => ReferenceEquals(table.Caption, caption),
        PictureBlock picture => ReferenceEquals(picture.Caption, caption),
        _ => false
    };

    /// <summary>The lines of tables and algorithms are not part of a figure beside them.</summary>
    private PageObjects WithoutUsed() => _page with
    {
        Drawings = _page.Drawings.FindAll(drawing => !_used.Exists(used => used.Grow(2, 4).Holds(drawing))),
        Pictures = _page.Pictures.FindAll(picture => !_used.Exists(used => used.Grow(2, 4).Holds(picture.Box)))
    };

    private PictureBlock CreatePicture(Box area, Caption? caption)
    {
        List<PagePicture> inside = _page.Pictures.FindAll(picture => picture.Box.Overlaps(area));
        double dots = inside.Count == 0 ? 0 : inside.Max(picture => picture.DotsPerInch);
        bool isPhoto = inside.Exists(picture => picture.Box.Limit(area).Area > WholePicture * area.Area);
        Box bounds = caption is null ? area : area.Join(caption.Bounds);
        PictureKind kind = caption?.Kind switch
        {
            CaptionKind.Table => PictureKind.Table,
            null => PictureKind.Picture,
            _ => PictureKind.Figure
        };
        return new PictureBlock(kind, area, _page.Area, caption, dots, isPhoto, bounds, FindColumn(bounds));
    }

    /// <summary>Pictures without a caption. Small ones are icons.</summary>
    private void AddOtherPictures()
    {
        foreach (PagePicture picture in _page.Pictures)
        {
            bool isIcon = picture.Box.Width < SmallestPicture || picture.Box.Height < SmallestPicture;
            bool isBehindText = _lines.Count(line => picture.Box.HoldsCenterOf(line.Bounds)) > 3;
            if (isIcon || isBehindText || _used.Exists(picture.Box.Overlaps)) continue;
            _blocks.Add(CreatePicture(picture.Box, null));
            Use(picture.Box, _lines.FindAll(line => picture.Box.HoldsCenterOf(line.Bounds)), null);
        }
    }

    private void Use(Box area, List<TextLine> lines, Caption? caption)
    {
        _used.Add(area);
        _lines.RemoveAll(line => lines.Contains(line) || caption is not null && caption.Lines.Contains(line));
    }

    private int FindColumn(Box box) => _columns.Find(box.Left, box.Right);
}
