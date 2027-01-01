using System;
using System.Collections.Generic;
using System.Linq;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Doc.Shared.Processing;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace Clickra.Core.Modules.Doc.MarkdownPdf.Processing;

public sealed partial class MarkdownToPdfProcessor
{
    /// <summary>
    /// Paper layout: body text in columns, and the title, wide tables and wide pictures across the page.
    /// Columns above a wide item end at the same height, as Word does at a continuous section break.
    /// </summary>
    private sealed partial class Renderer
    {
        private const int AcrossPage = -1;
        private const double ThickRulePoints = 1.5;
        private const double ThinRulePoints = 0.75;
        private const double PageNumberSizePoints = 9;
        private const double PageNumberBottomPoints = 36;
        private const double Tolerance = 0.01;

        // Where text goes now: the space between the margins, or one column of it.
        private double _left;
        private double _width;
        private double _bottom;
        private double _tableTextSize;

        // Column state. _column is AcrossPage while text uses the full width.
        private int _column = AcrossPage;
        private double _columnsTop;
        private double[] _columnEnds = [];
        private int _columnPage;
        private ColumnLimit? _limit;
        private bool _overflowed;

        /// <summary>Height at which the columns of one page end, so that they are equally long.</summary>
        private sealed record ColumnLimit(int Page, double Height);

        private double FullHeight => _page!.Height.Point - _marginTop - _marginBottom;

        private double RegionTop => _column == AcrossPage ? _marginTop : _columnsTop;

        private bool IsAtPaperTop => _template.Layout.Columns is not null && _y <= RegionTop + Tolerance;

        private double LargestListItemHeight =>
            _template.Layout.Columns is null ? FullHeight : _bodyLineHeight * 2;

        /// <summary>Lists and quotes are indented on both sides, except in a narrow column.</summary>
        private double RightInset(double indent) => _template.Layout.Columns is null ? indent : 0;

        /// <summary>Level-one headings below the title look like the other sections of a paper.</summary>
        private int SectionHeadingLevel(int level) => _template.Layout.Columns is null ? level : Math.Max(2, level);

        private void UseFullPage()
        {
            _left = _marginLeft;
            _width = _page!.Width.Point - _marginLeft - _marginRight;
            _bottom = _page.Height.Point - _marginBottom;
        }

        private void RenderPaper(MarkdownDocument document, MarkdownColumnLayout columns)
        {
            double columnWidth = columns.ColumnWidthPoints(_width);
            IReadOnlyList<MarkdownFlowItem> items = MarkdownPaperFlow.Plan(document, columns, columnWidth, MeasurePicture);
            int index = 0;
            while (index < items.Count)
            {
                List<MarkdownFlowItem> run = items.Skip(index).TakeWhile(item => item.AcrossPage == items[index].AcrossPage).ToList();
                index += run.Count;
                if (run[0].AcrossPage) RenderItems(run);
                else RenderInColumns(run, evenOut: index < items.Count);
            }
            DrawPageNumbers();
        }

        private void RenderInColumns(List<MarkdownFlowItem> run, bool evenOut)
        {
            if (_bottom - _y < _bodyLineHeight * 3) NewPage();
            double top = _y;
            StartColumns(top, evenOut ? FindEvenLimit(run, top) : null);
            RenderItems(run);
            double end = _columnEnds.Append(_y).Max();
            _column = AcrossPage;
            UseFullPage();
            _y = end;
        }

        private void StartColumns(double top, ColumnLimit? limit)
        {
            _limit = limit;
            _columnPage = 0;
            _columnsTop = top;
            _y = top;
            UseColumn(0);
        }

        private void StartColumnsOnNewPage()
        {
            _columnPage++;
            _columnsTop = _y;
            UseColumn(0);
        }

        private void UseColumn(int column)
        {
            MarkdownColumnLayout columns = _template.Layout.Columns!;
            UseFullPage();
            if (column == 0) _columnEnds = Enumerable.Repeat(_columnsTop, columns.Count).ToArray();
            _column = column;
            _width = columns.ColumnWidthPoints(_width);
            _left += column * (_width + columns.GapPoints);
            if (_limit is { } limit && limit.Page == _columnPage)
                _bottom = Math.Min(_bottom, _columnsTop + limit.Height);
        }

        /// <summary>Goes on in the next column, or on a new page after the last one.</summary>
        private void NextRegion()
        {
            if (_column == AcrossPage || _column + 1 >= _columnEnds.Length)
            {
                NewPage();
                return;
            }
            CloseQuoteBarsForPage();
            NoteColumnEnd();
            UseColumn(_column + 1);
            _y = _columnsTop;
            ContinueQuotes();
        }

        private void NoteColumnEnd()
        {
            if (_column == AcrossPage) return;
            _columnEnds[_column] = _y;
            // The gap below a table or picture may hang over the edge.
            if (_y > _bottom + _layout.SurroundingGapPoints + Tolerance) _overflowed = true;
        }

        private void EnsurePaperSpace(double requiredHeight)
        {
            while (_y + requiredHeight > _bottom + Tolerance)
            {
                if (!IsAtPaperTop)
                {
                    NextRegion();
                    continue;
                }
                bool usesWholePage = RegionTop <= _marginTop + Tolerance && _bottom >= _page!.Height.Point - _marginBottom - Tolerance;
                if (usesWholePage) return;
                NewPage();
            }
        }

        /// <summary>
        /// Finds the lowest height at which the text still ends on the same page, by laying it out on a page
        /// that is thrown away.
        /// </summary>
        private ColumnLimit? FindEvenLimit(List<MarkdownFlowItem> run, double top)
        {
            ColumnUse free = TryLayout(run, top, null);
            double pageTop = free.Page == 0 ? top : _marginTop;
            double fullHeight = _page!.Height.Point - _marginBottom - pageTop;
            double tooLow = Math.Max(free.UsedHeight / _template.Layout.Columns!.Count, _bodyLineHeight);
            if (Fits(tooLow)) return new ColumnLimit(free.Page, tooLow);

            double fits = fullHeight;
            while (fits - tooLow > _bodyLineHeight / 2)
            {
                double middle = (tooLow + fits) / 2;
                if (Fits(middle)) fits = middle;
                else tooLow = middle;
            }
            return fits < fullHeight ? new ColumnLimit(free.Page, fits) : null;

            bool Fits(double height)
            {
                _token.ThrowIfCancellationRequested();
                ColumnUse use = TryLayout(run, top, new ColumnLimit(free.Page, height));
                return use.Page == free.Page && !use.Overflowed;
            }
        }

        private sealed record ColumnUse(int Page, double UsedHeight, bool Overflowed);

        private ColumnUse TryLayout(List<MarkdownFlowItem> run, double top, ColumnLimit? limit)
        {
            using var scratch = new PdfDocument();
            using var renderer = new Renderer(scratch, _baseDirectory, _profile, _token);
            renderer.StartColumns(top, limit);
            renderer.RenderItems(run);
            renderer.NoteColumnEnd();
            double used = renderer._columnEnds.Sum(end => end - renderer._columnsTop);
            return new ColumnUse(renderer._columnPage, used, renderer._overflowed);
        }

        private void RenderItems(List<MarkdownFlowItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                _token.ThrowIfCancellationRequested();
                MarkdownFlowItem item = items[i];
                if (item.Block is HeadingBlock heading && item.Kind == MarkdownFlowKind.Block && i + 1 < items.Count)
                    EnsureSpace(_layout.HeadingBeforePoints(_template, heading.Level) + GetHeadingHeight(heading.Level) + EstimateItemStart(items[i + 1]));
                RenderItem(item);
            }
        }

        private double EstimateItemStart(MarkdownFlowItem item) => item.Kind switch
        {
            MarkdownFlowKind.Table => EstimateTableStart(item),
            MarkdownFlowKind.Figure => EstimateFigure(item).Total,
            _ => EstimateMinimumBlockHeight(item.Block)
        };

        private void RenderItem(MarkdownFlowItem item)
        {
            switch (item.Kind)
            {
                case MarkdownFlowKind.Title:
                    RenderTitle((HeadingBlock)item.Block);
                    break;
                case MarkdownFlowKind.Table:
                    AddGap();
                    EnsureSpace(EstimateTableStart(item));
                    RenderCaption(item.Caption, _layout.SurroundingGapPoints / 2);
                    RenderBlock(item.Block, 0);
                    _y += _layout.SurroundingGapPoints;
                    break;
                case MarkdownFlowKind.Figure:
                    RenderFigure(item);
                    break;
                case MarkdownFlowKind.Block when item.Block is HtmlBlock html && MarkdownHtmlTags.ReadText(html.Lines.ToString()).Length == 0:
                    break;
                case MarkdownFlowKind.Block when item.Block is QuoteBlock:
                    AddGap();
                    RenderBlock(item.Block, 0);
                    _y += _layout.SurroundingGapPoints;
                    break;
                case MarkdownFlowKind.Block when item.Block is CodeBlock:
                    AddGap();
                    RenderBlock(item.Block, 0);
                    break;
                default:
                    RenderBlock(item.Block, 0);
                    break;
            }
        }

        private void AddGap()
        {
            if (!IsAtPaperTop) _y += _layout.SurroundingGapPoints;
        }

        private void RenderTitle(HeadingBlock title)
        {
            RenderCentered(title.Inline, _layout.HeadingSizePoints(_template, 1), _layout.HeadingLineHeightPoints(_template, 1));
            _y += (_template.Layout.Blocks?.TitleAfterPoints ?? 0) * _scale;
        }

        private void RenderCaption(ContainerInline? caption, double gapAfter)
        {
            if (caption is null) return;
            RenderCentered(caption, _layout.TableFontSizePoints, _layout.TableLineHeightPoints);
            _y += gapAfter;
        }

        private List<TextLine> LayOutCentered(ContainerInline? inline, double size)
        {
            var segments = new List<InlineSegment>();
            CollectInlineSegments(inline, true, false, segments);
            return BreakLines(BuildJustifiedPieces(segments, size, new XSolidBrush(_strongTextColor), _width), _width, _width);
        }

        private void RenderCentered(ContainerInline? inline, double size, double lineHeight)
        {
            foreach (List<InlineDrawPiece> pieces in LayOutCentered(inline, size).Select(line => line.Pieces))
            {
                EnsureSpace(lineHeight);
                double x = _left + ((_width - pieces.Sum(piece => piece.Width)) / 2);
                foreach (InlineDrawPiece piece in pieces)
                {
                    DrawJustifiedPiece(piece, x, lineHeight);
                    x += piece.Width;
                }
                _y += lineHeight;
            }
        }

        private MarkdownPictureSize? MeasurePicture(string url)
        {
            using XImage? image = OpenLocalImage(url);
            return image is null ? null : MeasurePicture(image);
        }

        private static MarkdownPictureSize MeasurePicture(XImage image) =>
            MarkdownPictureSize.FromPixels(image.PixelWidth, image.PixelHeight, image.HorizontalResolution, image.VerticalResolution);

        private (MarkdownPictureSize Picture, double Total) EstimateFigure(MarkdownFlowItem item)
        {
            double captionHeight = item.Caption is null
                ? 0
                : (LayOutCentered(item.Caption, _layout.TableFontSizePoints).Count * _layout.TableLineHeightPoints) + (_layout.SurroundingGapPoints / 2);
            double maxHeight = FullHeight - (MarkdownPaperFlow.CaptionRoomLines * _bodyLineHeight);
            MarkdownPictureSize size = (MeasurePicture(item.PictureUrl!) ?? default).FitInto(_width, maxHeight);
            return (size, size.HeightPoints + captionHeight);
        }

        private void RenderFigure(MarkdownFlowItem item)
        {
            using XImage? image = OpenLocalImage(item.PictureUrl!);
            if (image is null) return;
            AddGap();
            (MarkdownPictureSize size, double total) = EstimateFigure(item);
            EnsureSpace(total);
            _graphics!.DrawImage(image, _left + ((_width - size.WidthPoints) / 2), _y, size.WidthPoints, size.HeightPoints);
            _y += size.HeightPoints;
            if (item.Caption is not null) _y += _layout.SurroundingGapPoints / 2;
            RenderCaption(item.Caption, 0);
            _y += _layout.SurroundingGapPoints;
        }

        /// <summary>Measured rows of a three-line table.</summary>
        private sealed record RuledTable(IReadOnlyList<double> ColumnWidths, List<RuledRow> Header, List<RuledRow> Body, bool StaysTogether)
        {
            public double HeaderHeight => Header.Sum(row => row.Height);
            public double Height => HeaderHeight + Body.Sum(row => row.Height);
        }

        private sealed record RuledRow(List<TableCellLayout> Cells, int LineCount, double Height);

        private RuledTable PlanRuledTable(Table table, double indent)
        {
            int columnCount = MarkdownPaperFlow.CountColumns(table);
            double tableWidth = _width - indent;
            double[] widths = MarkdownTableColumnSizer
                .ResolveFractions(table, columnCount, MarkdownPaperFlow.MaxTableCellUnits)
                .Select(fraction => tableWidth * fraction).ToArray();
            _tableTextSize = _layout.TableFontSizePoints * MarkdownPaperFlow.TableTextScale(columnCount);
            var header = new List<RuledRow>();
            var body = new List<RuledRow>();
            foreach (TableRow row in table.OfType<TableRow>())
            {
                List<TableCellLayout> cells = BuildTableRow(row, columnCount, widths);
                int lineCount = Math.Max(1, cells.Max(cell => cell.Lines.Count));
                (row.IsHeader ? header : body).Add(new RuledRow(cells, lineCount, RuledRowHeight(lineCount)));
            }
            _tableTextSize = _layout.TableFontSizePoints;
            return new RuledTable(widths, header, body, MarkdownPaperFlow.StaysTogether(table));
        }

        private double RuledRowHeight(int lineCount) =>
            (lineCount * _layout.TableLineHeightPoints) + (_layout.TableVerticalPaddingPoints * 2);

        /// <summary>Height of the part of a table that must fit in one place: all of a short one, or the header and first row.</summary>
        private double UnbrokenHeight(RuledTable table)
        {
            if (table.StaysTogether && table.Height <= FullHeight / 2) return table.Height;
            double firstRow = table.Body.FirstOrDefault()?.Height ?? 0;
            // A very tall first row starts here and goes on in the next place.
            if (firstRow > FullHeight / 2) firstRow = RuledRowHeight(1);
            return Math.Min(FullHeight, table.HeaderHeight + firstRow);
        }

        private double EstimateTableStart(MarkdownFlowItem item)
        {
            double height = UnbrokenHeight(PlanRuledTable((Table)item.Block, 0));
            if (item.Caption is not null)
                height += (LayOutCentered(item.Caption, _layout.TableFontSizePoints).Count * _layout.TableLineHeightPoints) + (_layout.SurroundingGapPoints / 2);
            return Math.Min(height, FullHeight);
        }

        /// <summary>Draws thick rules above and below the table and a thin one under the header, which repeats after a break.</summary>
        private void RenderRuledTable(RuledTable table, double indent)
        {
            EnsureSpace(UnbrokenHeight(table));
            DrawRuledHeader(table, indent);
            foreach (RuledRow row in table.Body)
            {
                _token.ThrowIfCancellationRequested();
                RenderRuledRow(table, row, indent);
            }
            DrawTableRule(indent, ThickRulePoints);
        }

        private void DrawRuledHeader(RuledTable table, double indent)
        {
            DrawTableRule(indent, ThickRulePoints);
            foreach (RuledRow row in table.Header) DrawRuledLines(table, row, indent, 0, row.LineCount);
            if (table.Header.Count > 0) DrawTableRule(indent, ThinRulePoints);
        }

        /// <summary>A row moves to the next column or page as a whole, unless it is too tall for one.</summary>
        private void RenderRuledRow(RuledTable table, RuledRow row, double indent)
        {
            bool repeatsHeader = table.HeaderHeight < FullHeight / 2;
            double headerHeight = repeatsHeader ? table.HeaderHeight : 0;
            bool canMove = row.Height <= FullHeight / 2;
            int first = 0;
            while (first < row.LineCount)
            {
                double available = _bottom - _y;
                int linesLeft = row.LineCount - first;
                int fitting = (int)Math.Floor((available + Tolerance - (_layout.TableVerticalPaddingPoints * 2)) / _layout.TableLineHeightPoints);
                if (fitting >= linesLeft || (!canMove && fitting >= 1))
                {
                    int count = Math.Min(fitting, linesLeft);
                    DrawRuledLines(table, row, indent, first, count);
                    first += count;
                    continue;
                }
                NextRegion();
                EnsureSpace(headerHeight + (canMove ? row.Height : RuledRowHeight(1)));
                if (repeatsHeader) DrawRuledHeader(table, indent);
            }
        }

        private void DrawRuledLines(RuledTable table, RuledRow row, double indent, int first, int count)
        {
            double x = _left + indent;
            for (int i = 0; i < row.Cells.Count; i++)
            {
                DrawTableCellLines(row.Cells[i], x, first, count);
                x += table.ColumnWidths[i];
            }
            _y += RuledRowHeight(count);
        }

        private void DrawTableRule(double indent, double thickness) =>
            _graphics!.DrawLine(new XPen(_strongTextColor, thickness), _left + indent, _y, _left + _width, _y);

        private void DrawPageNumbers()
        {
            if (!_template.Layout.PageNumbers) return;
            _graphics?.Dispose();
            _graphics = null;
            var font = new XFont(_template.Typography.LatinFont, PageNumberSizePoints * _scale, XFontStyleEx.Regular);
            var brush = new XSolidBrush(_textColor);
            for (int i = 0; i < _document.PageCount; i++)
            {
                PdfPage page = _document.Pages[i];
                using XGraphics graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
                string number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                double width = graphics.MeasureString(number, font).Width;
                graphics.DrawString(number, font, brush, (page.Width.Point - width) / 2, page.Height.Point - PageNumberBottomPoints);
            }
        }
    }
}
