using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Clickra.Core.Processors;

namespace Clickra.Core.Tests;

/// <summary>What Word needs from a document that Clickra writes, for every Markdown template.</summary>
static partial class TestSuite
{
    private const string WideTable = "| A | B | C | D |\n| --- | --- | --- | --- |\n| one | two | three | four |";
    private const string NarrowTable = "| A | B |\n| --- | --- |\n| one | two |";

    public static void RegisterMarkdownWordFormatTests(TestRunner runner)
    {
        runner.Run("Markdown to Word: a picture is not cut off by the line height", () =>
            RunWithTempDirectory(tempDir =>
            {
                using (var bitmap = new Bitmap(80, 60))
                    bitmap.Save(Path.Combine(tempDir, "diagram.png"), ImageFormat.Png);
                foreach (string theme in new[] { MarkdownPdfOptions.ThemeDefault, MarkdownPdfOptions.ThemeMinimal, MarkdownPdfOptions.ThemeAcademic })
                {
                    XDocument document = ConvertToWordDocument(tempDir, "Before ![Diagram](diagram.png) after.", theme, out _, out _);
                    XNamespace w = WordprocessingNamespace;
                    XElement paragraph = document.Descendants(w + "drawing").Single().Ancestors(w + "p").First();
                    Assert.Equal("atLeast", paragraph.Element(w + "pPr")?.Element(w + "spacing")?.Attribute(w + "lineRule")?.Value ?? "");
                }
            }));

        runner.Run("Markdown to Word: every ordered list starts with its own number", () =>
            RunWithTempDirectory(tempDir =>
            {
                ConvertToWordDocument(tempDir, "1. one\n2. two\n\ntext\n\n1. again\n\ntext\n\n5. five", MarkdownPdfOptions.ThemeDefault, out XDocument numbering, out _);
                XNamespace w = WordprocessingNamespace;
                Assert.Equal("1,1,5", string.Join(",", numbering.Descendants(w + "startOverride").Select(start => start.Attribute(w + "val")!.Value)));
            }));

        runner.Run("Markdown to Word: a reference keeps the initial of its author", () =>
            RunWithTempDirectory(tempDir =>
            {
                XDocument document = ConvertToWordDocument(tempDir, "1. A. Author, \"Title\"\n2. B. Writer", MarkdownPdfOptions.ThemeAcademic, out _, out _);
                XNamespace w = WordprocessingNamespace;
                string text = string.Concat(document.Descendants(w + "t").Select(element => element.Value));
                Assert.True(text.Contains("A. Author", StringComparison.Ordinal) && text.Contains("B. Writer", StringComparison.Ordinal),
                    $"Author initials must not be read as list letters; actual: {text}");
            }));

        runner.Run("Markdown to Word: properties stand in the order of the file format", () =>
            RunWithTempDirectory(tempDir =>
            {
                string markdown = $"# T\n\nBody.\n\n- item\n  - nested\n\n> quote\n\n```\ncode\n```\n\n`inline`\n\n{NarrowTable}\n\n{WideTable}";
                string[] order = ["pStyle", "keepNext", "numPr", "pBdr", "shd", "spacing", "ind", "jc", "sectPr"];
                foreach (string theme in new[] { MarkdownPdfOptions.ThemeDefault, MarkdownPdfOptions.ThemeAcademic })
                {
                    XDocument document = ConvertToWordDocument(tempDir, markdown, theme, out _, out XDocument styles);
                    XNamespace w = WordprocessingNamespace;
                    foreach (XElement properties in document.Descendants(w + "pPr").Concat(styles.Descendants(w + "pPr")))
                    {
                        List<int> positions = properties.Elements().Select(element => Array.IndexOf(order, element.Name.LocalName)).ToList();
                        Assert.True(positions.All(position => position >= 0) && positions.SequenceEqual(positions.Distinct().OrderBy(position => position)),
                            $"Paragraph properties are out of order in {theme}: {string.Join(" ", properties.Elements().Select(element => element.Name.LocalName))}");
                    }
                }
            }));
    }

    private static XDocument ConvertToWordDocument(
        string tempDir, string markdown, string theme, out XDocument numbering, out XDocument styles)
    {
        string input = Path.Combine(tempDir, "paper.md");
        string output = Path.Combine(tempDir, "paper.docx");
        File.WriteAllText(input, markdown);
        ConvertMarkdownToWord(input, output, MarkdownPdfOptions.Create(theme));
        using ZipArchive archive = ZipFile.OpenRead(output);
        numbering = archive.GetEntry("word/numbering.xml") is null ? new XDocument() : ReadXml(archive, "word/numbering.xml");
        styles = ReadXml(archive, WordStylesPart);
        return ReadXml(archive, WordDocumentPart);
    }
}
