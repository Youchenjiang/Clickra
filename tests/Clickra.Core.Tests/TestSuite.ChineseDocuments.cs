using System.IO.Compression;
using System.Text;
using Clickra.Core.Modules.Doc.ChineseText.Application;
using Clickra.Core.Modules.Doc.ChineseText.Processing;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string ChineseWordNamespaces =
        "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" " +
        "xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\"";
    private const string ChineseBodyPart = "word/document.xml";
    private const string EmptyChineseParagraph = "<w:p/>";

    public static void RegisterChineseDocumentTests(TestRunner runner)
    {
        runner.Run("Chinese conversion reads every usual text encoding", TestChineseTextEncodings);
        runner.Run("Chinese conversion refuses a file that is not text", TestChineseUnknownEncoding);
        runner.Run("Chinese conversion keeps code, links and tags in Markdown", TestChineseMarkdown);
        runner.Run("Chinese conversion keeps styles and tags in subtitles", TestChineseSubtitles);
        runner.Run("Chinese conversion of a Word document keeps the format of every piece", TestChineseWordPieces);
        runner.Run("Chinese conversion of a Word document covers all its parts and leaves the rest", TestChineseWordParts);
        runner.Run("Chinese conversion explains a Word document that cannot be read", TestChineseWordUnreadable);
        runner.Run("Chinese conversion lets Word convert every part of a document", TestChineseWordSteps);
        runner.Run("Chinese conversion adds what Word left out", TestChineseWordLeftOut);
        runner.Run("Chinese conversion does without Word when Word fails", TestChineseWordFails);
        runner.Run("Chinese conversion has an older Word document saved as .docx first", TestChineseOldWordDocument);
        runner.Run("Chinese conversion names its files and says when nothing changed", TestChineseUseCase);
    }

    private static string ConvertChineseFile(
        string input,
        ChineseScript target = ChineseScript.Traditional,
        IOfficeConversionStrategy? word = null,
        IOfficeConversionStrategy? libreOffice = null)
    {
        string output = Path.Combine(Path.GetDirectoryName(input)!, "converted" + Path.GetExtension(input));
        var request = new ChineseConversionRequest(input, output, target, true, OfficeTestLanguage);
        if (!Path.GetExtension(input).StartsWith(WordDocumentConverter.OldExtension, StringComparison.Ordinal))
        {
            TextFileConverter.Convert(request, CancellationToken.None);
            return output;
        }

        var engines = new OfficeConversionStrategyResolver(
            word ?? new FakeOfficeStrategy("microsoft", isReady: false),
            libreOffice ?? new FakeOfficeStrategy("libreoffice", isReady: false));
        new WordDocumentConverter(OfficeConversionOptions.Read(null), engines)
            .Convert(request, (_, _, _) => { }, CancellationToken.None);
        return output;
    }

    private static void TestChineseTextEncodings() => RunWithTempDirectory(directory =>
    {
        const string simplified = "头发很干净。\r\n一起看\u3000软件 2\r\n";
        const string traditional = "頭髮很乾淨。\r\n一起看\u3000軟體 2\r\n";
        Encoding gbk = CodePagesEncodingProvider.Instance.GetEncoding(936)!;
        Encoding big5 = CodePagesEncodingProvider.Instance.GetEncoding(950)!;
        string file = Path.Combine(directory, "字幕.txt");

        void AssertConverts(byte[] content, ChineseScript target, string expected, bool marked)
        {
            File.WriteAllBytes(file, content);
            byte[] converted = File.ReadAllBytes(ConvertChineseFile(file, target));
            Assert.Equal(expected, new UTF8Encoding(false, true).GetString(converted).TrimStart('\uFEFF'));
            Assert.True(converted.AsSpan().StartsWith(Encoding.UTF8.Preamble) == marked, "Only text that was not plain UTF-8 gets a mark.");
        }

        AssertConverts(Encoding.UTF8.GetBytes(simplified), ChineseScript.Traditional, traditional, marked: false);
        AssertConverts([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(simplified)], ChineseScript.Traditional, traditional, marked: true);
        AssertConverts(gbk.GetBytes(simplified), ChineseScript.Traditional, traditional, marked: true);
        AssertConverts(big5.GetBytes(traditional), ChineseScript.Simplified, simplified, marked: true);
        AssertConverts(Encoding.Unicode.GetBytes(simplified), ChineseScript.Traditional, traditional, marked: true);
        AssertConverts(Encoding.BigEndianUnicode.GetBytes(simplified), ChineseScript.Traditional, traditional, marked: true);
        AssertConverts([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(simplified)], ChineseScript.Traditional, traditional, marked: true);
    });

    private static void TestChineseUnknownEncoding() => RunWithTempDirectory(directory =>
    {
        string file = Path.Combine(directory, "photo.txt");
        File.WriteAllBytes(file, [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46]);
        var error = Assert.Throws<InvalidOperationException>(() => ConvertChineseFile(file));
        Assert.Equal(Localization.T("core_chinese_unknown_encoding", OfficeTestLanguage), error.Message);
        Assert.Equal(1, Directory.GetFiles(directory).Length);
    });

    private static void TestChineseMarkdown()
    {
        ChineseTextConverter converter = ChineseTextConverter.For(ChineseScript.Traditional, true);
        const string source =
            "# 软件说明\n看`软件.exe`和[软件](软件/说明.md)，![图](图片(1).png)\n```c\n// 软件\n```\n~~~\n软件\n```\n~~~\n" +
            "[[软件|这个软件]] <a href=\"软件\">头发</a>\n[软件]: 软件.html\n头**发很干**净\n";
        const string expected =
            "# 軟體說明\n看`软件.exe`和[軟體](软件/说明.md)，![圖](图片(1).png)\n```c\n// 软件\n```\n~~~\n软件\n```\n~~~\n" +
            "[[软件|這個軟體]] <a href=\"软件\">頭髮</a>\n[軟體]: 软件.html\n頭**髮很乾**淨\n";
        Assert.Equal(expected, TextFileConverter.Convert(source, ".md", converter));
    }

    private static void TestChineseSubtitles()
    {
        ChineseTextConverter converter = ChineseTextConverter.For(ChineseScript.Traditional, true);
        Assert.Equal(
            "1\r\n00:00:01,000 --> 00:00:02,000\r\n<font face=\"软体\">頭</font>髮很乾淨\r\n",
            TextFileConverter.Convert("1\r\n00:00:01,000 --> 00:00:02,000\r\n<font face=\"软体\">头</font>发很干净\r\n", ".srt", converter));

        const string styles = "Style: 默认,微软雅黑,20\nFormat: Layer, Start, End, Style, Text\n";
        Assert.Equal(
            styles + "Dialogue: 0,0:00:01.00,0:00:02.00,默认,{\\fn微软雅黑}頭髮,很乾淨\n",
            TextFileConverter.Convert(styles + "Dialogue: 0,0:00:01.00,0:00:02.00,默认,{\\fn微软雅黑}头发,很干净\n", ".ass", converter));
    }

    /// <summary>Writes a .docx with the given body and extra parts.</summary>
    private static string WriteChineseWordFile(string directory, string body, params (string Part, string Content)[] parts)
    {
        string path = Path.Combine(directory, "文件.docx");
        File.Delete(path);
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        void Write(string part, string content)
        {
            using var writer = new StreamWriter(archive.CreateEntry(part).Open());
            writer.Write(content);
        }

        Write("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>");
        Write(ChineseBodyPart, $"<w:document {ChineseWordNamespaces}><w:body>{body}</w:body></w:document>");
        foreach ((string part, string content) in parts) Write(part, content);
        return path;
    }

    private static string ReadChineseWordPart(string path, string part = ChineseBodyPart)
    {
        using ZipArchive archive = ZipFile.OpenRead(path);
        using var reader = new StreamReader(archive.GetEntry(part)!.Open());
        return reader.ReadToEnd();
    }

    private static void AssertHolds(string expected, string content) =>
        Assert.True(content.Contains(expected, StringComparison.Ordinal), $"Expected '{expected}' in '{content}'.");

    private static void TestChineseWordPieces() => RunWithTempDirectory(directory =>
    {
        const string bold = "<w:rPr><w:b/><w:rFonts w:eastAsia=\"微软雅黑\"/></w:rPr>";
        string input = WriteChineseWordFile(
            directory,
            $"<w:p><w:r>{bold}<w:t>头</w:t></w:r><w:r><w:t xml:space=\"preserve\">发很干 </w:t></w:r></w:p>" +
            "<w:p><w:r><w:t>前</w:t><w:br/><w:t>后面的皇</w:t></w:r><w:r><w:txbxContent><w:p><w:r><w:t>软件</w:t></w:r></w:p></w:txbxContent></w:r>" +
            "<w:r><w:t>后</w:t></w:r></w:p>");

        string body = ReadChineseWordPart(ConvertChineseFile(input));

        AssertHolds($"<w:p><w:r>{bold}<w:t>頭</w:t></w:r><w:r><w:t xml:space=\"preserve\">髮很乾 </w:t></w:r></w:p>".Replace("\"/>", "\" />").Replace("<w:b/>", "<w:b />"), body);
        AssertHolds("<w:t>前</w:t><w:br /><w:t>後面的皇</w:t>", body);
        AssertHolds("<w:t>軟體</w:t>", body);
        AssertHolds("<w:t>后</w:t>", body);
    });

    private static void TestChineseWordParts() => RunWithTempDirectory(directory =>
    {
        const string settings = "<w:settings xmlns:w=\"x\"><w:note>软件</w:note></w:settings>";
        const string picture = "<svg><t>软件</t></svg>";
        string input = WriteChineseWordFile(
            directory,
            "<w:p><w:del><w:r><w:delText>旧软件</w:delText></w:r></w:del><w:r><w:instrText>REF 软件</w:instrText></w:r></w:p>",
            ("word/header2.xml", $"<w:hdr {ChineseWordNamespaces}><w:p><w:r><w:t>软件</w:t></w:r></w:p></w:hdr>"),
            ("word/footnotes.xml", $"<w:footnotes {ChineseWordNamespaces}><w:footnote><w:p><w:r><w:t>脚注</w:t></w:r></w:p></w:footnote></w:footnotes>"),
            ("word/numbering.xml", $"<w:numbering {ChineseWordNamespaces}><w:lvl><w:numFmt w:val=\"chineseLegalSimplified\"/><w:lvlText w:val=\"第%1节\"/></w:lvl></w:numbering>"),
            ("word/charts/chart1.xml", "<c:chartSpace xmlns:c=\"c\"><c:strCache><c:pt><c:v>软件</c:v></c:pt></c:strCache><c:numCache><c:pt><c:v>1</c:v></c:pt></c:numCache></c:chartSpace>"),
            ("docProps/core.xml", "<cp:coreProperties xmlns:cp=\"cp\" xmlns:dc=\"dc\"><dc:title>软件</dc:title><dc:creator>张发</dc:creator></cp:coreProperties>"),
            ("word/settings.xml", settings),
            ("word/media/picture.svg", picture));

        string output = ConvertChineseFile(input);

        AssertHolds("<w:delText>舊軟體</w:delText>", ReadChineseWordPart(output));
        AssertHolds("REF 软件", ReadChineseWordPart(output));
        AssertHolds("<w:t>軟體</w:t>", ReadChineseWordPart(output, "word/header2.xml"));
        AssertHolds("<w:t>腳註</w:t>", ReadChineseWordPart(output, "word/footnotes.xml"));
        AssertHolds("w:val=\"第%1節\"", ReadChineseWordPart(output, "word/numbering.xml"));
        AssertHolds("w:val=\"ideographLegalTraditional\"", ReadChineseWordPart(output, "word/numbering.xml"));
        AssertHolds("<c:v>軟體</c:v>", ReadChineseWordPart(output, "word/charts/chart1.xml"));
        AssertHolds("<dc:title>軟體</dc:title>", ReadChineseWordPart(output, "docProps/core.xml"));
        AssertHolds("<dc:creator>张发</dc:creator>", ReadChineseWordPart(output, "docProps/core.xml"));
        Assert.Equal(settings, ReadChineseWordPart(output, "word/settings.xml"));
        Assert.Equal(picture, ReadChineseWordPart(output, "word/media/picture.svg"));
    });

    private static void TestChineseWordUnreadable() => RunWithTempDirectory(directory =>
    {
        void AssertFails(byte[] content, string messageKey)
        {
            string input = Path.Combine(directory, "文件.docx");
            File.WriteAllBytes(input, content);
            var error = Assert.Throws<InvalidOperationException>(() => ConvertChineseFile(input));
            Assert.Equal(Localization.T(messageKey, OfficeTestLanguage), error.Message);
            Assert.Equal(1, Directory.GetFiles(directory).Length);
        }

        AssertFails([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1], "core_chinese_document_password");
        AssertFails("not a document"u8.ToArray(), "core_chinese_document_unreadable");
        AssertFails([], "core_chinese_document_unreadable");
    });

    /// <summary>A Word that saves <paramref name="body"/> as the document it converted.</summary>
    private static (FakeOffice Office, MicrosoftOfficeConversionStrategy Strategy) CreateChineseWord(string body)
    {
        var office = new FakeOffice();
        office.Handlers["Document.SaveAs2"] = arguments =>
        {
            string output = arguments.OfType<string>().Single();
            string directory = Directory.CreateDirectory(output + ".source").FullName;
            File.Move(WriteChineseWordFile(directory, body), output);
            Directory.Delete(directory);
        };
        return (office, new MicrosoftOfficeConversionStrategy(CreateOfficeRunner(office), _ => true, true));
    }

    private static void TestChineseWordSteps() => RunWithTempDirectory(directory =>
    {
        (FakeOffice office, MicrosoftOfficeConversionStrategy word) = CreateChineseWord(EmptyChineseParagraph);
        office.Numbers["Document.TrackRevisions"] = -1;
        office.OptionalObjects["StoryRange.NextStoryRange"] = 1;
        office.Handlers["StoryRanges.Item"] = arguments =>
        {
            if (arguments[0] is > 2) throw new ComCallException("Item", unchecked((int)0x800A1735), "The text does not exist.");
        };

        ConvertChineseFile(WriteChineseWordFile(directory, EmptyChineseParagraph), word: word);

        string[] calls = [.. office.GetCalls().Where(call => call.StartsWith("Document.", StringComparison.Ordinal) || call.StartsWith("Story", StringComparison.Ordinal))];
        Assert.Equal(
            string.Join('\n',
                "Document.TrackRevisions = False",
                "StoryRanges.Item(1)",
                "StoryRange.TCSCConverter(0, True, True)",
                "StoryRange.TCSCConverter(0, True, True)",
                "StoryRanges.Item(2)",
                "StoryRange.TCSCConverter(0, True, True)",
                "StoryRanges.Item(3)"),
            string.Join('\n', calls.Take(7)));
        Assert.Equal("StoryRanges.Item(17)", calls[^4]);
        Assert.Equal("Document.TrackRevisions = True", calls[^3]);
        AssertHolds(".docx, 12)", calls[^2]);
        Assert.Equal("Document.Close(False)", calls[^1]);
        Assert.Equal(0, office.OpenObjects);

        (office, word) = CreateChineseWord(EmptyChineseParagraph);
        ConvertChineseFile(WriteChineseWordFile(directory, EmptyChineseParagraph), ChineseScript.Simplified, word);
        Assert.True(office.GetCalls().Contains("StoryRange.TCSCConverter(1, True, False)"), "Traditional to Simplified takes no character forms.");
    });

    private static void TestChineseWordLeftOut() => RunWithTempDirectory(directory =>
    {
        // Word chose 軟件 and 支持 for itself, and did not reach the second paragraph.
        (_, MicrosoftOfficeConversionStrategy word) = CreateChineseWord(
            "<w:p><w:r><w:t>軟件支持滑鼠</w:t></w:r></w:p><w:p><w:r><w:t>文本框里的头发</w:t></w:r></w:p>");

        string body = ReadChineseWordPart(ConvertChineseFile(WriteChineseWordFile(directory, EmptyChineseParagraph), word: word));

        AssertHolds("<w:t>軟件支持滑鼠</w:t>", body);
        AssertHolds("裡的頭髮</w:t>", body);
    });

    private static void TestChineseWordFails() => RunWithTempDirectory(directory =>
    {
        var word = new FakeOfficeStrategy("microsoft") { ExceptionToThrow = new InvalidOperationException("Word is busy.") };
        string output = ConvertChineseFile(WriteChineseWordFile(directory, "<w:p><w:r><w:t>头发</w:t></w:r></w:p>"), word: word);
        AssertHolds("<w:t>頭髮</w:t>", ReadChineseWordPart(output));
    });

    private static void TestChineseOldWordDocument() => RunWithTempDirectory(directory =>
    {
        string input = Path.Combine(directory, "舊文件.doc");
        File.WriteAllText(input, "old");
        Assert.Throws<InvalidOperationException>(() => ConvertChineseFile(input));

        (FakeOffice office, MicrosoftOfficeConversionStrategy opener) = CreateChineseWord("<w:p><w:r><w:t>头发</w:t></w:r></w:p>");
        string output = ConvertChineseFile(input, libreOffice: opener);

        AssertHolds("<w:t>頭髮</w:t>", ReadChineseWordPart(output));
        Assert.False(office.GetCalls().Any(call => call.Contains("TCSCConverter", StringComparison.Ordinal)), "It is only opened and saved.");
    });

    private static void TestChineseUseCase() => RunWithTempDirectory(directory =>
    {
        string text = Path.Combine(directory, "说明.txt");
        File.WriteAllText(text, "头发和软件");
        string old = Path.Combine(directory, "合同.doc");
        File.WriteAllText(old, "old");
        var settings = new FakeConversionSettings { Language = OfficeTestLanguage };

        var useCase = new ChineseConversionUseCase(ChineseConversionUseCase.TraditionalCommand, settings);
        ConversionPlan plan = useCase.Plan(new ConversionRequest(useCase.Command, [text, old], OutputOverride: directory));
        Assert.Equal("说明_繁體.txt", Path.GetFileName(plan.Outputs[0]));
        Assert.Equal("合同_繁體.docx", Path.GetFileName(plan.Outputs[1]));

        var options = new Dictionary<string, object> { [ChineseConversionOptions.WordingKey] = false };
        ConversionResult result = RunChineseUseCase(useCase, text, options);
        Assert.Equal("頭髮和軟件", File.ReadAllText(result.Outputs[0]));
        Assert.Equal(0, result.FileNotices.Count);

        result = RunChineseUseCase(new ChineseConversionUseCase(ChineseConversionUseCase.SimplifiedCommand, settings), text);
        Assert.Equal("说明_简体.txt", Path.GetFileName(result.Outputs[0]));
        Assert.Equal("头发和软件", File.ReadAllText(result.Outputs[0]));
        Assert.Equal(Localization.T("core_chinese_notice_already_simplified", OfficeTestLanguage), result.FileNotices.Single().Message);
    });

    private static ConversionResult RunChineseUseCase(
        ChineseConversionUseCase useCase,
        string file,
        Dictionary<string, object>? options = null)
    {
        ConversionPlan plan = useCase.Plan(new ConversionRequest(
            useCase.Command, [file], options, OutputOverride: Path.GetDirectoryName(file), TrackTaskLifecycle: false));
        return useCase.ExecuteAsync(plan, CreateNoOpConversionInteraction(), null).GetAwaiter().GetResult();
    }
}
