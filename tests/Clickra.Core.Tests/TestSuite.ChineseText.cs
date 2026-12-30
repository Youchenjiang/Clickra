namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterChineseTextTests(TestRunner runner)
    {
        runner.Run("Chinese conversion picks the character that fits the word", TestChineseCharactersByWord);
        runner.Run("Chinese conversion uses the words of Taiwan or mainland China when asked", TestChineseWording);
        runner.Run("Chinese conversion keeps everyday words that only look like computer terms", TestChineseEverydayWords);
        runner.Run("Chinese conversion never cuts a longer word", TestChineseLongerWords);
        runner.Run("Chinese conversion leaves text alone that is already right", TestChineseTextAlreadyRight);
        runner.Run("Chinese conversion leaves Japanese alone", TestChineseLeavesJapaneseAlone);
        runner.Run("Chinese conversion finds a word across pieces and keeps each piece in place", TestChineseWordAcrossPieces);
        runner.Run("Translation output uses the character that fits the word", TestTranslationOutputChineseCharacters);
    }

    private static void AssertChinese(ChineseScript target, bool withWording, params (string Text, string Expected)[] sentences)
    {
        ChineseTextConverter converter = ChineseTextConverter.For(target, withWording);
        foreach ((string text, string expected) in sentences)
            Assert.Equal(expected, converter.Convert(text));
    }

    private static void TestChineseCharactersByWord()
    {
        AssertChinese(ChineseScript.Traditional, false,
            ("头发和发现", "頭髮和發現"),
            ("皇后在后面", "皇后在後面"),
            ("干部很干净，饼干也很干", "幹部很乾淨，餅乾也很乾"),
            ("这里有二十里路", "這裡有二十里路"),
            ("他吃面的时候面对着墙", "他吃麵的時候面對著牆"),
            ("一只猫只吃鱼", "一隻貓只吃魚"),
            ("理发师说台湾的台风很强", "理髮師說台灣的颱風很強"),
            ("3天后回来", "3天後回來"));
        AssertChinese(ChineseScript.Simplified, false,
            ("頭髮和發現", "头发和发现"),
            ("乾隆皇帝喜歡乾淨", "乾隆皇帝喜欢干净"),
            ("這裡的颱風和後面的皇后", "这里的台风和后面的皇后"),
            ("他著手寫一本著名的書", "他着手写一本著名的书"));
    }

    private static void TestChineseWording()
    {
        AssertChinese(ChineseScript.Traditional, true,
            ("这个软件支持鼠标和打印机", "這個軟體支持滑鼠和印表機"),
            ("把U盘里的文件夹发给我", "把隨身碟裡的資料夾發給我"),
            ("用默认设置打开网络视频", "用預設設定打開網路影片"));
        AssertChinese(ChineseScript.Traditional, false, ("这个软件支持鼠标", "這個軟件支持鼠標"));
        AssertChinese(ChineseScript.Simplified, true,
            ("程式設計師用滑鼠寫程式", "程序员用鼠标写程序"),
            ("計程車司機沒有帶隨身碟", "出租车司机没有带U盘"));
        AssertChinese(ChineseScript.Simplified, false, ("這個軟體要用滑鼠", "这个软体要用滑鼠"));
    }

    private static void TestChineseEverydayWords() => AssertChinese(ChineseScript.Traditional, true,
        ("他的结婚对象很支持他", "他的結婚對象很支持他"),
        ("血液循环", "血液循環"),
        ("人类的智慧", "人類的智慧"));

    private static void TestChineseLongerWords() => AssertChinese(ChineseScript.Traditional, true,
        ("打开文件夹", "打開資料夾"),
        ("高质量代码", "高品質代碼"));

    private static void TestChineseTextAlreadyRight()
    {
        const string traditional = "頭髮和發現，後面的皇后在圖書館裡看著軟體。";
        const string simplified = "头发和发现，后面的皇后在图书馆里看着软件。";
        AssertChinese(ChineseScript.Traditional, true, (traditional, traditional), ("", ""), ("Plain English, 123.", "Plain English, 123."));
        AssertChinese(ChineseScript.Simplified, true, (simplified, simplified));
    }

    private static void TestChineseLeavesJapaneseAlone()
    {
        const string japanese = "国会図書館で学生が会議をしています。";
        AssertChinese(ChineseScript.Traditional, true, (japanese, japanese), (japanese + "\n国会图书馆", japanese + "\n國會圖書館"));
    }

    private static void TestChineseWordAcrossPieces()
    {
        ChineseTextConverter converter = ChineseTextConverter.For(ChineseScript.Traditional, true);
        Assert.Equal("頭|髮很乾|淨", string.Join('|', converter.ConvertTogether(["头", "发很干", "净"])));

        string[] converted = converter.ConvertTogether(["用U", "", "盘"]);
        Assert.Equal(3, converted.Length);
        Assert.Equal("用隨身碟", string.Concat(converted));
    }

    private static void TestTranslationOutputChineseCharacters()
    {
        Assert.Equal("皇后在後面，頭髮很乾淨", PostProcessor.Process("The queen is behind, the hair is clean", "皇后在后面，头发很干净", TraditionalChinese));
    }
}
