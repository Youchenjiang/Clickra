using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.Shared.Processing;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Clickra.Core.Modules.Doc.MarkdownWord.Processing;

public sealed partial class MarkdownToWordProcessor
{
    /// <summary>
    /// Paper layout: body text in columns, and the title, wide tables and wide pictures across the page.
    /// Word switches the number of columns with continuous section breaks, so no page is broken early.
    /// </summary>
    private sealed partial class DocxWriter
    {
        private const string TitleStyleName = "Title";
        private const string CaptionStyleName = "Caption";
        /// <summary>The text inside the brackets of a picture, which is not a paragraph of its own in the source.</summary>
        private const string PictureCaptionStyleName = "PictureCaption";
        private const string FigureStyleName = "Figure";
        private const string RuledTableStyleName = "ThreeLineTable";
        private const string DenseStyleSuffix = "Dense";
        private const string FooterFileName = "footer1.xml";
        private const string FooterRelationshipId = "rIdFooter";
        private const double PageNumberSizePoints = 9;

        private bool JustifiesLists => _template.Layout.Columns is not null && _template.Layout.JustifyBody;

        /// <summary>A paper keeps the title style for its title; other templates use the first heading level.</summary>
        private string TitleStyleId => _template.Layout.Columns is null ? "Heading1" : TitleStyleName;

        /// <summary>Level-one headings below the title look like the other sections of a paper.</summary>
        private int SectionHeadingLevel(int level) => _template.Layout.Columns is null ? level : Math.Max(2, level);

        private double UsablePageHeightPoints =>
            (_paper == MarkdownPdfOptions.PaperLetter ? 792 : 841.89)
            - _template.Layout.EffectiveMarginTopPoints
            - _template.Layout.EffectiveMarginBottomPoints;

        private void AppendPaper(MarkdownDocument document, XElement body, MarkdownColumnLayout columns)
        {
            double pageWidth = UsablePageWidthPoints;
            double columnWidth = columns.ColumnWidthPoints(pageWidth);
            IReadOnlyList<MarkdownFlowItem> items = MarkdownPaperFlow.Plan(document, columns, columnWidth, MeasurePicture);
            bool acrossPage = false;
            bool isFirstSection = true;
            int sectionStart = 0;
            int rules = 0;
            foreach (MarkdownFlowItem item in items)
            {
                _token.ThrowIfCancellationRequested();
                if (item.AcrossPage != acrossPage && body.Elements().Skip(sectionStart).Any())
                {
                    EndSection(body, CreateSectionProperties(acrossPage ? null : columns, isFirstSection));
                    isFirstSection = false;
                    sectionStart = body.Elements().Count();
                }
                acrossPage = item.AcrossPage;
                UseWidth(acrossPage ? pageWidth : columnWidth);
                int start = body.Elements().Count();
                AppendPaperItem(item, body);
                int rulesBefore = CountRulesBefore(document, item.Block);
                if (rulesBefore > rules) MarkRule(body.Elements().ElementAtOrDefault(start), atEnd: false);
                rules = rulesBefore;
            }
            if (document.LastChild is ThematicBreakBlock) MarkRule(body.Elements().LastOrDefault(), atEnd: true);
            body.Add(CreateSectionProperties(acrossPage ? null : columns, isFirstSection));
        }

        private static int CountRulesBefore(MarkdownDocument document, Block block) =>
            document.TakeWhile(other => !ReferenceEquals(other, block)).Count(other => other is ThematicBreakBlock);

        /// <summary>
        /// A paper shows no line between its parts. A hidden bookmark keeps the place, so the document can become the
        /// same Markdown again.
        /// </summary>
        private void MarkRule(XElement? paragraph, bool atEnd)
        {
            if (paragraph is null || paragraph.Name != W + "p") return;
            object[] bookmark = CreateBookmark((atEnd ? WordMarks.RuleAfter : WordMarks.RuleBefore) + _nextBookmarkId);
            if (atEnd) paragraph.Add(bookmark);
            else if (paragraph.Element(W + "pPr") is { } properties) properties.AddAfterSelf(bookmark);
            else paragraph.AddFirst(bookmark);
        }

        /// <summary>A section ends in its last paragraph; after a table it needs a paragraph of its own.</summary>
        private void EndSection(XElement body, XElement sectionProperties)
        {
            XElement last = body.Elements().Last();
            if (last.Name != W + "p")
            {
                last = CreateGapParagraph(_layout.SurroundingGapPoints);
                body.Add(last);
            }
            last.Element(W + "pPr")!.Add(sectionProperties);
        }

        private void AppendPaperItem(MarkdownFlowItem item, XElement body)
        {
            switch (item.Kind)
            {
                case MarkdownFlowKind.Title:
                    body.Add(CreateHeading((HeadingBlock)item.Block, TitleStyleName));
                    break;
                case MarkdownFlowKind.Table:
                    if (item.Caption is null) body.Add(CreateGapParagraph(_layout.SurroundingGapPoints));
                    else body.Add(CreateCaption(item.Caption, isAboveItem: true, CaptionStyleName));
                    RenderBlock(item.Block, body, 0);
                    body.Add(CreateGapParagraph(_layout.SurroundingGapPoints));
                    break;
                case MarkdownFlowKind.Figure:
                    AppendFigure(item, body);
                    break;
                case MarkdownFlowKind.Block when item.Block is QuoteBlock:
                    body.Add(CreateGapParagraph(_layout.SurroundingGapPoints));
                    RenderBlock(item.Block, body, 0);
                    body.Add(CreateGapParagraph(_layout.SurroundingGapPoints));
                    break;
                default:
                    RenderBlock(item.Block, body, 0);
                    break;
            }
        }

        private void AppendFigure(MarkdownFlowItem item, XElement body)
        {
            var properties = new XElement(W + "pPr", StyleReference(FigureStyleName));
            if (item.Caption is not null) properties.Add(new XElement(W + "keepNext"));
            var picture = new XElement(W + "p", properties);
            AppendInlines(picture, ((ParagraphBlock)item.Block).Inline);
            body.Add(picture);
            if (item.Caption is not null)
                body.Add(CreateCaption(item.Caption, isAboveItem: false, item.Caption is LinkInline ? PictureCaptionStyleName : CaptionStyleName));
        }

        private XElement CreateCaption(ContainerInline caption, bool isAboveItem, string style)
        {
            var properties = new XElement(W + "pPr", StyleReference(style));
            if (isAboveItem)
            {
                properties.Add(
                    new XElement(W + "keepNext"),
                    CreateExactSpacing(_layout.SurroundingGapPoints, CaptionGapPoints, _layout.TableLineHeightPoints));
            }
            var paragraph = new XElement(W + "p", properties);
            AppendInlines(paragraph, caption);
            return paragraph;
        }

        private double CaptionGapPoints => _layout.SurroundingGapPoints / 2;

        /// <summary>An empty line of the given height. Word has no space before or after a table of its own.</summary>
        private static XElement CreateGapParagraph(double heightPoints) =>
            new(W + "p", new XElement(W + "pPr",
                StyleReference(NormalStyleName),
                CreateExactSpacing(0, 0, heightPoints)));

        private static XElement CreateExactSpacing(double beforePoints, double afterPoints, double linePoints) =>
            new(W + SpacingElementName,
                new XAttribute(W + "before", PointsToTwips(beforePoints)),
                new XAttribute(W + AfterAttributeName, PointsToTwips(afterPoints)),
                new XAttribute(W + "line", PointsToTwips(linePoints)),
                new XAttribute(W + LineRuleAttributeName, ExactLineRuleValue));

        /// <summary>Word draws the padding of a shaded block outside the text; indents keep it inside the column.</summary>
        private void KeepCodeInsideColumn(XElement paragraphProperties, int indentTwips)
        {
            int padding = PointsToTwips(_layout.CodeHorizontalPaddingPoints);
            paragraphProperties.Element(W + "ind")?.Remove();
            paragraphProperties.Add(new XElement(W + "ind",
                new XAttribute(W + "left", indentTwips + padding),
                new XAttribute(W + RightSideName, padding)));
        }

        private MarkdownPictureSize? MeasurePicture(string url)
        {
            if (!TryResolveLocalImagePath(url, out string path) || GetImageContentType(path).Length == 0) return null;
            var meta = Clickra.Core.Rendering.BitmapServiceProvider.Current.GetMetadata(path);
            return MarkdownPictureSize.FromPixels(meta.Width, meta.Height, meta.HorizontalDpi, meta.VerticalDpi);
        }

        private (long Cx, long Cy) GetPaperPictureExtent(Clickra.Core.Rendering.BitmapMetadata meta)
        {
            double maxHeight = UsablePageHeightPoints - (MarkdownPaperFlow.CaptionRoomLines * _layout.BodyLineHeightPoints);
            MarkdownPictureSize size = MarkdownPictureSize
                .FromPixels(meta.Width, meta.Height, meta.HorizontalDpi, meta.VerticalDpi)
                .FitInto(_flowWidthPoints, maxHeight);
            return ToExtent(size.WidthPoints, size.HeightPoints);
        }

        private double TableTextSizePoints(int columnCount) => _template.Layout.RuledTables
            ? _layout.TableFontSizePoints * MarkdownPaperFlow.TableTextScale(columnCount)
            : _layout.TableFontSizePoints;

        private string TableStyleName(bool isHeader, int columnCount)
        {
            string name = isHeader ? "TableHeader" : "TableText";
            bool dense = _template.Layout.RuledTables && columnCount >= MarkdownPaperFlow.DenseTableColumns;
            return dense ? name + DenseStyleSuffix : name;
        }

        private static XElement CreateRuledRowProperties(TableRow row) =>
            new(W + "trPr",
                new XElement(W + "cantSplit"),
                row.IsHeader ? new XElement(W + "tblHeader") : null);

        /// <summary>Word keeps a table in one place when every row but the last stays with the next one.</summary>
        private static void KeepRowsTogether(XElement table)
        {
            foreach (XElement row in table.Elements(W + "tr").SkipLast(1))
            {
                foreach (XElement properties in row.Elements(W + "tc").Elements(W + "p").Elements(W + "pPr"))
                    properties.Element(W + ParagraphStyleElementName)!.AddAfterSelf(new XElement(W + "keepNext"));
            }
        }

        /// <summary>Three-line table: a thick rule above and below the table and a thin one under the header.</summary>
        private XElement CreateRuledCellBorders(bool isHeader, bool isLastRow)
        {
            var borders = new XElement(W + "tcBorders");
            if (isHeader) borders.Add(TableRule("top", ThickRulePoints));
            if (isLastRow) borders.Add(TableRule(BottomSideName, ThickRulePoints));
            else if (isHeader) borders.Add(TableRule(BottomSideName, ThinRulePoints));
            return borders;
        }

        private const double ThickRulePoints = 1.5;
        private const double ThinRulePoints = 0.75;

        private XElement TableRule(string name, double widthPoints) => new(W + name,
            new XAttribute(W + "val", SingleBorderValue),
            new XAttribute(W + "sz", (int)Math.Round(widthPoints * 8)),
            new XAttribute(W + SpaceAttributeName, "0"),
            new XAttribute(W + ColorAttributeName, _template.Palette.Strong.Hex));

        private void AddPaperStyles(XElement styles)
        {
            double denseSize = _layout.TableFontSizePoints * MarkdownPaperFlow.TableTextScale(MarkdownPaperFlow.DenseTableColumns);
            double lineHeight = _layout.TableLineHeightPoints;
            string body = _template.Palette.Body.Hex;
            string strong = _template.Palette.Strong.Hex;
            styles.Add(
                CreateParagraphStyle(TitleStyleName, TitleStyleName, _layout.HeadingSizePoints(_template, 1), strong, true, keepNext: true,
                    lineHeightPoints: _layout.HeadingLineHeightPoints(_template, 1),
                    afterPoints: _template.Layout.Blocks?.TitleAfterPoints * _scale),
                CreateCenteredStyle(CaptionStyleName, _layout.TableFontSizePoints, bold: true,
                    CreateExactSpacing(0, _layout.SurroundingGapPoints, lineHeight)),
                CreateDerivedStyle(PictureCaptionStyleName, WordMarks.PictureCaptionStyle, CaptionStyleName),
                CreateCenteredStyle(FigureStyleName, _layout.BodySizePoints, bold: false,
                    new XElement(W + SpacingElementName,
                        new XAttribute(W + "before", PointsToTwips(_layout.SurroundingGapPoints)),
                        new XAttribute(W + AfterAttributeName, PointsToTwips(CaptionGapPoints)),
                        new XAttribute(W + "line", 240),
                        new XAttribute(W + LineRuleAttributeName, "auto"))),
                CreateParagraphStyle("TableText" + DenseStyleSuffix, "Table Text Dense", denseSize, body, false,
                    lineHeightPoints: lineHeight, afterPoints: 0),
                CreateParagraphStyle("TableHeader" + DenseStyleSuffix, "Table Header Dense", denseSize, body, true, keepNext: true,
                    lineHeightPoints: lineHeight, afterPoints: 0),
                new XElement(W + "style",
                    new XAttribute(W + "type", "table"),
                    new XAttribute(W + "styleId", RuledTableStyleName),
                    new XElement(W + "name", new XAttribute(W + "val", "Three-line Table"))));
        }

        private XElement CreateCenteredStyle(string name, double size, bool bold, XElement spacing)
        {
            XElement style = CreateParagraphStyle(name, name, size, _template.Palette.Body.Hex, bold);
            style.Element(W + "pPr")!.ReplaceNodes(
                spacing,
                new XElement(W + "jc", new XAttribute(W + "val", "center")));
            return style;
        }

        /// <summary>Footer with the page number in the middle.</summary>
        private XDocument CreateFooter()
        {
            string size = HalfPoints(PageNumberSizePoints * _scale);
            var number = new XElement(W + "fldSimple",
                new XAttribute(W + "instr", " PAGE "),
                new XElement(W + "r",
                    new XElement(W + "rPr",
                        new XElement(W + "sz", new XAttribute(W + "val", size)),
                        new XElement(W + "szCs", new XAttribute(W + "val", size))),
                    new XElement(W + "t", "1")));
            var paragraph = new XElement(W + "p",
                new XElement(W + "pPr",
                    StyleReference(NormalStyleName),
                    new XElement(W + "jc", new XAttribute(W + "val", "center"))),
                number);
            return new XDocument(
                new XDeclaration("1.0", XmlEncodingName, "yes"),
                new XElement(W + "ftr", new XAttribute(XNamespace.Xmlns + "w", W), paragraph));
        }
    }
}
