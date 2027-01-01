using System.Globalization;
using System.Text;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.ToMarkdown.Application;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing;
using Clickra.Core.Rendering;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const double LeftColumn = 54;
    private const double RightColumn = 318;

    public static void RegisterPdfToMarkdownTests(TestRunner runner)
    {
        runner.Run("PDF to Markdown: two columns are read one after the other, without page numbers and running heads", TestPaperColumns);
        runner.Run("PDF to Markdown: notes in a narrow column beside the text stay out of its sentences", TestPaperSideNotes);
        runner.Run("PDF to Markdown: a heading stays one when the line beside it reaches into the gap between the columns", TestPaperHeadingBesideLongLine);
        runner.Run("PDF to Markdown: a sentence goes on behind a figure, its address and the running heads in a wide margin", TestPaperInterruptedSentence);
        runner.Run("PDF to Markdown: text that runs around a figure is not mixed with its caption", TestPaperTextAroundFigure);
        runner.Run("PDF to Markdown: title, sections, lists and references keep their kind", TestPaperStructure);
        runner.Run("PDF to Markdown: the entries of a table of contents are no headings", TestPaperContents);
        runner.Run("PDF to Markdown: a drawing becomes a picture next to its caption", TestPaperFigure);
        runner.Run("PDF to Markdown: a table with rules becomes a Markdown table", TestPaperTable);
        runner.Run("PDF to Markdown: an algorithm keeps its indents in a code block", TestPaperAlgorithm);
        runner.Run("PDF to Markdown: formulas become LaTeX", TestPaperFormulas);
        runner.Run("PDF to Markdown: signs that Markdown would read are escaped", TestPaperEscapes);
        runner.Run("PDF to Markdown: a scanned page stays a picture and the user hears why", TestPaperScan);
        runner.Run("PDF to Markdown: the use case plans, converts and leaves nothing behind", TestPdfToMarkdownUseCase);
    }

    /// <summary>Puts text on a page the size of a letter. Every line says where it starts, so the tests know the layout.</summary>
    private sealed class PaperPage
    {
        private readonly StringBuilder _content = new();

        public PaperPage Write(double x, double y, string text, double size = 10, int font = 1)
        {
            string escaped = text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);
            _content.Append(CultureInfo.InvariantCulture, $"BT /F{font} {size} Tf {x} {y} Td ({escaped}) Tj ET\n");
            return this;
        }

        /// <summary>Writes one paragraph, a line below the other.</summary>
        public PaperPage Write(double x, double y, string[] lines, double size = 10, double leading = 12)
        {
            for (int i = 0; i < lines.Length; i++)
                Write(x, y - i * leading, lines[i], size);
            return this;
        }

        public PaperPage Draw(string commands)
        {
            _content.Append(commands).Append('\n');
            return this;
        }

        public PaperPage Rule(double left, double right, double y, double width = 0.8) =>
            Draw(string.Create(CultureInfo.InvariantCulture, $"{width} w {left} {y} m {right} {y} l S"));

        public override string ToString() => _content.ToString();
    }

    /// <summary>Converts the pages and hands over the Markdown and the folder that it is in.</summary>
    private static void WithMarkdown(Action<string, string> check, params PaperPage[] pages)
    {
        var sketch = new PdfSketch(612, 792);
        foreach (PaperPage page in pages)
            sketch.Page(page.ToString());
        WithMarkdown(sketch, check);
    }

    private static void WithMarkdown(PdfSketch sketch, Action<string, string> check) => RunWithTempDirectory(folder =>
    {
        string input = sketch.Save(Path.Combine(folder, "paper.pdf")), output = Path.Combine(folder, "paper.md");
        new PdfToMarkdownProcessor().Process([input], output, new Dictionary<string, object>());
        check(System.IO.File.ReadAllText(output).ReplaceLineEndings("\n"), folder);
    });

    private static void AssertInOrder(string text, params string[] parts)
    {
        int position = 0;
        foreach (string part in parts)
        {
            int found = text.IndexOf(part, position, StringComparison.Ordinal);
            Assert.True(found >= 0, $"Expected '{part}' after position {position} in:\n{text}");
            position = found + part.Length;
        }
    }

    private static readonly string[] HarborText =
    [
        "The harbor of the old town was measured for a year",
        "with small floating sensors. Each of them sends the",
        "height of the water every minute, and a model com-",
        "bines the values of all sensors into one picture.",
    ];

    private static readonly string[] WeatherText =
    [
        "Weather data of the same year comes from a station",
        "on the pier. We found that wind explains most of the",
        "differences, while rain hardly matters for the level",
        "of the water in the inner part of the harbor.",
    ];

    private static void TestPaperColumns()
    {
        PaperPage Build(int number) => new PaperPage()
            .Write(LeftColumn, 760, "Measuring Harbors", 8).Write(500, 760, "Journal of Tides", 8).Write(303, 30, number.ToString(CultureInfo.InvariantCulture), 9)
            .Write(LeftColumn, 700, HarborText).Write(LeftColumn, 640, WeatherText)
            .Write(RightColumn, 700, [$"Column two of page {number} starts here and goes on", "until the bottom of this short paragraph, which has", "three full lines and then a last one that is", "short."]);
        WithMarkdown((markdown, _) =>
        {
            AssertInOrder(markdown,
                "The harbor of the old town was measured for a year with small floating sensors.", "a model combines the values of all sensors into one picture.\n",
                "\nWeather data of the same year", "Column two of page 1 starts here", "short.\n",
                "Column two of page 2 starts here", "Column two of page 3 starts here");
            Assert.False(markdown.Contains("Journal of Tides", StringComparison.Ordinal) || markdown.Contains("Measuring Harbors", StringComparison.Ordinal), $"The running heads must go:\n{markdown}");
            Assert.False(markdown.Split('\n').Any(line => line is "1" or "2" or "3"), $"The page numbers must go:\n{markdown}");
        }, Build(1), Build(2), Build(3));
    }

    /// <summary>The first page of many journals: the notes are in small letters beside the abstract, and the text goes on over the page.</summary>
    private static void TestPaperSideNotes()
    {
        const double notes = 40, text = 200;
        string[] about =
        [
            "The harbor of the old town was measured for a year with small floating sensors.",
            "Each of them sends the height of the water every minute, and one model takes the",
            "values of all sensors and makes one picture of them. Weather data of the same year",
            "comes from a station on the pier, which has been there for more than forty years.",
        ];
        string[] wind =
        [
            "We found that wind explains most of the differences between the sensors, while rain",
            "hardly matters for the level of the water in the inner part of the harbor. Ships that",
            "come in on a calm day raise the water by the height of a hand, and the wave can be",
            "seen at every sensor within a minute. This is why the values of a single sensor are",
        ];
        WithMarkdown((markdown, _) =>
        {
            AssertInOrder(markdown,
                "## Abstract\n", "a year with small floating sensors. Each of them sends", "and one model takes the values of all sensors",
                "We found that wind explains most", "the values of a single sensor are not enough to tell a ship from a gust of wind.",
                "Citation: Author A, Writer B (2021) Waves in small harbors.", "Funding: The town paid for the sensors and for the boat that put them in place.");
            Assert.False(markdown.Contains("a1111111111", StringComparison.Ordinal), $"Codes that nobody sees must go:\n{markdown}");
        },
        new PaperPage()
            .Write(notes, 745, "Waves in Small Harbors", 20, 2)
            .Write(text, 712, "Abstract", 14, 2).Write(text, 690, about).Write(text, 630, wind)
            .Draw("1 g").Write(notes, 690, ["a1111111111", "a1111111111", "a1111111111", "a1111111111"], 8, 10).Draw("0 g")
            .Write(notes, 634, ["Citation: Author A, Writer B (2021)", "Waves in small harbors. Journal of", "Tides 4: 12-20."], 8, 10)
            .Write(notes, 596, ["Editor: Carla Checker, University of", "the Coast, where she teaches how", "waves are measured and compared."], 8, 10)
            .Write(notes, 558, ["Funding: The town paid for the sen-", "sors and for the boat that put them", "in place."], 8, 10),
        new PaperPage()
            .Write(text, 712, ["not enough to tell a ship from a gust of wind.", .. about, .. wind]));
    }

    private static void TestPaperHeadingBesideLongLine()
    {
        const double right = 302;
        WithMarkdown((markdown, _) =>
        {
            AssertInOrder(markdown,
                "## 1 Data\n", "The harbor of the old town", "of the water in the inner part of the busy sailing harbor.\n",
                "## 2 Results\n", "Weather data of the same year");
            Assert.False(markdown.Contains("harbor. 2 Results", StringComparison.Ordinal), $"The heading must not end up in the text:\n{markdown}");
        },
        new PaperPage()
            .Write(LeftColumn, 720, "1 Data", 12, 2)
            .Write(LeftColumn, 700, HarborText).Write(LeftColumn, 652, HarborText).Write(LeftColumn, 604, HarborText)
            .Write(LeftColumn, 556, [.. WeatherText[..3], "of the water in the inner part of the busy sailing harbor."], 10)
            .Write(right, 700, HarborText).Write(right, 652, HarborText).Write(right, 604, WeatherText)
            .Write(right, 520, "2 Results", 12, 2).Write(right, 500, WeatherText).Write(right, 452, HarborText));
    }

    private static void TestPaperInterruptedSentence()
    {
        const string drawing = "0.2 0.4 0.8 rg 150 420 60 90 re f 250 420 60 130 re f 0 G 1 w 130 420 m 400 420 l S 130 420 m 130 570 l S 0 g";
        PaperPage Build(int number) => new PaperPage().Write(LeftColumn, 670, $"{number} - Waves in Small Harbors", 8);
        WithMarkdown((markdown, _) =>
        {
            AssertInOrder(markdown, "Ships raise the water for a short time, and the values of the sensors in the outer part of the harbor show it first.", "Figure 1: Height of the water.", "https://example.org/figure-1");
            Assert.False(markdown.Contains("Waves in Small Harbors", StringComparison.Ordinal), $"The running heads must go:\n{markdown}");
        },
        Build(1).Write(LeftColumn, 640, HarborText).Write(LeftColumn, 160, ["Ships raise the water for a short time, and the values", "of the sensors in the"]),
        Build(2).Draw(drawing).Write(150, 380, "Figure 1: Height of the water.", 9).Write(150, 364, "https://example.org/figure-1", 7)
            .Write(LeftColumn, 330, ["outer part of the harbor show it first.", .. WeatherText]),
        Build(3).Write(LeftColumn, 640, HarborText),
        Build(4).Write(LeftColumn, 640, WeatherText),
        Build(5).Write(LeftColumn, 640, HarborText));
    }

    private static void TestPaperTextAroundFigure() => WithMarkdown(
        (markdown, _) =>
        {
            AssertInOrder(markdown, "The harbor of the old town was measured for a year with small floating sensors.", "one picture. Weather data of the same year comes from a station on the pier.", "inner part of the harbor.");
            AssertInOrder(markdown, "![", "Figure 1: Height of the water at the two sensors of the harbor.");
        },
        new PaperPage()
            .Write(LeftColumn, 720, ["Ships and wind move the water of every harbor, and both can be seen in the values of a sensor that floats near", "the wall. The next lines stand beside a figure, as in many papers with one wide column and little room for it."])
            .Write(LeftColumn, 690, [.. HarborText, .. WeatherText])
            .Draw("0.2 0.4 0.8 rg 360 630 60 50 re f 440 630 60 30 re f 0 g")
            .Write(340, 618, ["Figure 1: Height of the water at", "the two sensors of the harbor."]));

    private static void TestPaperStructure() => WithMarkdown(
        (markdown, _) =>
        {
            AssertInOrder(markdown,
                "# Measuring the Harbor", "## 1 Introduction\n", "The harbor of the old town", "### 1.1 Goals\n",
                "- The first goal is a map of the harbor that is new every minute.\n", "- The second goal is a forecast for one day.\n",
                "1. Collect the values.\n", "2. Compare them with the forecast.\n",
                "## References\n", "[1] A. Author. Waves in Small Harbors. Journal of Tides, 2019.", "[2] B. Writer.");
        },
        new PaperPage()
            .Write(170, 720, "Measuring the Harbor", 20, 2)
            .Write(LeftColumn, 670, "1 Introduction", 14, 2).Write(LeftColumn, 650, HarborText)
            .Write(LeftColumn, 590, "1.1 Goals", 11, 2)
            .Write(LeftColumn, 572, "We have two goals in this study of the harbor.")
            .Write(64, 554, "\u0095").Write(76, 554, "The first goal is a map of the harbor that is").Write(76, 542, "new every minute.")
            .Write(64, 526, "\u0095").Write(76, 526, "The second goal is a forecast for one day.")
            .Write(LeftColumn, 506, "The work is done in two steps of equal length.")
            .Write(64, 488, "1. Collect the values.").Write(64, 474, "2. Compare them with the forecast.")
            .Write(LeftColumn, 440, "References", 14, 2)
            .Write(LeftColumn, 420, "[1] A. Author. Waves in Small Harbors. Journal of").Write(70, 408, "Tides, 2019.")
            .Write(LeftColumn, 394, "[2] B. Writer. Wind and Water. Sea Press, 2021."));

    private static void TestPaperContents()
    {
        string[] sections = ["1. Introduction", "2. Measuring the harbor", "3. Weather", "4. Results", "5. Conclusion"];
        var page = new PaperPage().Write(LeftColumn, 720, HarborText);
        for (int i = 0; i < sections.Length; i++)
            page.Write(LeftColumn, 650 - 14 * i, $"{sections[i]} {2 * i + 3}", 10, 2);
        page.Write(LeftColumn, 540, sections[0], 12, 2).Write(LeftColumn, 520, WeatherText);
        WithMarkdown((markdown, _) =>
        {
            AssertInOrder(markdown, "2. Measuring the harbor 5", "5. Conclusion 11", "## 1. Introduction\n", "Weather data of the same year");
            Assert.Equal(1, markdown.Split('\n').Count(line => line.StartsWith('#')));
        }, page);
    }

    private static void TestPaperFigure() => WithMarkdown(
        (markdown, folder) =>
        {
            AssertInOrder(markdown, "two columns of bars.", "![", "](paper_images/figure-1.png)", "Figure 1: Height of the water.", "The text goes on below the figure");
            Assert.False(markdown.Contains("Sensor A", StringComparison.Ordinal), $"The labels belong to the picture:\n{markdown}");
            BitmapMetadata picture = BitmapServiceProvider.Current.GetMetadata(Path.Combine(folder, "paper_images", "figure-1.png"));
            Assert.True(picture is { Width: > 500 and < 1100, Height: > 280 and < 700 }, $"The picture is {picture.Width} x {picture.Height}.");
        },
        new PaperPage()
            .Write(LeftColumn, 740, [.. HarborText, "The next figure shows two columns of bars."])
            .Draw("0.2 0.4 0.8 rg 150 520 60 90 re f 250 520 60 130 re f 0 G 1 w 130 520 m 400 520 l S 130 520 m 130 670 l S 0 g")
            .Write(155, 508, "Sensor A", 8).Write(255, 508, "Sensor B", 8)
            .Write(150, 480, "Figure 1: Height of the water.", 9)
            .Write(LeftColumn, 440, ["The text goes on below the figure and talks about", .. WeatherText]));

    private static void TestPaperTable() => WithMarkdown(
        (markdown, _) =>
        {
            AssertInOrder(markdown, "Table 1: Sensors in the harbor", "| Sensor", "| Depth", "| Values", "---", "| North | 2.5 m | 1200 |", "| South | 4.0 m | 980 |", "| Pier | 1.2 m | 1431 |", "The text goes on below the table");
            Assert.False(markdown.Contains("![", StringComparison.Ordinal), $"A plain table needs no picture:\n{markdown}");
        },
        new PaperPage()
            .Write(LeftColumn, 740, HarborText)
            .Write(150, 660, "Table 1: Sensors in the harbor", 9)
            .Rule(150, 400, 650, 1.2)
            .Write(156, 638, "Sensor", 10, 2).Write(250, 638, "Depth", 10, 2).Write(340, 638, "Values", 10, 2)
            .Rule(150, 400, 632)
            .Write(156, 620, "North").Write(250, 620, "2.5 m").Write(340, 620, "1200")
            .Write(156, 606, "South").Write(250, 606, "4.0 m").Write(340, 606, "980")
            .Write(156, 592, "Pier").Write(250, 592, "1.2 m").Write(340, 592, "1431")
            .Rule(150, 400, 585, 1.2)
            .Write(LeftColumn, 550, ["The text goes on below the table and talks about", .. WeatherText]));

    private static void TestPaperAlgorithm() => WithMarkdown(
        (markdown, _) => AssertInOrder(markdown,
            "Algorithm 1", "Find the highest value", "```", "1: best = 0\n", "2: for each value v do\n", "3:     if v > best then\n", "4:         best = v\n", "5: return best\n", "```", "The text goes on"),
        new PaperPage()
            .Write(LeftColumn, 740, HarborText)
            .Rule(54, 296, 680).Write(LeftColumn, 668, "Algorithm 1", 10, 2).Write(114, 668, "Find the highest value").Rule(54, 296, 662)
            .Write(58, 650, "1:").Write(74, 650, "best = 0")
            .Write(58, 638, "2:").Write(74, 638, "for each value v do")
            .Write(58, 626, "3:").Write(88, 626, "if v > best then")
            .Write(58, 614, "4:").Write(102, 614, "best = v")
            .Write(58, 602, "5:").Write(74, 602, "return best")
            .Rule(54, 296, 594)
            .Write(LeftColumn, 560, ["The text goes on below the algorithm and is about", .. WeatherText]));

    private static void TestPaperFormulas() => WithMarkdown(
        (markdown, _) => AssertInOrder(markdown,
            "The area of a circle is", "$$", "A", "=", "\\pi", "r^2", "\\tag{1}", "$$", "the radius $r_0$ of the"),
        new PaperPage()
            .Write(LeftColumn, 740, HarborText)
            .Write(LeftColumn, 685, "The area of a circle is")
            .Write(150, 660, "A", 10, 3).Write(160, 660, "=").Write(169, 660, "p", 10, 5).Write(176, 660, "r", 10, 3).Write(180, 664, "2", 7).Write(284, 660, "(1)")
            .Write(LeftColumn, 635, "where the radius").Write(132, 635, "r", 10, 3).Write(136, 633, "0", 7).Write(144, 635, "of the harbor is measured by hand,")
            .Write(LeftColumn, 623, WeatherText));

    private static void TestPaperEscapes() => WithMarkdown(
        (markdown, _) => AssertInOrder(markdown, "\\*not slanted\\*", "file\\_name\\_x", "\\<b", "\\_empty\\_"),
        new PaperPage().Write(LeftColumn, 740, ["This text has *not slanted* words and a file_name_x", "with <b> in it, and this is _empty_ here.", .. WeatherText]));

    private static void TestPaperScan()
    {
        byte[] rgb = FillRgb(306, 396, (x, y) => (x + y) % 9 == 0 ? ((byte)0, (byte)0, (byte)0) : ((byte)255, (byte)255, (byte)255));
        RunWithTempDirectory(folder =>
        {
            string input = new PdfSketch(612, 792).Page(new PaperPage().Write(LeftColumn, 740, HarborText).ToString()).ScannedPage(306, 396, rgb).Save(Path.Combine(folder, "scan.pdf"));
            ConversionPlan plan = ConversionExecutionService.Plan(PdfToMarkdownUseCase.CommandName, [input], outputOverride: folder, TrackTaskLifecycle: false);
            ConversionResult result = ConversionExecutionService.Execute(plan);
            Assert.True(result.Status == ConversionResultStatus.Succeeded, $"Conversion failed: {result.Error}");
            AssertInOrder(System.IO.File.ReadAllText(Path.Combine(folder, "scan.md")), "The harbor of the old town", "](scan_images/page-1.");
            Assert.True(result.FileNotices.Single().Message.Contains('2', StringComparison.Ordinal), "The notice has to name page 2.");
        });
    }

    private static void TestPdfToMarkdownUseCase() => RunWithTempDirectory(folder =>
    {
        string input = new PdfSketch(612, 792).Page(new PaperPage().Write(LeftColumn, 740, HarborText).ToString()).Save(Path.Combine(folder, "report.pdf"));
        string outputs = Directory.CreateDirectory(Path.Combine(folder, "out")).FullName;
        ConversionPlan plan = ConversionExecutionService.Plan(PdfToMarkdownUseCase.CommandName, [input], outputOverride: outputs, TrackTaskLifecycle: false);
        ConversionResult result = ConversionExecutionService.Execute(plan);
        Assert.True(result.Status == ConversionResultStatus.Succeeded, $"Conversion failed: {result.Error}");
        Assert.Equal("report.md", string.Join(',', Directory.GetFileSystemEntries(outputs).Select(Path.GetFileName)));
        Assert.Equal(0, result.FileNotices.Count);

        string broken = Path.Combine(folder, "broken.pdf");
        System.IO.File.WriteAllText(broken, "This is no PDF.");
        ConversionPlan wrong = ConversionExecutionService.Plan(PdfToMarkdownUseCase.CommandName, [broken], outputOverride: outputs, TrackTaskLifecycle: false);
        Assert.True(ConversionExecutionService.Execute(wrong).Status == ConversionResultStatus.Failed, "A file that can't be read must fail.");
        Assert.Equal(1, Directory.GetFileSystemEntries(outputs).Length);
    });
}
