using Clickra.Core.Modules.Doc.Shared.Processing;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Clickra.Core.Processors;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.MarkdownWord.Application;

namespace Clickra.Core.Modules.Doc.MarkdownWord.Processing;

/// <summary>Converts Markdown to a self-contained DOCX using Markdig and WordprocessingML.</summary>
public sealed partial class MarkdownToWordProcessor : MarkdownSingleFileProcessorBase
{
    protected override string TargetFormatName => "Word";

    /// <summary>Renders one Markdown input file into the target Word document.</summary>
    protected override void ProcessFile(
        string filePath,
        int fileIndex,
        int totalFiles,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        MarkdownDocument document = ParseMarkdownFile(filePath, "core_progress_reading_file", Language, onProgress, cancellationToken);
        onProgress?.Invoke(45, 100, ExecutionLocalizationOptions.Text(Language, "md_progress_layout", ("name", Path.GetFileName(filePath))));
        string baseDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? Directory.GetCurrentDirectory();
        MarkdownRenderProfile profile = MarkdownRenderProfile.Resolve(options);
        var writer = new DocxWriter(
            profile,
            baseDirectory,
            cancellationToken);

        cancellationToken.ThrowIfCancellationRequested();
        onProgress?.Invoke(90, 100, ExecutionLocalizationOptions.Text(Language, "core_progress_saving_file", ("name", Path.GetFileName(OutputPath))));
        writer.Save(document, OutputPath);
    }

    /// <summary>Finalizes the completed Markdown-to-Word conversion batch.</summary>
    protected override void OnAllFilesProcessed(
        string? outputPath,
        int totalFiles,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken) =>
        onProgress?.Invoke(100, 100, ExecutionLocalizationOptions.Text(Language, "md_progress_done", ("name", Path.GetFileName(outputPath ?? ""))));

    private sealed partial class DocxWriter
    {
        private const string XmlEncodingName = "UTF-8";
        private const string NormalStyleName = "Normal";
        private const string QuoteStyleName = "Quote";
        private const string ParagraphStyleElementName = "pStyle";
        private const string SpacingElementName = "spacing";
        private const string AfterAttributeName = "after";
        private const string LineRuleAttributeName = "lineRule";
        private const string ExactLineRuleValue = "exact";
        private const string ClearShadingValue = "clear";
        private const string BottomSideName = "bottom";
        private const string RightSideName = "right";
        private const string SingleBorderValue = "single";
        private const string SpaceAttributeName = "space";
        private const string ColorAttributeName = "color";
        private const string ContentTypeAttributeName = "ContentType";
        private const string RelationshipElementName = "Relationship";
        private const string TargetAttributeName = "Target";

        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"; // skipcq: CS-P1003 — XNamespace cannot be const.
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"; // skipcq: CS-P1003 — XNamespace cannot be const.
        private static readonly XNamespace WP = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing"; // skipcq: CS-P1003 — XNamespace cannot be const.
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main"; // skipcq: CS-P1003 — XNamespace cannot be const.
        private static readonly XNamespace PIC = "http://schemas.openxmlformats.org/drawingml/2006/picture"; // skipcq: CS-P1003 — XNamespace cannot be const.

        private readonly MarkdownDocumentTemplate _template;
        private readonly MarkdownResolvedLayout _layout;
        private readonly MarkdownResolvedPalette _resolvedPalette;
        private readonly string _paper;
        private readonly double _scale;
        private readonly bool _lightCode;
        private readonly string _baseDirectory;
        private readonly CancellationToken _token;
        private readonly List<Relationship> _relationships = new();
        private readonly List<ImagePart> _images = new();
        private readonly List<NumberingInstance> _numberingInstances = new();
        private int _nextRelationshipId = 1;
        private int _nextNumberingId = 1;
        private double _flowWidthPoints;
        private double _inlineCodeSizePoints;

        /// <summary>Initializes a DOCX writer from the resolved Markdown template and presentation options.</summary>
        public DocxWriter(
            MarkdownRenderProfile profile,
            string baseDirectory,
            CancellationToken token)
        {
            _template = profile.Template;
            _paper = profile.Paper;
            _scale = profile.Scale;
            _layout = profile.Layout;
            _resolvedPalette = profile.Palette;
            _lightCode = profile.LightCode;
            _baseDirectory = baseDirectory;
            _token = token;
            _flowWidthPoints = UsablePageWidthPoints;
            _inlineCodeSizePoints = _layout.InlineCodeFontSizePoints;
        }

        /// <summary>Writes the parsed Markdown document and related package parts to a DOCX file.</summary>
        public void Save(MarkdownDocument document, string outputPath)
        {
            var body = new XElement(W + "body");
            if (_template.Layout.Columns is { } columns)
            {
                AppendPaper(document, body, columns);
            }
            else
            {
                foreach (Block block in document)
                {
                    _token.ThrowIfCancellationRequested();
                    RenderBlock(block, body, 0);
                }
                body.Add(CreateSectionProperties());
            }

            var root = new XElement(W + "document",
                new XAttribute(XNamespace.Xmlns + "w", W),
                new XAttribute(XNamespace.Xmlns + "r", R),
                new XAttribute(XNamespace.Xmlns + "wp", WP),
                new XAttribute(XNamespace.Xmlns + "a", A),
                new XAttribute(XNamespace.Xmlns + "pic", PIC),
                body);
            WordPropertyOrder.Apply(root);

            string tempPath = outputPath + ".tmp-" + Guid.NewGuid().ToString("N");
            using FileBackupScope backupScope = FileBackupScope.Create(outputPath);
            try
            {
                string? directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                using (var archive = ZipFile.Open(tempPath, ZipArchiveMode.Create))
                {
                    WriteXml(archive, "[Content_Types].xml", CreateContentTypes());
                    WriteXml(archive, "_rels/.rels", CreateRootRelationships());
                    WriteXml(archive, "word/document.xml", new XDocument(new XDeclaration("1.0", XmlEncodingName, "yes"), root));
                    WriteXml(archive, "word/styles.xml", CreateStyles());
                    if (_numberingInstances.Count > 0) WriteXml(archive, "word/numbering.xml", CreateNumbering());
                    if (_template.Layout.PageNumbers) WriteXml(archive, "word/" + FooterFileName, CreateFooter());
                    WriteXml(archive, "word/_rels/document.xml.rels", CreateDocumentRelationships());
                    foreach (ImagePart image in _images)
                    {
                        ZipArchiveEntry entry = archive.CreateEntry("word/media/" + image.FileName, CompressionLevel.Optimal);
                        using Stream target = entry.Open();
                        using FileStream source = System.IO.File.OpenRead(image.SourcePath);
                        source.CopyTo(target);
                    }
                }
                _token.ThrowIfCancellationRequested();
                System.IO.File.Move(tempPath, outputPath, true);
                backupScope.Commit();
            }
            finally
            {
                if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath);
            }
        }

        private void RenderBlock(
            Block block,
            XElement parent,
            int listDepth,
            int blockIndentTwips = 0,
            int containerWidthTwips = 0)
        {
            if (containerWidthTwips <= 0) containerWidthTwips = PointsToTwips(_flowWidthPoints);
            switch (block)
            {
                case HeadingBlock heading:
                    parent.Add(CreateInlineParagraph(
                        heading.Inline,
                        $"Heading{Math.Clamp(heading.Level, 1, 6)}",
                        indentTwips: blockIndentTwips));
                    break;
                case ParagraphBlock paragraph:
                    parent.Add(CreateInlineParagraph(
                        paragraph.Inline,
                        NormalStyleName,
                        indentTwips: blockIndentTwips,
                        bodyParagraph: blockIndentTwips == 0));
                    break;
                case QuoteBlock quote:
                    parent.Add(CreateQuoteBlock(quote, listDepth, blockIndentTwips, containerWidthTwips));
                    break;
                case ListBlock list:
                    RenderList(list, parent, listDepth, blockIndentTwips, containerWidthTwips);
                    break;
                case FencedCodeBlock fenced:
                    parent.Add(CreateCodeParagraph(fenced.Lines.ToString(), blockIndentTwips));
                    break;
                case CodeBlock code:
                    parent.Add(CreateCodeParagraph(code.Lines.ToString(), blockIndentTwips));
                    break;
                case Table table:
                    parent.Add(CreateTable(table, blockIndentTwips, containerWidthTwips));
                    break;
                case ThematicBreakBlock:
                    parent.Add(CreateRuleParagraph(blockIndentTwips));
                    break;
                case HtmlBlock html:
                    string text = StripHtml(html.Lines.ToString());
                    if (!string.IsNullOrWhiteSpace(text))
                        parent.Add(CreateTextParagraph(text, NormalStyleName, blockIndentTwips, bodyParagraph: blockIndentTwips == 0));
                    break;
                case ContainerBlock container:
                    foreach (Block child in container)
                        RenderBlock(child, parent, listDepth, blockIndentTwips, containerWidthTwips);
                    break;
                case LeafBlock leaf when leaf.Inline is not null:
                    parent.Add(CreateInlineParagraph(leaf.Inline, NormalStyleName, indentTwips: blockIndentTwips));
                    break;
                default:
                    // Unknown Markdig blocks intentionally render no Word output.
                    break;
            }
        }

        private void RenderList(
            ListBlock list,
            XElement parent,
            int depth,
            int baseIndentTwips,
            int containerWidthTwips)
        {
            int level = Math.Clamp(depth, 0, 8);
            int start = int.TryParse(list.OrderedStart, out int orderedStart) ? orderedStart : 1;
            int numberingId = _nextNumberingId++;
            _numberingInstances.Add(new NumberingInstance(numberingId, list.IsOrdered, level, start));

            foreach (Block child in list)
            {
                if (child is not ListItemBlock item) continue;
                RenderListItemBlocks(item, parent, depth, baseIndentTwips, containerWidthTwips, numberingId, level);
            }

            if (_layout.ListAfterPoints > 0)
            {
                XElement? lastParagraph = parent.Elements(W + "p").LastOrDefault();
                XElement? spacing = lastParagraph?.Element(W + "pPr")?.Element(W + SpacingElementName);
                spacing?.SetAttributeValue(W + AfterAttributeName, PointsToTwips(_layout.ListAfterPoints));
            }
        }

        private void RenderListItemBlocks(
            ListItemBlock item,
            XElement parent,
            int depth,
            int baseIndentTwips,
            int containerWidthTwips,
            int numberingId,
            int level)
        {
            bool first = true;
            foreach (Block itemChild in item)
            {
                if (itemChild is ParagraphBlock paragraph)
                {
                    XElement p = first
                        ? CreateInlineParagraph(
                            paragraph.Inline,
                            NormalStyleName,
                            indentTwips: baseIndentTwips,
                            numberingId: numberingId,
                            numberingLevel: level)
                        : CreateInlineParagraph(
                            paragraph.Inline,
                            NormalStyleName,
                            indentTwips: baseIndentTwips + PointsToTwips((level + 1) * _layout.ListIndentPoints));
                    parent.Add(p);
                    first = false;
                }
                else if (itemChild is ListBlock nested)
                {
                    RenderList(nested, parent, depth + 1, baseIndentTwips, containerWidthTwips);
                }
                else
                {
                    int contentIndent = baseIndentTwips + PointsToTwips((level + 1) * _layout.ListIndentPoints);
                    RenderBlock(itemChild, parent, depth + 1, contentIndent, containerWidthTwips);
                }
            }
        }

        private XElement CreateInlineParagraph(
            ContainerInline? inline,
            string style,
            int indentTwips = 0,
            bool bodyParagraph = false,
            int? numberingId = null,
            int numberingLevel = 0)
        {
            var pPr = ParagraphProperties(style, indentTwips, bodyParagraph);
            if (numberingId is not null)
            {
                pPr.Element(W + "ind")?.Remove();
                pPr.Element(W + SpacingElementName)?.Remove();
                int textIndent = indentTwips + PointsToTwips((numberingLevel + 1) * _layout.ListIndentPoints);
                pPr.Add(new XElement(W + "ind",
                    new XAttribute(W + "left", textIndent),
                    new XAttribute(W + "hanging", PointsToTwips(_layout.ListIndentPoints))));
                pPr.Add(new XElement(W + "numPr",
                    new XElement(W + "ilvl", new XAttribute(W + "val", numberingLevel)),
                    new XElement(W + "numId", new XAttribute(W + "val", numberingId.Value))));
                pPr.Add(new XElement(W + SpacingElementName,
                    new XAttribute(W + AfterAttributeName, 0),
                    new XAttribute(W + "line", PointsToTwips(_layout.BodyLineHeightPoints)),
                    new XAttribute(W + LineRuleAttributeName, ExactLineRuleValue)));
                if (JustifiesLists) pPr.Add(new XElement(W + "jc", new XAttribute(W + "val", "both")));
            }
            var p = new XElement(W + "p", pPr);
            AppendInlines(p, inline, false, false, null);
            if (p.Descendants(W + "drawing").Any()) LetLinesGrow(pPr);
            return p;
        }

        /// <summary>Word cuts a picture off at an exact line height, so a paragraph with a picture grows with it.</summary>
        private void LetLinesGrow(XElement paragraphProperties)
        {
            XElement? spacing = paragraphProperties.Element(W + SpacingElementName);
            if (spacing is null)
            {
                spacing = new XElement(W + SpacingElementName,
                    new XAttribute(W + "line", PointsToTwips(_layout.BodyLineHeightPoints)));
                paragraphProperties.Add(spacing);
            }
            spacing.SetAttributeValue(W + LineRuleAttributeName, "atLeast");
        }

        private XElement CreateTextParagraph(string text, string style, int indentTwips = 0, bool bodyParagraph = false) =>
            new(W + "p", ParagraphProperties(style, indentTwips, bodyParagraph), CreateRun(text, false, false, false, null));

        private XElement CreateCodeParagraph(string code, int indentTwips)
        {
            string background = _lightCode ? "F1F5F9" : "0F172A";
            string foreground = _lightCode ? _template.Palette.Strong.Hex : "F1F5F9";
            var pPr = ParagraphProperties("CodeBlock", indentTwips);
            if (_template.Layout.Blocks is not null) KeepCodeInsideColumn(pPr, indentTwips);
            pPr.Add(new XElement(W + "shd", new XAttribute(W + "val", ClearShadingValue), new XAttribute(W + "fill", background)));
            pPr.Add(new XElement(W + "pBdr",
                CodePaddingBorder("top", _layout.CodeVerticalPaddingPoints, background),
                CodePaddingBorder("left", _layout.CodeHorizontalPaddingPoints, background),
                CodePaddingBorder(BottomSideName, _layout.CodeVerticalPaddingPoints, background),
                CodePaddingBorder(RightSideName, _layout.CodeHorizontalPaddingPoints, background)));
            var p = new XElement(W + "p", pPr);
            string[] lines = NormalizeNewlines(code).TrimEnd('\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) p.Add(new XElement(W + "r", new XElement(W + "br")));
                p.Add(CreateRun(lines[i], false, false, true, foreground, shadeCode: false));
            }
            return p;
        }

        private XElement CreateQuoteBlock(
            QuoteBlock quote,
            int listDepth,
            int indentTwips,
            int containerWidthTwips)
        {
            int quoteWidth = Math.Max(1, containerWidthTwips - indentTwips);
            int quoteIndent = PointsToTwips(_layout.QuoteIndentPoints);
            var table = new XElement(W + "tbl",
                new XElement(W + "tblPr",
                    new XElement(W + "tblW", new XAttribute(W + "w", quoteWidth), new XAttribute(W + "type", "dxa")),
                    new XElement(W + "tblLayout", new XAttribute(W + "type", "fixed")),
                    indentTwips > 0
                        ? new XElement(W + "tblInd", new XAttribute(W + "w", indentTwips), new XAttribute(W + "type", "dxa"))
                        : null,
                    new XElement(W + "tblBorders",
                        QuoteBorder("left"),
                        HiddenBorder("top"),
                        HiddenBorder(BottomSideName),
                        HiddenBorder(RightSideName),
                        HiddenBorder("insideH"),
                        HiddenBorder("insideV"))),
                new XElement(W + "tblGrid",
                    new XElement(W + "gridCol", new XAttribute(W + "w", quoteWidth))));

            var cell = new XElement(W + "tc",
                new XElement(W + "tcPr",
                    new XElement(W + "tcW", new XAttribute(W + "w", quoteWidth), new XAttribute(W + "type", "dxa")),
                    _layout.QuoteVerticalPaddingPoints > 0
                        ? new XElement(W + "tcMar",
                            CellMargin("top", _layout.QuoteVerticalPaddingPoints),
                            CellMargin(BottomSideName, _layout.QuoteVerticalPaddingPoints))
                        : null,
                    _template.Id == MarkdownPdfOptions.ThemeDefault
                        ? new XElement(W + "shd", new XAttribute(W + "val", ClearShadingValue), new XAttribute(W + "fill", _resolvedPalette.Surface.Hex))
                        : null));
            foreach (Block child in quote)
            {
                if (child is ParagraphBlock quoteParagraph)
                    cell.Add(CreateInlineParagraph(quoteParagraph.Inline, QuoteStyleName, indentTwips: quoteIndent));
                else
                    RenderBlock(child, cell, listDepth, quoteIndent, quoteWidth);
            }
            if (!cell.Elements().Any()) cell.Add(CreateTextParagraph("", QuoteStyleName, quoteIndent));
            if (cell.Elements().Last().Name == W + "tbl") cell.Add(CreateTextParagraph("", QuoteStyleName, quoteIndent));
            table.Add(new XElement(W + "tr", cell));
            return table;
        }

        private XElement CreateTable(Table table, int indentTwips, int containerWidthTwips)
        {
            int columnCount = Math.Max(1, table.OfType<TableRow>().Select(row => row.Count).DefaultIfEmpty(1).Max());
            int tableWidth = Math.Max(1, containerWidthTwips - indentTwips);
            bool ruled = _template.Layout.RuledTables;
            IReadOnlyList<double> fractions = MarkdownTableColumnSizer.ResolveFractions(
                table, columnCount, ruled ? MarkdownPaperFlow.MaxTableCellUnits : double.PositiveInfinity);
            int[] columnWidths = fractions.Select(fraction => Math.Max(1, (int)Math.Round(tableWidth * fraction))).ToArray();
            int widthDelta = tableWidth - columnWidths.Sum();
            if (columnWidths.Length > 0) columnWidths[^1] += widthDelta;
            var element = new XElement(W + "tbl",
                new XElement(W + "tblPr",
                    new XElement(W + "tblStyle", new XAttribute(W + "val", ruled ? RuledTableStyleName : "TableGrid")),
                    new XElement(W + "tblW", new XAttribute(W + "w", tableWidth), new XAttribute(W + "type", "dxa")),
                    indentTwips > 0
                        ? new XElement(W + "tblInd", new XAttribute(W + "w", indentTwips), new XAttribute(W + "type", "dxa"))
                        : null,
                    new XElement(W + "tblLayout", new XAttribute(W + "type", "fixed")),
                    new XElement(W + "tblCellMar",
                        CellMargin("top", _layout.TableVerticalPaddingPoints),
                        CellMargin("left", _layout.TableHorizontalPaddingPoints),
                        CellMargin(BottomSideName, _layout.TableVerticalPaddingPoints),
                        CellMargin(RightSideName, _layout.TableHorizontalPaddingPoints))),
                new XElement(W + "tblGrid", Enumerable.Range(0, columnCount)
                    .Select(index => new XElement(W + "gridCol", new XAttribute(W + "w", columnWidths[index])))));

            foreach (Block rowBlock in table)
            {
                var row = (TableRow)rowBlock;
                var tr = new XElement(W + "tr", ruled ? CreateRuledRowProperties(row) : null);
                int columnIndex = 0;
                foreach (Block cellBlock in row)
                {
                    var cell = (TableCell)cellBlock;
                    int columnWidth = columnWidths[Math.Min(columnIndex, columnWidths.Length - 1)];
                    tr.Add(CreateTableCell(row, cell, columnWidth, columnCount, isLastRow: ReferenceEquals(rowBlock, table.LastChild)));
                    columnIndex++;
                }
                element.Add(tr);
            }
            if (ruled && MarkdownPaperFlow.StaysTogether(table)) KeepRowsTogether(element);
            return element;
        }

        private XElement CreateTableCell(TableRow row, TableCell cell, int columnWidth, int columnCount, bool isLastRow)
        {
            var tc = new XElement(W + "tc", CreateTableCellProperties(row, columnWidth, isLastRow));
            string style = TableStyleName(row.IsHeader, columnCount);
            _inlineCodeSizePoints = Math.Min(_layout.InlineCodeFontSizePoints, TableTextSizePoints(columnCount));
            bool added = false;
            foreach (Block child in cell)
            {
                if (child is ParagraphBlock paragraph)
                {
                    XElement p = CreateInlineParagraph(paragraph.Inline, style);
                    if (row.IsHeader) MakeRunsBold(p);
                    tc.Add(p);
                    added = true;
                }
                else
                {
                    int cellWidth = Math.Max(1, columnWidth - PointsToTwips(_layout.TableHorizontalPaddingPoints * 2));
                    RenderBlock(child, tc, 0, 0, cellWidth);
                    added = true;
                }
            }
            if (!added) tc.Add(CreateTextParagraph("", style));
            _inlineCodeSizePoints = _layout.InlineCodeFontSizePoints;
            return tc;
        }

        private XElement CreateTableCellProperties(TableRow row, int columnWidth, bool isLastRow)
        {
            var tcPr = new XElement(W + "tcPr",
                new XElement(W + "tcW", new XAttribute(W + "w", columnWidth), new XAttribute(W + "type", "dxa")));
            if (_template.Layout.RuledTables) tcPr.Add(CreateRuledCellBorders(row.IsHeader, isLastRow));
            if (row.IsHeader && _template.Layout.FillTableHeader)
                tcPr.Add(new XElement(W + "shd", new XAttribute(W + "val", ClearShadingValue), new XAttribute(W + "fill", _template.Palette.SoftAccent.Hex)));
            else if (_template.Id == MarkdownPdfOptions.ThemeDefault)
                tcPr.Add(new XElement(W + "shd", new XAttribute(W + "val", ClearShadingValue), new XAttribute(W + "fill", _resolvedPalette.Surface.Hex)));
            return tcPr;
        }

        private XElement CreateRuleParagraph(int indentTwips) =>
            new(W + "p",
                new XElement(W + "pPr",
                    indentTwips > 0 ? new XElement(W + "ind", new XAttribute(W + "left", indentTwips)) : null,
                    new XElement(W + SpacingElementName,
                        new XAttribute(W + AfterAttributeName, 0),
                        new XAttribute(W + "line", PointsToTwips(_layout.RuleBlockHeightPoints(_template))),
                        new XAttribute(W + LineRuleAttributeName, ExactLineRuleValue)),
                    new XElement(W + "pBdr",
                        new XElement(W + BottomSideName,
                            new XAttribute(W + "val", SingleBorderValue),
                            new XAttribute(W + "sz", "6"),
                            new XAttribute(W + SpaceAttributeName, "1"),
                            new XAttribute(W + ColorAttributeName, _template.Palette.Border.Hex)))));

        private void AppendInlines(XElement paragraph, ContainerInline? inline, bool bold, bool italic, string? url)
        {
            if (inline is null) return;
            for (Inline? current = inline.FirstChild; current is not null; current = current.NextSibling)
                AppendInline(paragraph, current, bold, italic, url);
        }

        private void AppendInline(XElement paragraph, Inline inline, bool bold, bool italic, string? url)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    AddRunOrHyperlink(paragraph, literal.Content.ToString(), bold, italic, false, url);
                    break;
                case CodeInline code:
                    AddRunOrHyperlink(paragraph, code.Content, bold, italic, true, url);
                    break;
                case EmphasisInline emphasis:
                    bool nextBold = bold || emphasis.DelimiterCount >= 2;
                    bool nextItalic = italic || emphasis.DelimiterCount == 1;
                    foreach (Inline child in emphasis) AppendInline(paragraph, child, nextBold, nextItalic, url);
                    break;
                case LinkInline link when link.IsImage:
                    if (!TryAddImage(paragraph, link.Url))
                        AddRunOrHyperlink(paragraph, link.Title ?? link.Url ?? "image", bold, italic, false, null);
                    break;
                case LinkInline link:
                    string? target = IsWebUrl(link.Url) ? link.Url : null;
                    foreach (Inline child in link) AppendInline(paragraph, child, bold, italic, target);
                    break;
                case LineBreakInline:
                    paragraph.Add(new XElement(W + "r", new XElement(W + "br")));
                    break;
                case ContainerInline container:
                    foreach (Inline child in container) AppendInline(paragraph, child, bold, italic, url);
                    break;
                default:
                    // Ignore unsupported inline nodes without inventing Word content.
                    break;
            }
        }

        private void AddRunOrHyperlink(XElement paragraph, string text, bool bold, bool italic, bool code, string? url)
        {
            string normalized = NormalizeDisplayGlyphs(text);
            XElement run = CreateRun(normalized, bold, italic, code, url is not null ? _template.Palette.Accent.Hex : null);
            if (url is null)
            {
                paragraph.Add(run);
                return;
            }

            string id = AddRelationship(
                "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink",
                url,
                external: true);
            paragraph.Add(new XElement(W + "hyperlink", new XAttribute(R + "id", id), new XAttribute(W + "history", "1"), run));
        }

        private XElement CreateRun(
            string text,
            bool bold,
            bool italic,
            bool code,
            string? colorHex,
            bool shadeCode = true)
        {
            string latin = code ? _template.Typography.MonospaceFont : _template.Typography.LatinFont;
            string eastAsia = WordFontName(_template.Typography.CjkFont);
            var rPr = new XElement(W + "rPr",
                new XElement(W + "rFonts",
                    new XAttribute(W + "ascii", latin),
                    new XAttribute(W + "hAnsi", latin),
                    new XAttribute(W + "eastAsia", eastAsia)));
            if (code)
            {
                double codeSize = shadeCode ? _inlineCodeSizePoints : _layout.CodeFontSizePoints;
                rPr.Add(
                    new XElement(W + "sz", new XAttribute(W + "val", HalfPoints(codeSize))),
                    new XElement(W + "szCs", new XAttribute(W + "val", HalfPoints(codeSize))));
            }
            if (bold) rPr.Add(new XElement(W + "b"));
            if (italic) rPr.Add(new XElement(W + "i"));
            if (code && shadeCode)
                rPr.Add(new XElement(W + "shd", new XAttribute(W + "val", ClearShadingValue), new XAttribute(W + "fill", "F1F5F9")));
            if (!string.IsNullOrEmpty(colorHex)) rPr.Add(new XElement(W + ColorAttributeName, new XAttribute(W + "val", colorHex)));
            return new XElement(W + "r", rPr,
                new XElement(W + "t", new XAttribute(XNamespace.Xml + SpaceAttributeName, "preserve"), text));
        }

        private static string GetImageContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".tif" or ".tiff" => "image/tiff",
            _ => ""
        };

        private bool TryAddImage(XElement paragraph, string? url)
        {
            if (!TryResolveLocalImagePath(url, out string path)) return false;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            string contentType = GetImageContentType(path);
            if (contentType.Length == 0) return false;

            string fileName = $"image{_images.Count + 1}{extension}";
            string id = AddRelationship(
                "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image",
                "media/" + fileName,
                external: false);
            _images.Add(new ImagePart(path, fileName, contentType));

            (long cx, long cy) = GetImageExtent(path);
            long docPrId = _images.Count;
            var picture = new XElement(PIC + "pic",
                new XElement(PIC + "nvPicPr",
                    new XElement(PIC + "cNvPr", new XAttribute("id", 0), new XAttribute("name", fileName)),
                    new XElement(PIC + "cNvPicPr")),
                new XElement(PIC + "blipFill",
                    new XElement(A + "blip", new XAttribute(R + "embed", id)),
                    new XElement(A + "stretch", new XElement(A + "fillRect"))),
                new XElement(PIC + "spPr",
                    new XElement(A + "xfrm",
                        new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                        new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                    new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst"))));
            var drawing = new XElement(W + "drawing",
                new XElement(WP + "inline",
                    new XElement(WP + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                    new XElement(WP + "docPr", new XAttribute("id", docPrId), new XAttribute("name", fileName)),
                    new XElement(A + "graphic",
                        new XElement(A + "graphicData",
                            new XAttribute("uri", "http://schemas.openxmlformats.org/drawingml/2006/picture"),
                            picture))));
            paragraph.Add(new XElement(W + "r", drawing));
            return true;
        }

        private (long Cx, long Cy) GetImageExtent(string path)
        {
            var meta = Clickra.Core.Rendering.BitmapServiceProvider.Current.GetMetadata(path);
            if (_template.Layout.Columns is not null) return GetPaperPictureExtent(meta);
            double usablePoints = _flowWidthPoints;
            double widthPoints = Math.Min(usablePoints, meta.Width * 72d / Math.Max(meta.HorizontalDpi, 96));
            double scale = widthPoints / Math.Max(1, meta.Width * 72d / Math.Max(meta.HorizontalDpi, 96));
            double heightPoints = meta.Height * 72d / Math.Max(meta.VerticalDpi, 96) * scale;
            return ToExtent(widthPoints, heightPoints);
        }

        private static (long Cx, long Cy) ToExtent(double widthPoints, double heightPoints) =>
            ((long)Math.Round(widthPoints * 12700), (long)Math.Round(heightPoints * 12700));

        private double UsablePageWidthPoints =>
            (_paper == MarkdownPdfOptions.PaperLetter ? 612 : 595.28)
            - _template.Layout.EffectiveMarginLeftPoints
            - _template.Layout.EffectiveMarginRightPoints;

        private bool TryResolveLocalImagePath(string? url, out string path)
        {
            path = "";
            if (string.IsNullOrWhiteSpace(url) || IsWebUrl(url)) return false;
            string decoded = Uri.UnescapeDataString(url);
            if (Uri.TryCreate(decoded, UriKind.Absolute, out Uri? uri) && uri.IsFile)
                decoded = uri.LocalPath;
            string candidate = Path.IsPathRooted(decoded) ? decoded : Path.Combine(_baseDirectory, decoded);
            try { candidate = Path.GetFullPath(candidate); }
            catch (ArgumentException) { return false; }
            catch (NotSupportedException) { return false; }
            catch (PathTooLongException) { return false; }
            if (!System.IO.File.Exists(candidate)) return false;
            path = candidate;
            return true;
        }

        private XDocument CreateStyles()
        {
            var styles = new XElement(W + "styles",
                new XAttribute(XNamespace.Xmlns + "w", W),
                CreateParagraphStyle(NormalStyleName, NormalStyleName, _layout.BodySizePoints, _template.Palette.Body.Hex, false),
                CreateParagraphStyle(QuoteStyleName, QuoteStyleName, _layout.BodySizePoints, _template.Palette.Body.Hex, false),
                CreateParagraphStyle("CodeBlock", "Code Block", _layout.CodeFontSizePoints, _template.Palette.Strong.Hex, false,
                    lineHeightPoints: _layout.CodeLineHeightPoints, afterPoints: _layout.CodeAfterPoints(_template),
                    beforePoints: _layout.SurroundingGapPoints),
                CreateParagraphStyle("TableText", "Table Text", _layout.TableFontSizePoints, _template.Palette.Body.Hex, false,
                    lineHeightPoints: _layout.TableLineHeightPoints, afterPoints: 0),
                CreateParagraphStyle("TableHeader", "Table Header", _layout.TableFontSizePoints, _template.Palette.Body.Hex, true,
                    lineHeightPoints: _layout.TableLineHeightPoints, afterPoints: 0));

            if (_template.Layout.Columns is not null) AddPaperStyles(styles);
            for (int level = 1; level <= 6; level++)
            {
                int sizeLevel = SectionHeadingLevel(level);
                double size = _layout.HeadingSizePoints(_template, sizeLevel);
                string color = level == 2 && _template.Layout.AccentH2 ? _template.Palette.Accent.Hex : _template.Palette.Strong.Hex;
                styles.Add(CreateParagraphStyle(
                    $"Heading{level}", $"Heading {level}", size, color, true, keepNext: true,
                    lineHeightPoints: _layout.HeadingLineHeightPoints(_template, sizeLevel),
                    afterPoints: _layout.HeadingAfterPoints(_template, level),
                    beforePoints: _layout.HeadingBeforePoints(_template, level)));
            }
            styles.Add(new XElement(W + "style",
                new XAttribute(W + "type", "table"),
                new XAttribute(W + "styleId", "TableGrid"),
                new XElement(W + "name", new XAttribute(W + "val", "Table Grid")),
                new XElement(W + "tblPr",
                    new XElement(W + "tblBorders",
                        TableBorder("top"), TableBorder("left"), TableBorder(BottomSideName), TableBorder(RightSideName),
                        TableBorder("insideH"), TableBorder("insideV")))));
            WordPropertyOrder.Apply(styles);
            return new XDocument(new XDeclaration("1.0", XmlEncodingName, "yes"), styles);
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S107", Justification = "Word paragraph style construction exposes the independent OOXML style attributes explicitly at each call site.")]
        private XElement CreateParagraphStyle(
            string id, string name, double size, string color, bool bold,
            int leftIndent = 0, bool keepNext = false,
            double? lineHeightPoints = null, double? afterPoints = null, double beforePoints = 0)
        {
            double lineHeight = lineHeightPoints ?? _layout.BodyLineHeightPoints;
            double after = afterPoints ?? _layout.BlockGapPoints;
            var pPr = new XElement(W + "pPr",
                new XElement(W + SpacingElementName,
                    beforePoints > 0 ? new XAttribute(W + "before", PointsToTwips(beforePoints)) : null,
                    new XAttribute(W + AfterAttributeName, PointsToTwips(after)),
                    new XAttribute(W + "line", PointsToTwips(lineHeight)),
                    new XAttribute(W + LineRuleAttributeName, ExactLineRuleValue)));
            if (leftIndent > 0) pPr.Add(new XElement(W + "ind", new XAttribute(W + "left", leftIndent)));
            if (keepNext) pPr.Add(new XElement(W + "keepNext"));
            if (id == TitleStyleId && _template.Layout.CenterH1)
                pPr.Add(new XElement(W + "jc", new XAttribute(W + "val", "center")));
            if (id == "Heading2" && _template.Layout.DrawH2Bar)
            {
                pPr.Add(new XElement(W + "pBdr",
                    new XElement(W + "left",
                        new XAttribute(W + "val", SingleBorderValue),
                        new XAttribute(W + "sz", "18"),
                        new XAttribute(W + SpaceAttributeName, "8"),
                        new XAttribute(W + ColorAttributeName, _template.Palette.Accent.Hex))));
            }

            string latinFont = id == "CodeBlock" ? _template.Typography.MonospaceFont : _template.Typography.LatinFont;
            string cjkFont = WordFontName(_template.Typography.CjkFont);

            var rPr = new XElement(W + "rPr",
                new XElement(W + "rFonts",
                    new XAttribute(W + "ascii", latinFont), new XAttribute(W + "hAnsi", latinFont), new XAttribute(W + "eastAsia", cjkFont)),
                new XElement(W + ColorAttributeName, new XAttribute(W + "val", color)),
                new XElement(W + "sz", new XAttribute(W + "val", HalfPoints(size))),
                new XElement(W + "szCs", new XAttribute(W + "val", HalfPoints(size))));
            if (bold) rPr.Add(new XElement(W + "b"));

            return new XElement(W + "style",
                new XAttribute(W + "type", "paragraph"),
                new XAttribute(W + "styleId", id),
                id == NormalStyleName ? new XAttribute(W + "default", "1") : null,
                new XElement(W + "name", new XAttribute(W + "val", name)), pPr, rPr);
        }

        private XElement TableBorder(string name) => new(W + name,
            new XAttribute(W + "val", SingleBorderValue),
            new XAttribute(W + "sz", "4"),
            new XAttribute(W + SpaceAttributeName, "0"),
            new XAttribute(W + ColorAttributeName, _template.Palette.Border.Hex));

        private XElement QuoteBorder(string name) => new(W + name,
            new XAttribute(W + "val", SingleBorderValue),
            new XAttribute(W + "sz", Math.Max(2, (int)Math.Round(_template.Layout.QuoteBarWidthPoints * 8))),
            new XAttribute(W + SpaceAttributeName, "0"),
            new XAttribute(W + ColorAttributeName, _resolvedPalette.QuoteBar.Hex));

        private static XElement HiddenBorder(string name) => new(W + name,
            new XAttribute(W + "val", "nil"));

        private static XElement CellMargin(string name, double points) => new(W + name,
            new XAttribute(W + "w", PointsToTwips(points)),
            new XAttribute(W + "type", "dxa"));

        private static XElement CodePaddingBorder(string name, double spacePoints, string color) => new(W + name,
            new XAttribute(W + "val", SingleBorderValue),
            new XAttribute(W + "sz", "2"),
            new XAttribute(W + SpaceAttributeName, Math.Max(0, (int)Math.Round(spacePoints))),
            new XAttribute(W + ColorAttributeName, color));

        private XElement ParagraphProperties(string style, int indentTwips, bool bodyParagraph = false)
        {
            var pPr = new XElement(W + "pPr", StyleReference(style));
            if (indentTwips > 0) pPr.Add(new XElement(W + "ind", new XAttribute(W + "left", indentTwips)));
            else if (bodyParagraph && _template.Layout.FirstLineIndentPoints > 0)
                pPr.Add(new XElement(W + "ind", new XAttribute(W + "firstLine", PointsToTwips(_template.Layout.FirstLineIndentPoints * _scale))));
            if (bodyParagraph && _template.Layout.JustifyBody)
                pPr.Add(new XElement(W + "jc", new XAttribute(W + "val", "both")));
            if (!bodyParagraph && style == NormalStyleName && indentTwips > 0)
                pPr.Add(new XElement(W + SpacingElementName,
                    new XAttribute(W + AfterAttributeName, 0),
                    new XAttribute(W + "line", PointsToTwips(_layout.BodyLineHeightPoints)),
                    new XAttribute(W + LineRuleAttributeName, ExactLineRuleValue)));
            return pPr;
        }

        private XElement CreateSectionProperties(MarkdownColumnLayout? columns = null, bool isFirst = true)
        {
            int width = _paper == MarkdownPdfOptions.PaperLetter ? 12240 : 11906;
            int height = _paper == MarkdownPdfOptions.PaperLetter ? 15840 : 16838;
            return new XElement(W + "sectPr",
                isFirst && _template.Layout.PageNumbers
                    ? new XElement(W + "footerReference", new XAttribute(W + "type", "default"), new XAttribute(R + "id", FooterRelationshipId))
                    : null,
                isFirst ? null : new XElement(W + "type", new XAttribute(W + "val", "continuous")),
                new XElement(W + "pgSz", new XAttribute(W + "w", width), new XAttribute(W + "h", height)),
                new XElement(W + "pgMar",
                    new XAttribute(W + "top", PointsToTwips(_template.Layout.EffectiveMarginTopPoints)),
                    new XAttribute(W + RightSideName, PointsToTwips(_template.Layout.EffectiveMarginRightPoints)),
                    new XAttribute(W + BottomSideName, PointsToTwips(_template.Layout.EffectiveMarginBottomPoints)),
                    new XAttribute(W + "left", PointsToTwips(_template.Layout.EffectiveMarginLeftPoints)),
                    new XAttribute(W + "header", 720), new XAttribute(W + "footer", 720), new XAttribute(W + "gutter", 0)),
                columns is null
                    ? null
                    : new XElement(W + "cols",
                        new XAttribute(W + "num", columns.Count),
                        new XAttribute(W + SpaceAttributeName, PointsToTwips(columns.GapPoints))));
        }

        private static XElement PartType(string partName, string wordType) => new(
            XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types") + "Override",
            new XAttribute("PartName", partName),
            new XAttribute(ContentTypeAttributeName, "application/vnd.openxmlformats-officedocument.wordprocessingml." + wordType));

        private XDocument CreateContentTypes()
        {
            XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types";
            var types = new XElement(ct + "Types",
                new XElement(ct + "Default", new XAttribute("Extension", "rels"), new XAttribute(ContentTypeAttributeName, "application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(ct + "Default", new XAttribute("Extension", "xml"), new XAttribute(ContentTypeAttributeName, "application/xml")),
                PartType("/word/document.xml", "document.main+xml"),
                PartType("/word/styles.xml", "styles+xml"));
            if (_numberingInstances.Count > 0)
                types.Add(PartType("/word/numbering.xml", "numbering+xml"));
            if (_template.Layout.PageNumbers)
                types.Add(PartType("/word/" + FooterFileName, "footer+xml"));
            foreach (ImagePart image in _images.GroupBy(i => Path.GetExtension(i.FileName), StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
                types.Add(new XElement(ct + "Default", new XAttribute("Extension", Path.GetExtension(image.FileName).TrimStart('.')), new XAttribute(ContentTypeAttributeName, image.ContentType)));
            return new XDocument(new XDeclaration("1.0", XmlEncodingName, "yes"), types);
        }

        private XDocument CreateNumbering()
        {
            var numbering = new XElement(W + "numbering", new XAttribute(XNamespace.Xmlns + "w", W));
            numbering.Add(CreateAbstractNumbering(0, ordered: false));
            numbering.Add(CreateAbstractNumbering(1, ordered: true));
            foreach (NumberingInstance instance in _numberingInstances)
            {
                var num = new XElement(W + "num",
                    new XAttribute(W + "numId", instance.NumberingId),
                    new XElement(W + "abstractNumId", new XAttribute(W + "val", instance.Ordered ? 1 : 0)));
                // Lists share one definition, so without a start of its own a list counts on from the one before it.
                if (instance.Ordered)
                {
                    num.Add(new XElement(W + "lvlOverride",
                        new XAttribute(W + "ilvl", instance.Level),
                        new XElement(W + "startOverride", new XAttribute(W + "val", instance.Start))));
                }
                numbering.Add(num);
            }
            return new XDocument(new XDeclaration("1.0", XmlEncodingName, "yes"), numbering);
        }

        private XElement CreateAbstractNumbering(int abstractId, bool ordered)
        {
            var abstractNum = new XElement(W + "abstractNum",
                new XAttribute(W + "abstractNumId", abstractId),
                new XElement(W + "multiLevelType", new XAttribute(W + "val", "hybridMultilevel")));
            for (int level = 0; level <= 8; level++)
            {
                int left = PointsToTwips((level + 1) * _layout.ListIndentPoints);
                string levelText = ordered ? $"%{level + 1}." : "•";
                var lvl = new XElement(W + "lvl",
                    new XAttribute(W + "ilvl", level),
                    new XElement(W + "start", new XAttribute(W + "val", 1)),
                    new XElement(W + "numFmt", new XAttribute(W + "val", ordered ? "decimal" : "bullet")),
                    new XElement(W + "lvlText", new XAttribute(W + "val", levelText)),
                    new XElement(W + "lvlJc", new XAttribute(W + "val", "left")),
                    new XElement(W + "pPr",
                        new XElement(W + "tabs", new XElement(W + "tab", new XAttribute(W + "val", "num"), new XAttribute(W + "pos", left))),
                        new XElement(W + "ind", new XAttribute(W + "left", left), new XAttribute(W + "hanging", PointsToTwips(_layout.ListIndentPoints)))));
                if (!ordered)
                {
                    lvl.Add(new XElement(W + "rPr",
                        new XElement(W + "rFonts",
                            new XAttribute(W + "ascii", "Segoe UI Symbol"),
                            new XAttribute(W + "hAnsi", "Segoe UI Symbol"))));
                }
                abstractNum.Add(lvl);
            }
            return abstractNum;
        }

        private static XDocument CreateRootRelationships()
        {
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            return new XDocument(new XDeclaration("1.0", XmlEncodingName, "yes"),
                new XElement(rel + "Relationships",
                    new XElement(rel + RelationshipElementName,
                        new XAttribute("Id", "rId1"),
                        new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                        new XAttribute(TargetAttributeName, "word/document.xml"))));
        }

        private XDocument CreateDocumentRelationships()
        {
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            var root = new XElement(rel + "Relationships",
                new XElement(rel + RelationshipElementName,
                    new XAttribute("Id", "rIdStyles"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles"),
                    new XAttribute(TargetAttributeName, "styles.xml")));
            if (_numberingInstances.Count > 0)
                root.Add(new XElement(rel + RelationshipElementName,
                    new XAttribute("Id", "rIdNumbering"),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering"),
                    new XAttribute(TargetAttributeName, "numbering.xml")));
            if (_template.Layout.PageNumbers)
                root.Add(new XElement(rel + RelationshipElementName,
                    new XAttribute("Id", FooterRelationshipId),
                    new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer"),
                    new XAttribute(TargetAttributeName, FooterFileName)));
            foreach (Relationship relationship in _relationships)
            {
                var element = new XElement(rel + RelationshipElementName,
                    new XAttribute("Id", relationship.Id),
                    new XAttribute("Type", relationship.Type),
                    new XAttribute(TargetAttributeName, relationship.Target));
                if (relationship.External) element.Add(new XAttribute("TargetMode", "External"));
                root.Add(element);
            }
            return new XDocument(new XDeclaration("1.0", XmlEncodingName, "yes"), root);
        }

        private string AddRelationship(string type, string target, bool external)
        {
            string id = "rId" + _nextRelationshipId++;
            _relationships.Add(new Relationship(id, type, target, external));
            return id;
        }

        private static void WriteXml(ZipArchive archive, string name, XDocument document)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using Stream stream = entry.Open();
            var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false, CloseOutput = false };
            using XmlWriter writer = XmlWriter.Create(stream, settings);
            document.Save(writer);
        }

        private static void MakeRunsBold(XElement paragraph)
        {
            foreach (XElement run in paragraph.Descendants(W + "r"))
            {
                XElement? rPr = run.Element(W + "rPr");
                if (rPr is null)
                {
                    rPr = new XElement(W + "rPr");
                    run.AddFirst(rPr);
                }
                if (rPr.Element(W + "b") is null) rPr.Add(new XElement(W + "b"));
            }
        }

        private static bool IsWebUrl(string? value) =>
            Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

        private static string NormalizeDisplayGlyphs(string text) => text;

        private static string NormalizeNewlines(string value) =>
            value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

        private static string StripHtml(string value)
        {
            var builder = new StringBuilder(value.Length);
            bool inside = false;
            foreach (char ch in value)
            {
                if (ch == '<') { inside = true; continue; }
                if (ch == '>') { inside = false; continue; }
                if (!inside) builder.Append(ch);
            }
            return builder.ToString().Trim();
        }

        /// <summary>
        /// Templates name the Kai font after its file; Word knows it only by its family name and would show another font.
        /// </summary>
        private static string WordFontName(string family) => family == "KaiU" ? "DFKai-SB" : family;

        private static XElement StyleReference(string style) =>
            new(W + ParagraphStyleElementName, new XAttribute(W + "val", style));

        /// <summary>Text and pictures use this width from now on: the page, or one column of it.</summary>
        private void UseWidth(double widthPoints) => _flowWidthPoints = widthPoints;

        private static string HalfPoints(double points) => Math.Max(2, (int)Math.Round(points * 2)).ToString();
        private static int PointsToTwips(double points) => Math.Max(0, (int)Math.Round(points * 20));

        private sealed record Relationship(string Id, string Type, string Target, bool External);
        private sealed record ImagePart(string SourcePath, string FileName, string ContentType);
        private sealed record NumberingInstance(int NumberingId, bool Ordered, int Level, int Start);
    }
}
