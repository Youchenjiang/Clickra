using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Geometry;
using UglyToad.PdfPig.Graphics;
using UglyToad.PdfPig.Graphics.Colors;
using UglyToad.PdfPig.Graphics.Core;
using UglyToad.PdfPig.Graphics.Operations;
using UglyToad.PdfPig.Parser;
using UglyToad.PdfPig.PdfFonts;
using UglyToad.PdfPig.Tokenization.Scanner;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.XObjects;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>Follows the drawing instructions of a page and keeps every visible glyph, path and picture in order.</summary>
internal sealed class PageItemCollector : BaseStreamProcessor<PageContent>
{
    private readonly PageContent _page;
    private readonly List<PageItem> _items = [];
    private readonly GlyphReader _glyphs;
    private readonly PaintReader _paints;
    private readonly LayerRanges _layers;
    private readonly PathBuilder _path = new();
    private readonly Stack<ClipArea?> _outerClips = new();
    private readonly Stack<double> _groupAlphas = new([1.0]);

    private ClipArea? _clip;
    private FillingRule? _pendingClip;

    public PageItemCollector( // skipcq: CS-R1138 — the base class of PdfPig fixes the parameter order.
        int pageNumber,
        IResourceStore resourceStore,
        IPdfTokenScanner pdfScanner,
        IPageContentParser pageContentParser,
        ILookupFilterProvider filterProvider,
        CropBox cropBox,
        UserSpaceUnit userSpaceUnit,
        PageRotationDegrees rotation,
        in TransformationMatrix initialMatrix,
        ParsingOptions parsingOptions)
        : base(pageNumber, resourceStore, pdfScanner, pageContentParser, filterProvider, cropBox, userSpaceUnit,
            rotation, initialMatrix, parsingOptions)
    {
        _page = new PageContent(cropBox.Bounds.Width, cropBox.Bounds.Height, _items, new LayerRanges(pdfScanner));
        _layers = _page.Layers;
        _paints = new PaintReader(initialMatrix, ToPage);
        _glyphs = new GlyphReader(_items, ToPage);
    }

    private double GroupAlpha => _groupAlphas.Peek();

    public override PageContent Process(int pageNumberCurrent, IReadOnlyList<IGraphicsStateOperation> operations)
    {
        PageNumber = pageNumberCurrent;
        ProcessOperations(operations);
        _glyphs.Finish();
        return _page;
    }

    private PointD ToPage(PdfPoint point) => new(point.X, _page.Height - point.Y);

    private PointD ToPage(double x, double y) => ToPage(CurrentTransformationMatrix.Transform(new PdfPoint(x, y)));

    public override void PushState()
    {
        base.PushState();
        _outerClips.Push(_clip);
    }

    public override void PopState()
    {
        if (StackSize > 1 && _outerClips.TryPop(out ClipArea? outer))
            _clip = outer;
        base.PopState();
    }

    protected override void ProcessFormXObject(StreamToken formStream, NameToken xObjectName)
    {
        _layers.BeginObject(formStream.StreamDictionary, _items.Count);

        // A transparency group starts at full opacity inside, then fades as a whole.
        bool isGroup = formStream.StreamDictionary.ContainsKey(NameToken.Group);
        _groupAlphas.Push(isGroup ? GroupAlpha * GetCurrentState().AlphaConstantNonStroking : GroupAlpha);
        base.ProcessFormXObject(formStream, xObjectName);
        _groupAlphas.Pop();
        _layers.End(_items.Count);
    }

    public override void RenderGlyph( // skipcq: CS-R1138 — the base class of PdfPig fixes the parameter order.
        IFont font,
        CurrentGraphicsState currentState,
        double fontSize,
        double pointSize,
        int code,
        string unicode,
        long currentOffset,
        in TransformationMatrix renderingMatrix,
        in TransformationMatrix textMatrix,
        in TransformationMatrix transformationMatrix,
        CharacterBoundingBox characterBoundingBox)
    {
        TextRenderingMode mode = currentState.FontState.TextRenderingMode;
        if (mode is TextRenderingMode.Neither or TextRenderingMode.NeitherClip)
            return;

        bool strokeOnly = mode is TextRenderingMode.Stroke or TextRenderingMode.StrokeClip;
        InkColor color = strokeOnly
            ? _paints.ReadColor(currentState.CurrentStrokingColor, currentState.AlphaConstantStroking * GroupAlpha)
            : _paints.ReadColor(currentState.CurrentNonStrokingColor, currentState.AlphaConstantNonStroking * GroupAlpha);
        if (color.IsInvisible)
            return;

        TransformationMatrix toPage = renderingMatrix.Multiply(textMatrix).Multiply(transformationMatrix);
        bool thickened = mode is TextRenderingMode.FillThenStroke or TextRenderingMode.FillThenStrokeClip &&
                         currentState.LineWidth > 0.015 * Math.Abs(fontSize);
        _glyphs.Add(new GlyphReader.RawGlyph(font, code, characterBoundingBox.Width, toPage, color, thickened, _clip));
    }

    protected override void RenderXObjectImage(XObjectContentRecord xObjectContentRecord)
    {
        _layers.BeginObject(xObjectContentRecord.Stream.StreamDictionary, _items.Count);
        try
        {
            AddPicture(XObjectFactory.ReadImage(xObjectContentRecord, PdfScanner, FilterProvider, ResourceStore));
        }
        catch (Exception ex) when (ex is not OperationCanceledException) // skipcq: CS-R1008
        {
            // One broken picture must not stop the page; the caller tells the user.
            _page.Issues.Add(ReadingIssue.ImageSkipped);
        }
        _layers.End(_items.Count);
    }

    protected override void RenderInlineImage(InlineImage inlineImage) => AddPicture(inlineImage);

    private void AddPicture(IPdfImage image)
    {
        CurrentGraphicsState state = GetCurrentState();
        double alpha = state.AlphaConstantNonStroking * GroupAlpha;
        InkColor stencil = image.IsImageMask
            ? _paints.ReadColor(state.CurrentNonStrokingColor, alpha)
            : new InkColor(0, 0, 0, alpha);
        if (stencil.IsInvisible)
            return;
        PointD topLeft = ToPage(0, 1);
        _items.Add(new PictureItem(
            _items.Count,
            image,
            JpegData.Read(image, FilterProvider, PdfScanner),
            JpegData.Read(image.MaskImage, FilterProvider, PdfScanner),
            topLeft,
            ToPage(1, 1) - topLeft,
            ToPage(0, 0) - topLeft,
            stencil,
            _clip));
    }

    public override void BeginSubpath() => _path.Break();

    public override PdfPoint? CloseSubpath()
    {
        _path.Close();
        return CurrentPosition;
    }

    public override void MoveTo(double x, double y)
    {
        CurrentPosition = CurrentTransformationMatrix.Transform(new PdfPoint(x, y));
        _path.MoveTo(ToPage(CurrentPosition));
    }

    public override void LineTo(double x, double y)
    {
        CurrentPosition = CurrentTransformationMatrix.Transform(new PdfPoint(x, y));
        _path.LineTo(ToPage(CurrentPosition));
    }

    public override void BezierCurveTo(double x2, double y2, double x3, double y3)
    {
        PointD start = _path.CurrentPoint ?? ToPage(CurrentPosition);
        CurrentPosition = CurrentTransformationMatrix.Transform(new PdfPoint(x3, y3));
        _path.CurveTo(start, ToPage(x2, y2), ToPage(CurrentPosition));
    }

    public override void BezierCurveTo(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        CurrentPosition = CurrentTransformationMatrix.Transform(new PdfPoint(x3, y3));
        _path.CurveTo(ToPage(x1, y1), ToPage(x2, y2), ToPage(CurrentPosition));
    }

    public override void Rectangle(double x, double y, double width, double height)
    {
        _path.MoveTo(ToPage(x, y));
        _path.LineTo(ToPage(x + width, y));
        _path.LineTo(ToPage(x + width, y + height));
        _path.LineTo(ToPage(x, y + height));
        _path.Close();
        CurrentPosition = CurrentTransformationMatrix.Transform(new PdfPoint(x, y));
    }

    public override void StrokePath(bool close) => Paint(close, null, true);

    public override void FillPath(FillingRule fillingRule, bool close) => Paint(close, fillingRule, false);

    public override void FillStrokePath(FillingRule fillingRule, bool close) => Paint(close, fillingRule, true);

    public override void EndPath() => Paint(false, null, false);

    public override void ClosePath() => EndPath();

    private void Paint(bool close, FillingRule? fillRule, bool stroke)
    {
        if (close)
            _path.Close();
        IReadOnlyList<OutlinePath> outlines = _path.TakeAll();
        if (outlines.Count > 0 && (fillRule.HasValue || stroke))
            AddPath(outlines, fillRule, stroke);

        // The clip takes effect only after the path that sets it has been painted.
        if (_pendingClip is { } clipRule)
            NarrowClip(outlines, clipRule);
        _pendingClip = null;
    }

    private void AddPath(IReadOnlyList<OutlinePath> outlines, FillingRule? fillRule, bool stroke)
    {
        CurrentGraphicsState state = GetCurrentState();
        FillPaint? fill = fillRule.HasValue
            ? _paints.ReadFill(state.CurrentNonStrokingColor, state.AlphaConstantNonStroking * GroupAlpha)
            : null;
        StrokePaint? line = stroke ? _paints.ReadStroke(state, GroupAlpha) : null;
        if (fill is not null || line is not null)
            _items.Add(new PathItem(_items.Count, outlines, fillRule == FillingRule.EvenOdd, fill, line, _clip));
    }

    public override void ModifyClippingIntersect(FillingRule clippingRule) => _pendingClip = clippingRule;

    protected override void ClipToRectangle(PdfRectangle rectangle, FillingRule clippingRule)
    {
        PointD[] corners =
        [
            ToPage(rectangle.Left, rectangle.Bottom),
            ToPage(rectangle.Right, rectangle.Bottom),
            ToPage(rectangle.Right, rectangle.Top),
            ToPage(rectangle.Left, rectangle.Top),
        ];
        NarrowClip([OutlinePath.FromRing(corners)], clippingRule);
    }

    private void NarrowClip(IReadOnlyList<OutlinePath> outlines, FillingRule rule)
    {
        PolygonRegion region = PolygonRegion.FromContours(
            outlines.Select(outline => outline.Flatten()).ToArray(), rule == FillingRule.EvenOdd);
        if (region.IsRectangle && region.Bounds.Contains(_page.Bounds, 0.5))
            return;

        PolygonRegion open = region.OpenAtPageEdges(_page.Bounds);
        ClipArea next = region.IsRectangle ? new ClipArea(open, open, null) : new ClipArea(region, open, outlines);
        _clip = _clip?.Narrow(next) ?? next;
    }

    public override void BeginMarkedContent(
        NameToken name, NameToken? propertyDictionaryName, DictionaryToken? properties)
    {
        if (propertyDictionaryName is not null)
            properties = ResourceStore.GetMarkedContentPropertiesDictionary(propertyDictionaryName) ?? properties;
        _layers.Begin(name, properties, _items.Count);
        _glyphs.BeginMarkedText(PdfText.Read(properties, NameToken.ActualText, PdfScanner));
    }

    public override void EndMarkedContent()
    {
        _layers.End(_items.Count);
        _glyphs.EndMarkedText();
    }

    public override void PaintShading(NameToken shadingName)
    {
        double alpha = GetCurrentState().AlphaConstantNonStroking * GroupAlpha;
        FillPaint? fill = _paints.ReadShading(
            ResourceStore.GetShading(shadingName), CurrentTransformationMatrix, alpha);
        if (fill is null)
            return;
        PolygonRegion area = _clip?.Visible.Intersect(PolygonRegion.FromRect(_page.Bounds))
                             ?? PolygonRegion.FromRect(_page.Bounds);
        if (!area.IsEmpty)
            _items.Add(new PathItem(
                _items.Count, area.Rings.Select(OutlinePath.FromRing).ToArray(), true, fill, null, null));
    }
}
