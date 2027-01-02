using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Shared;
using Clickra.Core.Modules.Pdf.ToPptx.Application;
using Clickra.Core.Modules.Pdf.ToPptx.Processing;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string SlidePart = "ppt/slides/slide1.xml";
    private const double PointsPerSlideUnit = 1.0 / 12700;

    private static readonly XNamespace SlideDrawing = "http://schemas.openxmlformats.org/drawingml/2006/main"; // skipcq: CS-P1003 — XNamespace cannot be const.
    private static readonly XNamespace SlideMarkup = "http://schemas.openxmlformats.org/presentationml/2006/main"; // skipcq: CS-P1003 — XNamespace cannot be const.

    public static void RegisterPdfToPptxTests(TestRunner runner)
    {
        runner.Run("PDF to PPTX: text, shapes, lines and pictures become separate objects", TestPdfObjectsStaySeparate);
        runner.Run("PDF to PPTX: text keeps its place, size, colour and paragraph", TestPdfTextKeepsItsLook);
        runner.Run("PDF to PPTX: rectangles, ellipses and free forms are told apart", TestPdfShapesAreRecognized);
        runner.Run("PDF to PPTX: clipped and turned pictures stay whole", TestPdfPicturesAreCropped);
        runner.Run("PDF to PPTX: every part of the file that is referred to exists", TestPresentationIsComplete);
        runner.Run("PDF to PPTX: only the chosen pages are converted", TestPresentationPageRange);
        runner.Run("PDF to PPTX: a turned page becomes an upright slide", TestTurnedPage);
        runner.Run("PDF to PPTX: page lists read like the page range option", TestPageListFormat);
        runner.Run("PDF to PPTX: overlapping areas are cut and joined exactly", TestPlanarOverlay);
        runner.Run("PDF to PPTX: the use case plans, converts and leaves nothing behind", TestPdfToPptxUseCase);
    }

    private static XDocument ConvertToSlide(PdfSketch sketch, TextReaderOpener? openReader = null)
    {
        XDocument? slide = null;
        WithPresentation(sketch, archive => slide = ReadXml(archive, SlidePart), openReader: openReader);
        return slide!;
    }

    private static void WithPresentation(
        PdfSketch sketch, Action<ZipArchive> check, string pages = PdfToPptxOptions.AllPages, TextReaderOpener? openReader = null)
    {
        string folder = Directory.CreateTempSubdirectory("clickra-pdf2pptx-").FullName;
        try
        {
            string input = sketch.Save(Path.Combine(folder, "in.pdf")), output = Path.Combine(folder, "out.pptx");
            new PdfToPptxProcessor(openReader ?? ((_, _) => throw new InvalidOperationException("No page here is scanned.")))
                .Process([input], output, new Dictionary<string, object> { [PdfToPptxOptions.PagesOptionKey] = pages });
            using ZipArchive archive = ZipFile.OpenRead(output);
            check(archive);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static IEnumerable<XElement> TextBoxes(XDocument slide) =>
        slide.Descendants(SlideMarkup + "sp").Where(shape => shape.Descendants(SlideDrawing + "t").Any());

    private static string TextOf(XElement shape) => string.Join(
        '\n', shape.Descendants(SlideDrawing + "p").Select(paragraph => string.Concat(paragraph.Descendants(SlideDrawing + "t").Select(text => text.Value))));

    private static (double X, double Y, double Width, double Height) PlaceOf(XElement item)
    {
        XElement offset = item.Descendants(SlideDrawing + "off").First(), extent = item.Descendants(SlideDrawing + "ext").First(ext => ext.Attribute("cx") is not null);
        static double Read(XElement element, string name) => (long)element.Attribute(name)! * PointsPerSlideUnit;
        return (Read(offset, "x"), Read(offset, "y"), Read(extent, "cx"), Read(extent, "cy"));
    }

    private static void AssertNear(double expected, double actual, double tolerance, string what) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"{what}: expected {expected:0.##}, got {actual:0.##}.");

    private static byte[] FillRgb(int width, int height, Func<int, int, (byte R, byte G, byte B)> color)
    {
        var rgb = new byte[width * height * 3];
        for (int i = 0; i < width * height; i++)
            (rgb[3 * i], rgb[3 * i + 1], rgb[3 * i + 2]) = color(i % width, i / width);
        return rgb;
    }

    private static void TestPdfObjectsStaySeparate()
    {
        byte[] picture = FillRgb(20, 10, (x, y) => ((byte)(x * 12), (byte)(y * 25), 90));
        XDocument slide = ConvertToSlide(new PdfSketch(720, 540).Page(
            "1 0 0 rg 100 340 200 100 re f " +
            "0 0 1 RG 3 w 100 300 m 400 300 l S " +
            "q 100 0 0 50 500 100 cm /P1 Do Q " +
            "BT 0 g /F1 24 Tf 100 480 Td (Hello Clickra) Tj ET",
            (20, 10, picture)));

        XElement text = TextBoxes(slide).Single();
        Assert.Equal("Hello Clickra", TextOf(text));
        XElement box = slide.Descendants(SlideMarkup + "sp").Single(shape => !shape.Descendants(SlideDrawing + "t").Any());
        Assert.Equal("FF0000", box.Descendants(SlideDrawing + "srgbClr").First().Attribute("val")!.Value);
        Assert.True(PlaceOf(box) is { X: > 99 and < 101, Y: > 99 and < 101, Width: > 199 and < 201, Height: > 99 and < 101 }, $"The box moved to {PlaceOf(box)}.");
        XElement line = slide.Descendants(SlideMarkup + "cxnSp").Single();
        AssertNear(240, PlaceOf(line).Y, 1, "Line height on the slide");
        (double x, double y, double width, double height) = PlaceOf(slide.Descendants(SlideMarkup + "pic").Single());
        Assert.True((Math.Round(x), Math.Round(y), Math.Round(width), Math.Round(height)) == (500, 390, 100, 50), $"The picture moved to {x}, {y}, {width}, {height}.");
    }

    private static void TestPdfTextKeepsItsLook()
    {
        XDocument slide = ConvertToSlide(new PdfSketch(720, 540).Page(
            "BT 0.2 0.4 0.6 rg /F1 20 Tf 72 440 Td 26 TL (The first line of a paragraph) Tj T* (goes on in the second line) Tj ET " +
            "BT 0 g /F1 12 Tf 400 100 Td (Far away) Tj ET"));
        XElement[] boxes = TextBoxes(slide).ToArray();
        Assert.Equal(2, boxes.Length);
        XElement paragraph = boxes.Single(box => TextOf(box).Contains("first", StringComparison.Ordinal));
        Assert.True(TextOf(paragraph).Contains("second line", StringComparison.Ordinal), "Two lines of one paragraph belong into one text box.");
        XElement run = paragraph.Descendants(SlideDrawing + "rPr").First();
        AssertNear(2000, (int)run.Attribute("sz")!, 10, "Font size in hundredths");
        Assert.Equal("336699", run.Descendants(SlideDrawing + "srgbClr").First().Attribute("val")!.Value);
        AssertNear(72, PlaceOf(paragraph).X, 2, "Left edge of the text");
    }

    private static void TestPdfShapesAreRecognized()
    {
        const double K = 0.5523;
        string circle = string.Create(CultureInfo.InvariantCulture, 
            $"200 300 m 200 {300 + 50 * K} {150 + 50 * K} 350 150 350 c {150 - 50 * K} 350 100 {300 + 50 * K} 100 300 c ") +
            string.Create(CultureInfo.InvariantCulture, $"100 {300 - 50 * K} {150 - 50 * K} 250 150 250 c {150 + 50 * K} 250 200 {300 - 50 * K} 200 300 c h f ");
        XDocument slide = ConvertToSlide(new PdfSketch(720, 540).Page(
            "0 0.5 0 rg " + circle + "0.5 0 0 rg 300 100 m 400 100 l 350 200 l h f 0.3 g [6 3] 0 d 2 w 0 0 1 RG 500 100 120 80 re B"));
        string?[] kinds = slide.Descendants(SlideMarkup + "sp")
            .Select(shape => shape.Descendants(SlideDrawing + "prstGeom").FirstOrDefault()?.Attribute("prst")!.Value).ToArray();
        Assert.Equal("ellipse,,rect", string.Join(',', kinds));
        XElement triangle = slide.Descendants(SlideDrawing + "custGeom").Single();
        Assert.Equal(2, triangle.Descendants(SlideDrawing + "lnTo").Count(step => step.Descendants(SlideDrawing + "pt").Any()));
        Assert.True(slide.Descendants(SlideDrawing + "custDash").Any() || slide.Descendants(SlideDrawing + "prstDash").Any(), "The dashes of the frame are gone.");
    }

    private static void TestPdfPicturesAreCropped()
    {
        byte[] picture = FillRgb(8, 8, (x, y) => ((byte)(x * 30), (byte)(y * 30), 200));
        XDocument slide = ConvertToSlide(new PdfSketch(400, 400).Page(
            "q 0 200 200 200 re W n 200 0 0 200 100 200 cm /P1 Do Q " +
            "q 70.71 70.71 -70.71 70.71 200 20 cm /P1 Do Q", (8, 8, picture)));
        XElement[] pictures = slide.Descendants(SlideMarkup + "pic").ToArray();
        Assert.Equal(2, pictures.Length);
        XElement crop = pictures[0].Descendants(SlideDrawing + "srcRect").Single();
        AssertNear(50000, (int)crop.Attribute("r")!, 500, "Share cut off at the right");
        AssertNear(100, PlaceOf(pictures[0]).Width, 1, "Visible width");
        int turn = (int)pictures[1].Descendants(SlideDrawing + "xfrm").Single().Attribute("rot")!;
        AssertNear(315, (turn / 60000.0 + 360) % 360, 0.5, "Turn in degrees");
    }

    private static void TestPresentationIsComplete()
    {
        byte[] picture = FillRgb(4, 4, (x, y) => ((byte)(x * 60), (byte)(y * 60), 0));
        const string Content = "q 90 0 0 90 40 40 cm /P1 Do Q BT /F1 18 Tf 60 300 Td (Page <&> text) Tj ET";
        WithPresentation(new PdfSketch(600, 400).Page(Content, (4, 4, picture)).Page(Content, (4, 4, picture)), archive =>
        {
            var parts = archive.Entries.Select(entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
            Assert.True(parts.Contains("ppt/slides/slide2.xml"), "The second page is missing.");
            Assert.Equal(1, parts.Count(part => part.StartsWith("ppt/media/", StringComparison.Ordinal)));
            foreach (string part in parts.Where(part => part.EndsWith(".rels", StringComparison.Ordinal)))
            {
                string owner = Path.GetDirectoryName(Path.GetDirectoryName(part)!)!.Replace('\\', '/');
                foreach (XElement relation in ReadXml(archive, part).Root!.Elements())
                {
                    var target = new Uri(new Uri($"https://file/{owner}/"), relation.Attribute("Target")!.Value);
                    Assert.True(parts.Contains(target.AbsolutePath.TrimStart('/')), $"{part} refers to {target.AbsolutePath}, which does not exist.");
                }
            }
            IEnumerable<string> declared = ReadXml(archive, "[Content_Types].xml").Root!.Elements()
                .Select(type => type.Attribute("PartName")?.Value.TrimStart('/')).OfType<string>();
            foreach (string part in declared)
                Assert.True(parts.Contains(part), $"The content types name {part}, which does not exist.");
            XDocument slide = ReadXml(archive, SlidePart);
            Assert.Equal("Page <&> text", TextOf(TextBoxes(slide).Single()));
            string[] ids = slide.Descendants(SlideMarkup + "cNvPr").Select(item => item.Attribute("id")!.Value).ToArray();
            Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
        });
    }

    private static void TestPresentationPageRange()
    {
        PdfSketch sketch = new PdfSketch(600, 400)
            .Page("BT /F1 18 Tf 60 300 Td (One) Tj ET").Page("BT /F1 18 Tf 60 300 Td (Two) Tj ET").Page("BT /F1 18 Tf 60 300 Td (Three) Tj ET");
        WithPresentation(sketch, archive =>
        {
            Assert.Equal(2, archive.Entries.Count(entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)));
            Assert.Equal("Two", TextOf(TextBoxes(ReadXml(archive, SlidePart)).Single()));
        }, "2-3");
        Assert.Throws<ArgumentException>(() => WithPresentation(sketch, _ => { }, "7"));
    }

    private static void TestTurnedPage()
    {
        // The page is stored upright but shown turned by 90 degrees, so this text runs from left to right for the reader.
        WithPresentation(new PdfSketch(400, 600).Page("BT /F1 18 Tf 0 1 -1 0 60 100 Tm (Turned) Tj ET", rotation: 90), archive =>
        {
            XElement size = ReadXml(archive, "ppt/presentation.xml").Descendants(SlideMarkup + "sldSz").Single();
            Assert.True((long)size.Attribute("cx")! > (long)size.Attribute("cy")!, "The slide must be wide.");
            XElement text = TextBoxes(ReadXml(archive, SlidePart)).Single();
            Assert.Equal("Turned", TextOf(text));
            Assert.Equal(0, (int?)text.Descendants(SlideDrawing + "xfrm").Single().Attribute("rot") ?? 0);
        });
    }

    private static void TestPageListFormat()
    {
        Assert.Equal("", PageNumbers.Format([]));
        Assert.Equal("4", PageNumbers.Format([4]));
        Assert.Equal("1-3, 5, 8-9", PageNumbers.Format([9, 1, 2, 3, 5, 8]));
    }

    private static void TestPlanarOverlay()
    {
        PolygonRegion left = PolygonRegion.FromRect(new RectD(0, 0, 10, 10)), right = PolygonRegion.FromRect(new RectD(5, 5, 15, 15));
        AssertNear(25, left.Intersect(right).Area, 0.001, "Shared area");
        AssertNear(175, left.Union(right).Area, 0.001, "Joined area");
        AssertNear(75, left.Subtract(right).Area, 0.001, "Remaining area");
        PolygonRegion ring = left.Subtract(PolygonRegion.FromRect(new RectD(3, 3, 6, 6)));
        AssertNear(91, ring.Area, 0.001, "Area with a hole");
        Assert.Equal(2, ring.Rings.Count());
        // Touching edges are the difficult case: nothing is shared, and the halves join without a seam.
        PolygonRegion half = PolygonRegion.FromRect(new RectD(10, 0, 20, 10));
        AssertNear(0, left.Intersect(half).Area, 0.001, "Area shared by neighbours");
        Assert.Equal(1, left.Union(half).Rings.Count());
    }

    private static void TestPdfToPptxUseCase()
    {
        string folder = Directory.CreateTempSubdirectory("clickra-pdf2pptx-").FullName;
        try
        {
            string input = new PdfSketch(600, 400).Page("BT /F1 18 Tf 60 300 Td (Planned) Tj ET").Save(Path.Combine(folder, "report.pdf"));
            string outputs = Directory.CreateDirectory(Path.Combine(folder, "out")).FullName;
            ConversionPlan plan = ConversionExecutionService.Plan(PdfToPptxUseCase.CommandName, [input], outputOverride: outputs, TrackTaskLifecycle: false);
            Assert.Equal(PdfToPptxOptions.AllPages, (string)plan.NormalizedOptions[PdfToPptxOptions.PagesOptionKey]);
            ConversionResult result = ConversionExecutionService.Execute(plan);
            Assert.True(result.Status == ConversionResultStatus.Succeeded, $"Conversion failed: {result.Error}");
            Assert.Equal("report.pptx", string.Join(',', Directory.GetFiles(outputs).Select(Path.GetFileName)));
            Assert.Equal(0, result.FileNotices.Count);

            ConversionPlan wrong = ConversionExecutionService.Plan(
                PdfToPptxUseCase.CommandName, [input], new Dictionary<string, object> { [PdfToPptxOptions.PagesOptionKey] = "9" }, outputs, TrackTaskLifecycle: false);
            Assert.True(ConversionExecutionService.Execute(wrong).Status == ConversionResultStatus.Failed, "A page that does not exist must fail.");
            Assert.Equal(1, Directory.GetFiles(outputs).Length);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
