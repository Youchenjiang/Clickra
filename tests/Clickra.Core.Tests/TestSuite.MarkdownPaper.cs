using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Clickra.Core.Modules.Doc.Shared.Processing;
using Clickra.Core.Processors;
using Markdig;
using Markdig.Syntax;

namespace Clickra.Core.Tests;

/// <summary>The Academic template as a two-column paper, in Word and PDF.</summary>
static partial class TestSuite
{
    public static void RegisterMarkdownPaperTests(TestRunner runner)
    {
        RegisterPaperPlanTests(runner);
        RegisterPaperWordTests(runner);
        RegisterPaperPdfTests(runner);
    }

    private static IReadOnlyList<MarkdownFlowItem> PlanPaper(string markdown, params (string Url, double Width, double Height)[] pictures)
    {
        MarkdownDocument document = Markdown.Parse(markdown, new MarkdownPipelineBuilder().UseAdvancedExtensions().Build());
        return MarkdownPaperFlow.Plan(document, MarkdownTemplateCatalog.Academic.Layout.Columns!, 240, url =>
        {
            var picture = pictures.FirstOrDefault(item => item.Url == url);
            return picture.Url is null ? null : new MarkdownPictureSize(picture.Width, picture.Height);
        });
    }

    private static void RegisterPaperPlanTests(TestRunner runner)
    {
        runner.Run("Markdown paper: only the Academic template is a paper", () =>
        {
            MarkdownLayout academic = MarkdownTemplateCatalog.Academic.Layout;
            Assert.True(academic.Columns is { Count: 2 } && academic.RuledTables && academic.PageNumbers,
                "Academic must have two columns, three-line tables and page numbers.");
            Assert.True(new[] { MarkdownTemplateCatalog.Default, MarkdownTemplateCatalog.Minimal }
                    .All(template => template.Layout is { Columns: null, RuledTables: false, PageNumbers: false }),
                "Default and Minimal must stay in one column.");
        });

        runner.Run("Markdown paper: the title and wide tables go across the page", () =>
        {
            IReadOnlyList<MarkdownFlowItem> items = PlanPaper(
                $"# Title\n\nBody.\n\n---\n\n# Second\n\n{NarrowTable}\n\n## Results\n\n{WideTable}\n\nEnd.");
            Assert.Equal("Title,Block,Block,Table,Block,Table,Block", string.Join(",", items.Select(item => item.Kind)));
            Assert.Equal("True,False,False,False,True,True,False", string.Join(",", items.Select(item => item.AcrossPage)));
        });

        runner.Run("Markdown paper: a caption moves with its table and a sentence stays in the text", () =>
        {
            Assert.True(PlanPaper($"表 1\u3000各項數量\n\n{WideTable}").Single().Caption is not null, "A caption must belong to the table below it.");
            Assert.True(PlanPaper($"Table 2. Results of each run.\n\n{WideTable}").Single().Caption is not null, "An English caption may end with a full stop.");
            IReadOnlyList<MarkdownFlowItem> sentence = PlanPaper($"表 1 列出各項數量。\n\n{WideTable}");
            Assert.True(sentence.Count == 2 && sentence[1].Caption is null, "A sentence about a table is body text.");
        });

        runner.Run("Markdown paper: only pictures that are wide and larger than a column go across the page", () =>
        {
            static MarkdownFlowItem Figure(double width, double height, string text = "Flow") =>
                PlanPaper($"![{text}](a.png)", ("a.png", width, height)).Single();
            Assert.True(Figure(900, 400) is { Kind: MarkdownFlowKind.Figure, AcrossPage: true }, "A wide picture must go across the page.");
            Assert.False(Figure(200, 80).AcrossPage, "A small picture must stay in its column.");
            Assert.False(Figure(900, 900).AcrossPage, "A square picture must stay in its column.");
            Assert.True(Figure(900, 400).Caption is not null, "The text of a picture is its caption.");
            Assert.True(Figure(900, 400, "a.png").Caption is null && Figure(900, 400, "image-20260101").Caption is null,
                "A file name or a generated name is not a caption.");
            Assert.True(PlanPaper("![Flow](missing.png)").Single().Kind == MarkdownFlowKind.Block, "A missing picture stays body text.");
            Assert.True(PlanPaper("![Flow](a.png)\n\n圖 1\u3000流程", ("a.png", 900, 400)).Count == 1, "A written caption below the picture belongs to it.");
        });

        runner.Run("Markdown paper: a JSON template can choose one or two columns", () =>
            RunWithTempDirectory(tempDir =>
            {
                MarkdownDocumentTemplate Load(string json)
                {
                    string path = Path.Combine(tempDir, "columns.json");
                    File.WriteAllText(path, json);
                    return MarkdownTemplateFile.Load(path);
                }
                Assert.True(Load("""{"version":1,"base":"academic"}""").Layout.Columns is { Count: 2 }, "The academic base brings two columns.");
                Assert.True(Load("""{"version":1,"base":"academic","layout":{"columns":1}}""").Layout.Columns is { Count: 1 }, "One column must be possible.");
                Assert.True(Load("""{"version":1,"layout":{"columns":1}}""").Layout.Columns is null, "Other bases stay as they are.");
                Assert.Throws<InvalidDataException>(() => Load("""{"version":1,"layout":{"columns":2}}"""));
                Assert.Throws<InvalidDataException>(() => Load("""{"version":1,"base":"academic","layout":{"columns":3}}"""));
            }));
    }

    private static void RegisterPaperWordTests(TestRunner runner)
    {
        runner.Run("Markdown paper: Word changes the number of columns without a page break", () =>
            RunWithTempDirectory(tempDir =>
            {
                XDocument document = ConvertToWordDocument(
                    tempDir, $"# Title\n\nBody.\n\n{WideTable}\n\nEnd.", MarkdownPdfOptions.ThemeAcademic, out _, out _);
                XNamespace w = WordprocessingNamespace;
                List<XElement> sections = document.Descendants(w + "sectPr").ToList();
                Assert.Equal("1,2,1,2", string.Join(",", sections.Select(section => section.Element(w + "cols")?.Attribute(w + "num")?.Value ?? "1")));
                Assert.True(sections.Skip(1).All(section => section.Element(w + "type")?.Attribute(w + "val")?.Value == "continuous"),
                    "Every later section must continue on the same page.");
                Assert.True(sections[0].Element(w + "footerReference") is not null, "The first section must bring the page number.");
                Assert.Equal(1, document.Root!.Element(w + "body")!.Elements(w + "sectPr").Count());
            }));

        runner.Run("Markdown paper: Word tables have three lines and repeat their header", () =>
            RunWithTempDirectory(tempDir =>
            {
                XDocument document = ConvertToWordDocument(
                    tempDir, WideTable + "\n| five | six | seven | eight |", MarkdownPdfOptions.ThemeAcademic, out _, out _);
                XNamespace w = WordprocessingNamespace;
                List<XElement> rows = document.Descendants(w + "tr").ToList();
                string Rule(int row, string side) => rows[row].Elements(w + "tc").First()
                    .Element(w + "tcPr")!.Element(w + "tcBorders")?.Element(w + side)?.Attribute(w + "sz")?.Value ?? "none";
                Assert.Equal("12", Rule(0, "top"));
                Assert.Equal("6", Rule(0, WordBottomSideName));
                Assert.Equal("none", Rule(1, WordBottomSideName));
                Assert.Equal("12", Rule(2, WordBottomSideName));
                Assert.True(rows[0].Element(w + "trPr")?.Element(w + "tblHeader") is not null, "The header must repeat on the next page.");
                Assert.False(document.Descendants(w + "tcBorders").Elements().Any(border => border.Name == w + "left" || border.Name == w + WordRightSideName),
                    "A three-line table has no vertical lines.");
            }));
    }

    private static UglyToad.PdfPig.PdfDocument ConvertToPaperPdf(string tempDir, string markdown)
    {
        string input = Path.Combine(tempDir, "paper.md");
        string output = Path.Combine(tempDir, "paper.pdf");
        File.WriteAllText(input, markdown);
        ConvertMarkdownToPdf(input, output, MarkdownPdfOptions.Create(MarkdownPdfOptions.ThemeAcademic));
        return UglyToad.PdfPig.PdfDocument.Open(output);
    }

    private static string RepeatSentence(int count) =>
        string.Join(' ', Enumerable.Repeat("Plain words fill the lines of a narrow column in this paper.", count));

    private static void RegisterPaperPdfTests(TestRunner runner)
    {
        runner.Run("Markdown paper: PDF text runs in two columns below a title across the page", () =>
            RunWithTempDirectory(tempDir =>
            {
                using var pdf = ConvertToPaperPdf(tempDir, $"# WWWW\n\n{RepeatSentence(150)}");
                var page = pdf.GetPage(1);
                double middle = page.Width / 2;
                var title = page.Letters.Where(letter => letter.Value == "W").ToList();
                double titleCenter = (title.Min(letter => letter.BoundingBox.Left) + title.Max(letter => letter.BoundingBox.Right)) / 2;
                Assert.True(Math.Abs(titleCenter - middle) < 2, $"The title must be centered on the page; center={titleCenter:0.##}, middle={middle:0.##}.");
                double titleBottom = title.Min(letter => letter.BoundingBox.Bottom);
                var body = page.Letters.Where(letter => letter.BoundingBox.Bottom < titleBottom - 5 && letter.BoundingBox.Bottom > 50 && letter.Value != " ").ToList();
                Assert.True(body.Any(letter => letter.BoundingBox.Right < middle) && body.Any(letter => letter.BoundingBox.Left > middle),
                    "Body text must fill both columns.");
                Assert.False(body.Any(letter => letter.BoundingBox.Left < middle && letter.BoundingBox.Right > middle),
                    "No body text may cross the space between the columns.");
            }));

        runner.Run("Markdown paper: PDF columns above a wide table end at the same height", () =>
            RunWithTempDirectory(tempDir =>
            {
                using var pdf = ConvertToPaperPdf(tempDir, $"{RepeatSentence(24)}\n\n{WideTable.Replace("one", "ZZZ", StringComparison.Ordinal)}\n\nEnd.");
                var page = pdf.GetPage(1);
                double middle = page.Width / 2;
                double tableTop = page.Letters.Where(letter => letter.Value == "Z").Max(letter => letter.BoundingBox.Top);
                var above = page.Letters.Where(letter => letter.BoundingBox.Bottom > tableTop + 14 && letter.Value != " ").ToList();
                var right = above.Where(letter => letter.BoundingBox.Left > middle).ToList();
                Assert.True(right.Count > 0, "The text above the table must use both columns.");
                double leftEnd = above.Where(letter => letter.BoundingBox.Left < middle).Min(letter => letter.BoundingBox.Bottom);
                double rightEnd = right.Min(letter => letter.BoundingBox.Bottom);
                Assert.True(Math.Abs(leftEnd - rightEnd) < 26, $"Columns must end at about the same height; left={leftEnd:0.##}, right={rightEnd:0.##}.");
            }));

        runner.Run("Markdown paper: a long PDF table repeats its header and pages have numbers", () =>
            RunWithTempDirectory(tempDir =>
            {
                string rows = string.Join('\n', Enumerable.Range(1, 90).Select(i => $"| {i} | b | c | d |"));
                using var pdf = ConvertToPaperPdf(tempDir, $"| QQQ | B | C | D |\n| --- | --- | --- | --- |\n{rows}\n\nEnd.");
                var pages = pdf.GetPages().ToList();
                Assert.True(pages.Count >= 2, "The table must continue on a second page.");
                Assert.True(pages.Take(2).All(page => page.Text.Contains("QQQ", StringComparison.Ordinal)), "The header must repeat on the next page.");
                for (int i = 0; i < pages.Count; i++)
                {
                    string footer = string.Concat(pages[i].Letters.Where(letter => letter.BoundingBox.Bottom < 45).Select(letter => letter.Value)).Trim();
                    Assert.Equal((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), footer);
                }
            }));

        runner.Run("Markdown paper: closing punctuation does not start a PDF line", () =>
            RunWithTempDirectory(tempDir =>
            {
                string sentence = string.Concat(Enumerable.Range(1, 40).Select(i => new string('字', (i % 7) + 2) + "，"));
                using var pdf = ConvertToPaperPdf(tempDir, sentence);
                var firstOfLine = pdf.GetPage(1).Letters
                    .Where(letter => letter.BoundingBox.Bottom > 50 && letter.Value.Trim().Length > 0)
                    .GroupBy(letter => Math.Round(letter.StartBaseLine.Y))
                    .Select(line => line.MinBy(letter => letter.StartBaseLine.X)!.Value);
                Assert.False(firstOfLine.Contains("，"), "A comma must stay with the text before it.");
            }));
    }
}
