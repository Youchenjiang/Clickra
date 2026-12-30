using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Clickra.Core.Application;
using Clickra.Core.Processors;
using Clickra.Core.Modules.Doc.MarkdownWord.Processing;
using Clickra.Core.Modules.Doc.WordMarkdown.Application;
using Clickra.Core.Modules.Doc.WordMarkdown.Processing;
using Clickra.Shared;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string WordMarkdownNamespaces =
        "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" " +
        "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
        "xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\" " +
        "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" " +
        "xmlns:v=\"urn:schemas-microsoft-com:vml\" " +
        "xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"";
    private const string WordRelationshipTypes = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string WordBold = "<w:b/>";
    private const string BulletFormat = "bullet";
    private const string WordMarkdownPicture =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

    /// <summary>One of everything that Markdown has, written the way Clickra writes it.</summary>
    private const string EveryKindOfMarkdown = """
        ---
        title: 測試
        tags: [a, b]
        ---

        # 來回測試 Round trip

        第一段有 **粗體**、*斜體*、***粗斜體***、~~刪除線~~、`程式碼`、H<sub>2</sub>O、x<sup>2</sup>、<u>底線</u> 和 <mark>螢光筆</mark>。
        第二行接著寫，\
        第三行是硬換行。

        ## 連結與註腳

        看 [說明](docs/a%20b.md "提示")、[**粗體**的連結](https://example.com/x?a=1&b=2)、https://example.com/auto 和 <me@example.com>，跳到[清單](#清單-lists)。註腳[^1]，另一個[^2]，第一個再一次[^1]。

        ## 清單 Lists

        - 項目一
        - 項目二
          - 巢狀

            巢狀裡的第二段。

            ```python
            print("in list")
            ```
          - 巢狀二
            1. 編號
            2. 編號
        - 項目三

        3. 從三開始
        4. 第四項

        中間一段。

        1. 重新編號

        - [x] 完成的
        - [ ] 還沒做的

        ## 引言與提示

        > 引言第一段。
        >
        > > 巢狀引言
        >
        > - 引言裡的清單

        > [!NOTE]
        > 這是提示。

        ## 程式碼與公式

        ```csharp
        if (a < b && c > d)
        {
            // 註解  兩個空白

            Run();
        }
        ```

        ```
        沒有語言
        	tab
        ```

        行內 $E = mc^2$ 和 **$\frac{a}{b}$**。

        $$
        \int_0^1 x^2 \, dx = \frac{1}{3}
        $$

        ## 表格與圖片

        | 左 | 中 | 右 | 無 |
        | :--- | :---: | ---: | --- |
        | a | **b** | 1 | `x` |
        | 第一行<br>第二行 | c \| d | 22 | [連結](https://example.com) |
        |  | 空格 |  |  |

        ![小圖](pixel.png "標題")

        一行裡的圖 ![小](pixel.png) 在這裡。

        ---

        ###### 第六層 `碼` 和 *斜體*

        結尾有 {count} 個檔案，2 * 3 * 4，snake_case，C:\Users\me，5 < 6 && 7 > 6，$5 和 $6，路徑 a/\<name>/b。

        [^1]: 第一個註腳，有 **粗體** 和 [連結](https://example.com)。

        [^2]: 第二個註腳。

            註腳的第二段。

        """;

    public static void RegisterWordToMarkdownTests(TestRunner runner)
    {
        runner.Run("Word to Markdown: a document made from Markdown becomes the same Markdown again", TestWordMarkdownRoundTrip);
        runner.Run("Word to Markdown: text that only looks like Markdown stays text", TestWordMarkdownEscapes);
        runner.Run("Word to Markdown: formats end where Markdown can end them", TestWordMarkdownFormats);
        runner.Run("Word to Markdown: lists keep their levels and numbers", TestWordMarkdownLists);
        runner.Run("Word to Markdown: numbers that Markdown has no list for become text", TestWordMarkdownDrawnNumbers);
        runner.Run("Word to Markdown: large text is a heading when no styles are used", TestWordMarkdownVisualHeadings);
        runner.Run("Word to Markdown: fields, tracked changes and text boxes read as they look", TestWordMarkdownFields);
        runner.Run("Word to Markdown: a note with two marks is written once", TestWordMarkdownNotes);
        runner.Run("Word to Markdown: tables with merged cells keep their columns", TestWordMarkdownTables);
        runner.Run("Word to Markdown: formulas become LaTeX", TestWordMarkdownFormulas);
        runner.Run("Word to Markdown: code is found by its style or its font", TestWordMarkdownCode);
        runner.Run("Word to Markdown: pictures go next to the file unless they are there already", TestWordMarkdownPictures);
        runner.Run("Word to Markdown: an older document is saved as .docx first", TestWordMarkdownOldDocument);
        runner.Run("Word to Markdown: a file that is no Word document is explained", TestWordMarkdownUnreadable);
        runner.Run("Word to Markdown: the use case names its files and says what is missing", TestWordMarkdownUseCase);
    }

    private static string Paragraph(string text, string properties = "", string format = "") =>
        $"<w:p><w:pPr>{properties}</w:pPr>{Run(text, format)}</w:p>";

    private static string Run(string text, string format = "") =>
        $"<w:r><w:rPr>{format}</w:rPr><w:t xml:space=\"preserve\">{System.Security.SecurityElement.Escape(text)}</w:t></w:r>";

    private static string InList(int list, int level = 0) =>
        $"<w:numPr><w:ilvl w:val=\"{level}\"/><w:numId w:val=\"{list}\"/></w:numPr>";

    private static string ListLevel(int level, string format, string text, int indent) =>
        $"<w:lvl w:ilvl=\"{level}\"><w:start w:val=\"1\"/><w:numFmt w:val=\"{format}\"/><w:lvlText w:val=\"{text}\"/>" +
        $"<w:pPr><w:ind w:left=\"{indent}\" w:hanging=\"360\"/></w:pPr></w:lvl>";

    /// <summary>Every definition gets the list with the same number, from 1.</summary>
    private static string Numbering(params string[] definitions) =>
        string.Concat(definitions.Select((levels, i) => $"<w:abstractNum w:abstractNumId=\"{i + 1}\">{levels}</w:abstractNum>")) +
        string.Concat(definitions.Select((_, i) => $"<w:num w:numId=\"{i + 1}\"><w:abstractNumId w:val=\"{i + 1}\"/></w:num>"));

    private static string Style(string id, string name, string content = "") =>
        $"<w:style w:type=\"paragraph\" w:styleId=\"{id}\"><w:name w:val=\"{name}\"/>{content}</w:style>";

    private static string UseStyle(string id) => $"<w:pStyle w:val=\"{id}\"/>";

    /// <summary>Writes a document as Word or another program would, from the inner XML of its parts.</summary>
    private static string WriteWordDocument(
        string directory,
        string body,
        string styles = "",
        string numbering = "",
        string notes = "",
        string relationships = "",
        params (string Name, byte[] Content)[] files)
    {
        string path = Path.Combine(directory, "word.docx");
        File.Delete(path);
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        void Write(string name, byte[] content)
        {
            using Stream stream = archive.CreateEntry(name).Open();
            stream.Write(content);
        }

        void WritePart(string name, string root, string content) =>
            Write($"word/{name}.xml", Encoding.UTF8.GetBytes($"<w:{root} {WordMarkdownNamespaces}>{content}</w:{root}>"));

        static string Relate(string id, string type, string target) =>
            $"<Relationship Id=\"{id}\" Type=\"{WordRelationshipTypes}{type}\" Target=\"{target}\"/>";

        void WriteRelationships(string name, string content) => Write(name, Encoding.UTF8.GetBytes(
            $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{content}</Relationships>"));

        WriteRelationships("_rels/.rels", Relate("r1", "officeDocument", "word/document.xml"));
        WriteRelationships("word/_rels/document.xml.rels",
            Relate("s", "styles", "styles.xml") + Relate("n", "numbering", "numbering.xml") + Relate("f", "footnotes", "footnotes.xml") + relationships);
        WritePart("document", "document", $"<w:body>{body}</w:body>");
        WritePart("styles", "styles", styles);
        WritePart("numbering", "numbering", numbering);
        WritePart("footnotes", "footnotes", notes);
        foreach ((string name, byte[] content) in files) Write(name, content);
        return path;
    }

    private static string ConvertWordToMarkdown(string document, IOfficeConversionStrategy? word = null)
    {
        string output = Path.ChangeExtension(document, ".md");
        OfficeConversionStrategyResolver? engines = word is null
            ? null
            : new OfficeConversionStrategyResolver(word, new FakeOfficeStrategy("libreoffice", isReady: false));
        new WordToMarkdownProcessor(engines).Process(
            [document], output, new Dictionary<string, object> { [ExecutionLocalizationOptions.LanguageKey] = OfficeTestLanguage });
        return File.ReadAllText(output);
    }

    private static void AssertWordReadsAs(string expected, string directory, string body, string styles = "", string numbering = "") =>
        Assert.Equal(expected.ReplaceLineEndings("\n") + "\n", ConvertWordToMarkdown(WriteWordDocument(directory, body, styles, numbering)));

    private static void TestWordMarkdownRoundTrip() => RunWithTempDirectory(directory =>
    {
        string source = EveryKindOfMarkdown.ReplaceLineEndings("\n");
        string input = Path.Combine(directory, "source.md");
        File.WriteAllText(input, source);
        File.WriteAllBytes(Path.Combine(directory, "pixel.png"), Convert.FromBase64String(WordMarkdownPicture));
        string template = Path.Combine(directory, "template.docx");
        ConvertMarkdownToWord(input, template, MarkdownPdfOptions.Create(MarkdownPdfOptions.ThemeMinimal));

        (string Name, Dictionary<string, object> Options)[] templates =
        [
            (MarkdownPdfOptions.ThemeDefault, MarkdownPdfOptions.Create()),
            (MarkdownPdfOptions.ThemeMinimal, MarkdownPdfOptions.Create(MarkdownPdfOptions.ThemeMinimal)),
            (MarkdownPdfOptions.ThemeAcademic, MarkdownPdfOptions.Create(MarkdownPdfOptions.ThemeAcademic)),
            ("custom", MarkdownPdfOptions.Create(templatePath: template))
        ];
        foreach ((string name, Dictionary<string, object> options) in templates)
        {
            string document = Path.Combine(directory, name + ".docx");
            ConvertMarkdownToWord(input, document, options);
            string[] expected = source.Split('\n');
            string[] actual = ConvertWordToMarkdown(document).Split('\n');
            for (int i = 0; i < Math.Min(expected.Length, actual.Length); i++) Assert.Equal($"{name} {i}: {expected[i]}", $"{name} {i}: {actual[i]}");
            Assert.Equal(expected.Length, actual.Length);
        }
        Assert.Equal(0, Directory.GetDirectories(directory).Length);
    });

    private static void TestWordMarkdownEscapes() => RunWithTempDirectory(directory =>
    {
        string[] texts =
        [
            "**不是粗體** 和 *不是斜體*", "# 不是標題", "後面 [沒有](連結)", "+ 加號", "> 不是引言", "`不是程式碼`", "~~沒刪~~",
            "<b>標籤</b> 和 <名稱> 和 <name>", "&amp; 不是 &", "[^1] 不是註腳", "[x]: 不是定義", "$a$ 不是公式", "| 不是 | 表格 |", "反斜線 \\* 和 \\\\",
            "---", "===", "{#id} 和 {.class} 和 {count}", "```", "https://example.com/a_b_c", "a^b^c 和 H~2~O", "==不是螢光筆==", "++不是底線++", ":::", "\"\"引用\"\"",
            "![不是圖](x.png)", "1986. 那一年", "*[HTML]: 不是縮寫", ":smile:", "    四個空白", "^^^", "$$"
        ];
        string document = WriteWordDocument(directory, string.Concat(texts.Select(text => Paragraph(text) + Paragraph("間隔"))));

        string markdown = ConvertWordToMarkdown(document);

        // Read the Markdown the way any conversion does, and compare with what the document said.
        string again = Path.Combine(directory, "again.docx");
        ConvertMarkdownToWord(Path.ChangeExtension(document, ".md"), again, MarkdownPdfOptions.Create());
        using ZipArchive archive = ZipFile.OpenRead(again);
        XNamespace w = WordprocessingNamespace;
        string[] read = XDocument.Parse(ReadAllText(archive.GetEntry(WordDocumentPart)!)).Descendants(w + "p")
            .Select(paragraph => string.Concat(paragraph.Descendants(w + "t").Select(text => text.Value)))
            .Where(text => text.Length > 0 && text != "間隔").ToArray();
        string[] expected = texts.Select(text => text.Trim()).ToArray();
        Assert.Equal(string.Join('\n', expected), string.Join('\n', read));
        AssertHolds("\\<name>", markdown);
        AssertHolds("{count}", markdown);
    });

    private static void TestWordMarkdownFormats() => RunWithTempDirectory(directory =>
    {
        AssertWordReadsAs(
            """
            這是 **粗體** 字

            **注意**：後面接字

            前面**接字**後面

            **一起*斜*一起**

            第一行\
            第二行
            """,
            directory,
            $"<w:p>{Run("這是")}{Run(" 粗體 ", WordBold)}{Run("字")}</w:p>" +
            $"<w:p>{Run("注意：", WordBold)}{Run("後面接字")}</w:p>" +
            $"<w:p>{Run("前面")}{Run("接", WordBold)}{Run("字", WordBold)}{Run("後面")}</w:p>" +
            $"<w:p>{Run("一起", WordBold)}{Run("斜", WordBold + "<w:i/>")}{Run("一起", WordBold)}</w:p>" +
            $"<w:p>{Run("\u3000\u3000第一行")}<w:r><w:br/></w:r>{Run("第二行")}<w:r><w:br w:type=\"page\"/></w:r></w:p>");
    });

    private static void TestWordMarkdownLists() => RunWithTempDirectory(directory =>
    {
        string numbering = Numbering(
            ListLevel(0, BulletFormat, "•", 360) + ListLevel(1, BulletFormat, "o", 720),
            ListLevel(0, "decimal", "%1.", 360) + ListLevel(1, "lowerLetter", "%2)", 720),
            ListLevel(0, BulletFormat, " ", 360));
        const string atEdge = "<w:ind w:left=\"0\"/>";
        AssertWordReadsAs(
            """
            - 蘋果

              還是蘋果

              - 青蘋果
            - 香蕉

            1. 第一步
               1. 細節
            2. 第二步

            不在清單裡。

            3. 接著數

            一段

            - 貼邊的項目

            貼邊的段落

            - [x] 做完
            - [ ] 沒做

            又一段

            - 打字的項目
            - 第二個

            1. 打字的編號
            2. 第二個
            """,
            directory,
            Paragraph("蘋果", InList(1)) + Paragraph("還是蘋果", InList(3)) + Paragraph("青蘋果", InList(1, 1)) + Paragraph("香蕉", InList(1)) +
            Paragraph("第一步", InList(2)) + Paragraph("細節", InList(2, 1)) + Paragraph("第二步", InList(2)) +
            Paragraph("不在清單裡。") + Paragraph("接著數", InList(2)) + Paragraph("一段") +
            Paragraph("貼邊的項目", InList(1) + atEdge) + Paragraph("貼邊的段落") +
            Paragraph("☑ 做完", InList(1)) + Paragraph("☐ 沒做", InList(1)) + Paragraph("又一段") +
            Paragraph("• 打字的項目") + Paragraph("• 第二個") + Paragraph("1. 打字的編號") + Paragraph("2. 第二個"),
            numbering: numbering);
    });

    private static void TestWordMarkdownDrawnNumbers() => RunWithTempDirectory(directory =>
    {
        string numbering = Numbering(
            ListLevel(0, "taiwaneseCountingThousand", "第%1章", 0) + ListLevel(1, "decimal", "%1.%2", 0).Replace("<w:numFmt", "<w:isLgl/><w:numFmt", StringComparison.Ordinal),
            ListLevel(0, "ideographTraditional", "%1、", 360));
        string styles = Style("1", "heading 1", $"<w:pPr>{InList(1)}</w:pPr>") + Style("2", "heading 2", $"<w:pPr>{InList(1, 1)}</w:pPr>") + Style("t", "Title");
        AssertWordReadsAs(
            """
            # 論文題目

            # 第一章 緒論

            ## 1.1 動機

            # 第二章 方法

            ## 2.1 資料

            甲、第一點

            乙、第二點
            """,
            directory,
            Paragraph("論文題目", UseStyle("t")) + Paragraph("緒論", UseStyle("1")) + Paragraph("動機", UseStyle("2")) +
            Paragraph("方法", UseStyle("1"), WordBold) + Paragraph("資料", UseStyle("2")) +
            Paragraph("第一點", InList(2)) + Paragraph("第二點", InList(2)),
            styles,
            numbering);
    });

    private static void TestWordMarkdownVisualHeadings() => RunWithTempDirectory(directory =>
    {
        static string Sized(string text, int halfPoints) => Paragraph(text, "", $"<w:b/><w:sz w:val=\"{halfPoints}\"/>");
        string text = string.Concat(Enumerable.Repeat(Paragraph("這一段是普通的內文，字比標題小，也比標題長。", "", "<w:sz w:val=\"24\"/>"), 4));

        string markdown = ConvertWordToMarkdown(WriteWordDocument(directory, Sized("報告", 48) + text + Sized("第一節", 32) + text));

        AssertHolds("# 報告\n", markdown);
        AssertHolds("## 第一節\n", markdown);
        Assert.False(markdown.Contains("# 這一段", StringComparison.Ordinal), "The text itself is no heading.");
    });

    private static string Field(string instruction, string result) =>
        $"<w:r><w:fldChar w:fldCharType=\"begin\"/></w:r><w:r><w:instrText xml:space=\"preserve\"> {System.Security.SecurityElement.Escape(instruction)} </w:instrText></w:r>" +
        $"<w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>{Run(result)}<w:r><w:fldChar w:fldCharType=\"end\"/></w:r>";

    private static void TestWordMarkdownFields() => RunWithTempDirectory(directory =>
    {
        string box = $"<w:txbxContent>{Paragraph("方塊裡的字")}</w:txbxContent>";
        AssertWordReadsAs(
            """
            新增的文字，見圖 1 和[超連結](https://example.com/a "提示")。

            旁邊有方塊

            方塊裡的字

            結尾
            """,
            directory,
            "<w:sdt><w:sdtPr><w:docPartObj><w:docPartGallery w:val=\"Table of Contents\"/></w:docPartObj></w:sdtPr>" +
            $"<w:sdtContent>{Paragraph("緒論 1")}</w:sdtContent></w:sdt>" +
            $"<w:p><w:ins w:id=\"1\">{Run("新增的")}</w:ins><w:del w:id=\"2\"><w:r><w:delText>刪掉的</w:delText></w:r></w:del>{Run("文字，見圖 ")}" +
            $"{Field("SEQ 圖 \\* ARABIC", "1")}{Run(" 和")}{Field("HYPERLINK \"https://example.com/a\" \\o \"提示\"", "超連結")}{Run("。")}{Run("隱藏", "<w:vanish/>")}</w:p>" +
            $"<w:p>{Run("旁邊有方塊")}<w:r><mc:AlternateContent><mc:Choice><w:drawing>{box}</w:drawing></mc:Choice>" +
            $"<mc:Fallback><w:pict><v:shape>{box}</v:shape></w:pict></mc:Fallback></mc:AlternateContent></w:r></w:p>" +
            Paragraph("結尾"));
    });

    private static void TestWordMarkdownNotes() => RunWithTempDirectory(directory =>
    {
        const string body =
            "<w:p><w:r><w:t>一</w:t></w:r><w:bookmarkStart w:id=\"1\" w:name=\"_Ref1\"/><w:r><w:footnoteReference w:id=\"7\"/></w:r><w:bookmarkEnd w:id=\"1\"/>" +
            "<w:r><w:t>二</w:t></w:r>";
        string notes = $"<w:footnote w:id=\"7\"><w:p><w:r><w:footnoteRef/></w:r>{Run(" 說明")}</w:p></w:footnote>";
        const string expected = "一[^1]二[^1]\n\n[^1]: 說明\n";

        Assert.Equal(expected, ConvertWordToMarkdown(WriteWordDocument(directory, body + Field("NOTEREF _Ref1 \\f \\h", "1") + "</w:p>", notes: notes)));
        Assert.Equal(expected, ConvertWordToMarkdown(WriteWordDocument(
            directory, $"{body}<w:fldSimple w:instr=\" NOTEREF _Ref1 \\h \">{Run("1")}</w:fldSimple></w:p>", notes: notes)));
    });

    private static void TestWordMarkdownTables() => RunWithTempDirectory(directory =>
    {
        static string Cell(string content, string properties = "") => $"<w:tc><w:tcPr>{properties}</w:tcPr>{content}</w:tc>";
        static string Row(params string[] cells) => $"<w:tr>{string.Concat(cells)}</w:tr>";
        const string right = "<w:jc w:val=\"right\"/>";
        AssertWordReadsAs(
            """
            | 合併標題 |  | 數量 |
            | --- | --- | ---: |
            | 上<br>下 | a\|b | 1 |
            |  | • 一<br>• 二 | 2 |
            """,
            directory,
            "<w:tbl>" +
            Row(Cell(Paragraph("合併標題", "", WordBold), "<w:gridSpan w:val=\"2\"/>"), Cell(Paragraph("數量", "", WordBold))) +
            Row(Cell(Paragraph("上") + Paragraph("下"), "<w:vMerge w:val=\"restart\"/>"), Cell(Paragraph("a|b")), Cell(Paragraph("1", right))) +
            Row(Cell(Paragraph(""), "<w:vMerge/>"), Cell(Paragraph("一", InList(1)) + Paragraph("二", InList(1))), Cell(Paragraph("2", right))) +
            "</w:tbl>",
            numbering: Numbering(ListLevel(0, BulletFormat, "•", 360)));
    });

    private static void TestWordMarkdownFormulas() => RunWithTempDirectory(directory =>
    {
        static string Math(string text) => $"<m:r><m:t>{text}</m:t></m:r>";
        AssertWordReadsAs(
            """
            斜率 $\frac{a}{b}$ 是

            $$
            \sum_{i=1}^{n} x^{2}\le\alpha
            $$
            """,
            directory,
            $"<w:p>{Run("斜率 ")}<m:oMath><m:f><m:num>{Math("a")}</m:num><m:den>{Math("b")}</m:den></m:f></m:oMath>{Run(" 是")}</w:p>" +
            $"<w:p><m:oMathPara><m:oMath><m:nary><m:naryPr><m:chr m:val=\"∑\"/></m:naryPr><m:sub>{Math("i=1")}</m:sub><m:sup>{Math("n")}</m:sup>" +
            $"<m:e><m:sSup><m:e>{Math("x")}</m:e><m:sup>{Math("2")}</m:sup></m:sSup></m:e></m:nary>{Math("≤α")}</m:oMath></m:oMathPara></w:p>");
    });

    private static void TestWordMarkdownCode() => RunWithTempDirectory(directory =>
    {
        const string font = "<w:rFonts w:ascii=\"Consolas\"/>";
        const string line = "<w:r><w:br/></w:r>";
        AssertWordReadsAs(
            """
            ```
            def f():
                return 1

            f()
            ```

            執行 `f()` 就好

            ```
            a
            	b
            ```

            ```
            c
            d
            ```
            """,
            directory,
            Paragraph("def f():", "", font) + Paragraph("    return 1", "", font) + Paragraph("") + Paragraph("f()", "", font) +
            $"<w:p>{Run("執行 ")}{Run("f()", font)}{Run(" 就好")}</w:p>" +
            $"<w:p><w:pPr>{UseStyle("s")}</w:pPr>{Run("a")}{line}<w:r><w:tab/></w:r>{Run("b")}</w:p>" +
            $"<w:p><w:pPr>{UseStyle("s")}</w:pPr>{Run("c")}{line}{Run("d")}</w:p>",
            Style("s", "Source Code"));
    });

    private static void TestWordMarkdownPictures() => RunWithTempDirectory(directory =>
    {
        byte[] picture = Convert.FromBase64String(WordMarkdownPicture);
        const string body =
            "<w:p><w:r><w:drawing><docPr name=\"圖 1\" descr=\"說明&#10;&#10;自動產生的描述\"/><pic><cNvPr name=\"{0}\"/><blip r:embed=\"p\"/></pic></w:drawing></w:r></w:p>";
        string Convert2(string name) => ConvertWordToMarkdown(WriteWordDocument(
            directory,
            body.Replace("{0}", name, StringComparison.Ordinal),
            relationships: $"<Relationship Id=\"p\" Type=\"{WordRelationshipTypes}image\" Target=\"media/image1.png\"/>",
            files: ("word/media/image1.png", picture)));

        Assert.Equal("![說明](word_images/image1.png)\n", Convert2("Picture 1"));
        Assert.True(File.ReadAllBytes(Path.Combine(directory, "word_images", "image1.png")).AsSpan().SequenceEqual(picture), "The picture is kept as it was.");

        // Another file with that name stays, and a name never leads out of the folder.
        File.WriteAllText(Path.Combine(directory, "word_images", "image1.png"), "mine");
        Assert.Equal("![說明](word_images/image1-2.png)\n", Convert2("Picture 1"));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(directory, "word_images", "image1.png")));
        Assert.Equal("![說明](word_images/evil.png)\n", Convert2("../../evil.png"));

        Directory.CreateDirectory(Path.Combine(directory, "圖"));
        File.WriteAllBytes(Path.Combine(directory, "圖", "a.png"), picture);
        Assert.Equal("![說明](圖/a.png)\n", Convert2("圖/a.png"));
    });

    private static void TestWordMarkdownOldDocument() => RunWithTempDirectory(directory =>
    {
        string input = Path.Combine(directory, "舊文件.doc");
        File.WriteAllText(input, "old");
        Assert.Throws<InvalidOperationException>(() => ConvertWordToMarkdown(input, new FakeOfficeStrategy("microsoft", isReady: false)));

        (FakeOffice office, MicrosoftOfficeConversionStrategy word) = CreateChineseWord("<w:p><w:r><w:t>內容</w:t></w:r></w:p>");
        Assert.Equal("內容\n", ConvertWordToMarkdown(input, word));
        Assert.Equal(0, office.OpenObjects);
        Assert.Equal(1, Directory.GetFiles(directory, "*.doc*").Length);
    });

    private static void TestWordMarkdownUnreadable() => RunWithTempDirectory(directory =>
    {
        void AssertFails(byte[] content, string key)
        {
            string document = Path.Combine(directory, "壞掉.docx");
            File.WriteAllBytes(document, content);
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => ConvertWordToMarkdown(document));
            Assert.Equal(Localization.T(key, OfficeTestLanguage), error.Message);
            Assert.False(File.Exists(Path.ChangeExtension(document, ".md")), "Nothing is written.");
        }

        AssertFails("not a document"u8.ToArray(), "core_word_document_unreadable");
        AssertFails([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1], "core_word_document_password");
        string damaged = WriteWordDocument(directory, "<w:p/>", styles: "<broken>");
        AssertFails(File.ReadAllBytes(damaged), "core_word_document_unreadable");
    });

    private static void TestWordMarkdownUseCase() => RunWithTempDirectory(directory =>
    {
        Assert.Equal("word", ConvertCommandMetadata.GetFileTypeForCommand(WordToMarkdownUseCase.CommandName));
        string document = WriteWordDocument(directory, Paragraph("圖表在下面") + "<w:p><w:r><w:drawing><c:chart/></w:drawing></w:r></w:p>");
        var useCase = new WordToMarkdownUseCase(new FakeConversionSettings { Language = OfficeTestLanguage });

        ConversionPlan plan = useCase.Plan(new ConversionRequest(useCase.Command, [document], OutputOverride: directory, TrackTaskLifecycle: false));
        ConversionResult result = useCase.ExecuteAsync(plan, CreateNoOpConversionInteraction(), null).GetAwaiter().GetResult();

        Assert.Equal("word.md", Path.GetFileName(result.Outputs.Single()));
        Assert.Equal("圖表在下面\n", File.ReadAllText(result.Outputs[0]));
        Assert.Equal(Localization.T("core_word2md_notice_lost_content", OfficeTestLanguage), result.FileNotices.Single().Message);
        Assert.False(useCase.Validate(new ConversionRequest(useCase.Command, [Path.Combine(directory, "a.txt")])).IsValid, "Text files are no Word documents.");
    });
}
