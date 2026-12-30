using System.IO.Compression;
using System.Xml.Linq;
using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterMarkdownInlineTextTests(TestRunner runner)
    {
        runner.Run("Markdown text: nothing that is written disappears", TestMarkdownInlineText);
        runner.Run("Markdown text: HTML tags give the formats that Markdown has no sign for", TestMarkdownInlineTags);
        runner.Run("Markdown text: a block of HTML keeps its words", TestMarkdownHtmlText);
        runner.Run("Markdown to Word: links lead to addresses, files, mail and headings", TestMarkdownWordLinks);
        runner.Run("Markdown to Word: notes stand at the foot of the page", TestMarkdownWordNotes);
        runner.Run("Markdown to Word: settings at the start are a property and not text", TestMarkdownWordFrontMatter);
    }

    private static IReadOnlyList<MarkdownInlinePiece> ReadMarkdownPieces(string markdown) =>
        MarkdownInlineReader.Read(MarkdownSyntax.Parse(markdown).OfType<Markdig.Syntax.LeafBlock>().First().Inline);

    private static void TestMarkdownInlineText()
    {
        (string Markdown, string Text)[] cases =
        [
            ("還有 {count} 個檔案", "還有 {count} 個檔案"),
            ("Modules/<Capability>/Application", "Modules/<Capability>/Application"),
            ("A &amp; B &copy; 2026", "A & B © 2026"),
            ("看 <https://example.com> 吧", "看 https://example.com 吧"),
            ("公式 $x^2$ 在這", "公式 x^2 在這"),
            ("標題 {#id .big}", "標題"),
            ("a<br>\nb", "a b"),
            ("a<!-- 不顯示 -->b", "ab")
        ];
        foreach ((string markdown, string text) in cases)
            Assert.Equal(text, MarkdownInlineReader.TextOf(ReadMarkdownPieces(markdown)).Trim());

        Assert.Equal("A. Author", MarkdownInlineReader.ReadText(
            Markdig.Syntax.MarkdownObjectExtensions.Descendants<Markdig.Syntax.ParagraphBlock>(MarkdownSyntax.Parse("1. A. Author")).Single().Inline));
    }

    private static void TestMarkdownInlineTags()
    {
        IReadOnlyList<MarkdownInlinePiece> pieces = ReadMarkdownPieces("a<b>b<sup>c</sup></b><kbd>d</kbd>~~e~~**$f$**");

        (string Text, MarkdownTextFormats Format)[] read = [.. pieces.Select(piece => (MarkdownInlineReader.TextOf([piece]), piece.Format))];
        (string, MarkdownTextFormats)[] expected =
        [
            ("a", MarkdownTextFormats.None),
            ("b", MarkdownTextFormats.Bold),
            ("c", MarkdownTextFormats.Bold | MarkdownTextFormats.Superscript),
            ("d", MarkdownTextFormats.Code),
            ("e", MarkdownTextFormats.Strikethrough),
            ("f", MarkdownTextFormats.Bold)
        ];
        Assert.Equal(string.Join(' ', expected), string.Join(' ', read));
    }

    private static void TestMarkdownHtmlText()
    {
        Assert.Equal("Clickra & more", MarkdownHtmlTags.ReadText("<h1 align=\"center\">Clickra &amp; <b>more</b></h1>\n<!-- a > b -->"));
        Assert.True(MarkdownHtmlTags.IsTag("DIV") && !MarkdownHtmlTags.IsTag("name"), "Only what HTML has is a tag.");
    }

    private static (XDocument Document, string Relationships, ZipArchive Archive) ConvertMarkdownText(string directory, string markdown)
    {
        string input = Path.Combine(directory, "text.md");
        string output = Path.Combine(directory, "text.docx");
        File.WriteAllText(input, markdown);
        ConvertMarkdownToWord(input, output, MarkdownPdfOptions.Create());
        ZipArchive archive = ZipFile.OpenRead(output);
        return (ReadXml(archive, WordDocumentPart), ReadAllText(archive.GetEntry("word/_rels/document.xml.rels")!), archive);
    }

    private static void TestMarkdownWordLinks() => RunWithTempDirectory(directory =>
    {
        (XDocument document, string relationships, ZipArchive archive) = ConvertMarkdownText(directory,
            "# 開始\n\n[網站](https://example.com \"提示\") [檔案](docs/a.md) <me@example.com> [下面](#結尾) [沒有](#nowhere)\n\n## 結尾\n");
        using ZipArchive opened = archive;
        XNamespace w = WordprocessingNamespace;

        foreach (string address in new[] { "https://example.com", "docs/a.md", "mailto:me@example.com" })
            AssertHolds($"Target=\"{address}\"", relationships);
        XElement inside = document.Descendants(w + "hyperlink").Single(link => link.Attribute(w + "anchor") is not null);
        string bookmark = inside.Attribute(w + "anchor")!.Value;
        XElement heading = document.Descendants(w + "bookmarkStart").Single(start => start.Attribute(w + "name")!.Value == bookmark).Parent!;
        Assert.Equal("結尾", heading.Value);
        Assert.Equal("提示", document.Descendants(w + "hyperlink").First().Attribute(w + "tooltip")!.Value);
        Assert.True(document.Root!.Value.Contains("沒有", StringComparison.Ordinal), "A link that leads nowhere is still text.");
    });

    private static void TestMarkdownWordNotes() => RunWithTempDirectory(directory =>
    {
        (XDocument document, _, ZipArchive archive) = ConvertMarkdownText(directory, "一[^a]二[^b]三[^a]\n\n[^a]: 甲 [連結](https://example.com)\n[^b]: 乙\n");
        using ZipArchive opened = archive;
        XNamespace w = WordprocessingNamespace;

        XDocument notes = ReadXml(archive, "word/footnotes.xml");
        Assert.Equal("甲 連結|乙", string.Join('|', notes.Descendants(w + "footnote")
            .Where(note => note.Attribute(w + "type") is null).Select(note => note.Value.Trim())));
        AssertHolds("Target=\"https://example.com\"", ReadAllText(archive.GetEntry("word/_rels/footnotes.xml.rels")!));
        // Word takes one mark for a note. The second place repeats its number.
        Assert.Equal(2, document.Descendants(w + "footnoteReference").Count());
        XElement field = document.Descendants(w + "fldSimple").Single();
        string bookmark = document.Descendants(w + "bookmarkStart").Single().Attribute(w + "name")!.Value;
        AssertHolds($"NOTEREF {bookmark} ", field.Attribute(w + "instr")!.Value);
        Assert.Equal("1", field.Value);
    });

    private static void TestMarkdownWordFrontMatter() => RunWithTempDirectory(directory =>
    {
        (XDocument document, _, ZipArchive archive) = ConvertMarkdownText(directory, "---\ntitle: 標題\n---\n\n內容\n");
        using ZipArchive opened = archive;
        Assert.Equal("內容", document.Root!.Value);
        AssertHolds("title: 標題", ReadAllText(archive.GetEntry("docProps/custom.xml")!));
    });
}
