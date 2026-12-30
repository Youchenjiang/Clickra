using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Clickra.Core.Modules.Pdf.ToPptx.Infrastructure;
using Clickra.Core.Modules.Pdf.ToPptx.Processing;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;
using Clickra.Core.Rendering;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string LanguageOption = "en-US";

    public static void RegisterPdfToPptxScanTests(TestRunner runner)
    {
        runner.Run("PDF to PPTX scan: text is rebuilt and erased from the picture, shapes come back", TestScanIsRebuilt);
        runner.Run("PDF to PPTX scan: a lone ring is no letter, and a page without text stays as it is", TestScanWithoutText);
        runner.Run("PDF to PPTX scan: invisible text from an earlier recognition does not count", TestScanWithHiddenText);
        runner.Run("PDF to PPTX scan: without recognition the page stays a picture and the user hears why", TestScanWithoutRecognition);
        runner.Run("PDF to PPTX scan: a photo behind the text stays one picture", TestScanOnPhoto);
        runner.Run("PDF to PPTX scan: the recognition engine loads, finds and reads text", TestRecognitionEngine);
        runner.Run("PDF to PPTX models: downloaded once, then read from the disk", TestModelsAreDownloadedOnce);
        runner.Run("PDF to PPTX models: wrong or damaged files are never used", TestModelsAreVerified);
        runner.Run("PDF to PPTX models: a missing connection is reported as such", TestModelsWithoutConnection);
    }

    /// <summary>Stands in for the models: knows which text stands where on the page.</summary>
    private sealed class KnownText(params (string Text, RectD Place)[] lines) : ITextReader
    {
        public static TextReaderOpener Open(params (string Text, RectD Place)[] lines) => (_, _) => new KnownText(lines);

        /// <summary>The places are given in points, as in the PDF but from the top.</summary>
        public IReadOnlyList<RecognizedLine> Read(ColorImage page, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.True(page.Width > 0 && page.Height > 0, "The page to read is empty.");
            return lines.Select(Recognize).ToArray();
        }

        private static RecognizedLine Recognize((string Text, RectD Place) line)
        {
            const double Scale = ScannedPageConverter.Dpi / 72.0;
            (PointD from, PointD to) = (new PointD(line.Place.X0, line.Place.Y0) * Scale, new PointD(line.Place.X1, line.Place.Y1) * Scale);
            var region = new TextRegion(from, new PointD(to.X, from.Y), to, new PointD(from.X, to.Y));
            RecognizedCharacter[] characters = line.Text
                .Select((character, index) => new RecognizedCharacter(character.ToString(), (index + 0.5) / line.Text.Length)).ToArray();
            return new RecognizedLine(region, TextTurn.Upright, characters, 0.99);
        }

        public void Dispose()
        {
            // Nothing is loaded.
        }
    }

    /// <summary>Draws a page and returns it as a PDF that holds only the picture.</summary>
    private static PdfSketch Scan(double width, double height, string content, string hiddenText = "")
    {
        string path = Path.Combine(Path.GetTempPath(), $"clickra-scan-{Guid.NewGuid():N}.pdf");
        try
        {
            new PdfSketch(width, height).Page(content).Save(path);
            using IBitmapImage bitmap = PdfPageRendererProvider.Current.RenderPageAtDpi(path, 1, ScannedPageConverter.Dpi)
                ?? throw new InvalidOperationException("The page could not be drawn.");
            ColorImage image = ColorImage.From(bitmap);
            return new PdfSketch(width, height).ScannedPage(image.Width, image.Height, image.Data, hiddenText);
        }
        finally
        {
            DeleteTempFileSafe(path);
        }
    }

    private static void TestScanIsRebuilt()
    {
        // A cream page with a blue box, white text on it and black text below.
        PdfSketch scan = Scan(400, 300,
            "0.98 0.95 0.85 rg 0 0 400 300 re f 0.1 0.3 0.6 rg 40 180 240 80 re f " +
            "BT 1 g /F1 28 Tf 60 210 Td (HILL MAP) Tj ET BT 0 g /F1 16 Tf 40 100 Td (Open daily) Tj ET");
        XDocument slide = ConvertToSlide(scan, KnownText.Open(
            ("HILL MAP", new RectD(58, 66, 202, 94)), ("Open daily", new RectD(38, 184, 120, 206))));

        XElement[] texts = TextBoxes(slide).ToArray();
        Assert.Equal("HILL MAP|Open daily", string.Join('|', texts.Select(TextOf).Order(StringComparer.Ordinal)));
        XElement title = texts.Single(text => TextOf(text) == "HILL MAP").Descendants(SlideDrawing + "rPr").First();
        AssertNear(2800, (int)title.Attribute("sz")!, 300, "Size of the title in hundredths");
        Assert.True(IsNear(title.Descendants(SlideDrawing + "srgbClr").First(), 255, 255, 255), "The title must stay white.");
        Assert.True(IsNear(slide.Descendants(SlideMarkup + "bg").Descendants(SlideDrawing + "srgbClr").Single(), 250, 242, 217), "The page colour becomes the slide background.");

        XElement box = slide.Descendants(SlideMarkup + "sp").Single(shape => !shape.Descendants(SlideDrawing + "t").Any());
        Assert.Equal("rect", box.Descendants(SlideDrawing + "prstGeom").Single().Attribute("prst")!.Value);
        double scale = PlaceOf(box).Width / 240;
        AssertNear(80 * scale, PlaceOf(box).Height, 2 * scale, "Height of the box");
        Assert.Equal(0, slide.Descendants(SlideMarkup + "pic").Count());
    }

    private static bool IsNear(XElement color, int r, int g, int b)
    {
        byte[] value = Convert.FromHexString(color.Attribute("val")!.Value);
        return Math.Abs(value[0] - r) < 10 && Math.Abs(value[1] - g) < 10 && Math.Abs(value[2] - b) < 10;
    }

    private static void TestScanWithoutText()
    {
        PdfSketch scan = Scan(300, 200, "1 g 0 0 300 200 re f 0.8 0.2 0.2 RG 12 w 100 60 80 80 re S");
        XDocument slide = ConvertToSlide(scan, KnownText.Open(("O", new RectD(94, 54, 186, 146))));
        Assert.Equal(0, TextBoxes(slide).Count());
        Assert.Equal(1, slide.Descendants(SlideMarkup + "pic").Count());
    }

    private static void TestScanWithHiddenText()
    {
        PdfSketch scan = Scan(300, 200, "1 g 0 0 300 200 re f BT 0 g /F1 20 Tf 40 100 Td (Visible) Tj ET",
            "BT 3 Tr /F1 20 Tf 40 100 Td (V1s1ble) Tj ET");
        XDocument slide = ConvertToSlide(scan, KnownText.Open(("Visible", new RectD(38, 82, 106, 104))));
        Assert.Equal("Visible", TextOf(TextBoxes(slide).Single()));
    }

    private static void TestScanWithoutRecognition()
    {
        PdfSketch scan = Scan(300, 200, "0.9 g 0 0 300 200 re f BT 0 g /F1 20 Tf 40 100 Td (Scanned) Tj ET");
        foreach (RecognitionProblem problem in Enum.GetValues<RecognitionProblem>())
        {
            XDocument slide = ConvertToSlide(scan, (_, _) => throw new RecognitionUnavailableException(problem, new IOException("test")));
            Assert.Equal(1, slide.Descendants(SlideMarkup + "pic").Count());

            var notes = new PresentationNotes { Problem = problem, KeptAsPicture = { 1, 2 }, Recognized = { 4 }, MissingPictures = { 7 } };
            string[] notices = PdfToPptxProcessor.DescribeNotes(notes, LanguageOption).ToArray();
            Assert.Equal(3, notices.Length);
            Assert.True(notices[0].Contains('4') && notices[2].Contains('7'), "Every notice names its pages.");
            string key = problem == RecognitionProblem.Download ? "core_to_pptx_notice_download_failed" : "core_to_pptx_notice_no_recognition";
            Assert.Equal(Localization.Format(key, LanguageOption, ("pages", "1-2")), notices[1]);
        }
    }

    private static void TestScanOnPhoto()
    {
        // A simple sequence of numbers that look random and are the same in every run.
        uint state = 5;
        double Next()
        {
            state = unchecked(state * 1_664_525 + 1_013_904_223);
            return (state >> 8) / (double)(1 << 24);
        }
        double[] waves = Enumerable.Range(0, 12).Select(_ => Next() * 6 + 1).ToArray();
        byte Tone(int x, int y, int channel) => (byte)Math.Clamp(
            120 + 70 * Math.Sin(x / 90.0 * waves[channel] + waves[channel + 3]) * Math.Cos(y / 70.0 * waves[channel + 6]) + Next() * 24 - 12, 0, 255);
        var photo = new ColorImage(900, 600, FillRgb(900, 600, (x, y) => (Tone(x, y, 0), Tone(x, y, 1), Tone(x, y, 2))));
        Assert.True(LayerSplitter.Split(photo, CancellationToken.None).IsPhoto, "A photo has no layers.");

        ColorImage poster = new(900, 600, FillRgb(900, 600, (x, y) =>
            x is > 100 and < 400 && y is > 100 and < 300 ? ((byte)200, (byte)30, (byte)40) : ((byte)250, (byte)250, (byte)250)));
        PageLayers layers = LayerSplitter.Split(poster, CancellationToken.None);
        Assert.False(layers.IsPhoto, "Flat colours are no photo.");
        Assert.Equal(1, layers.Areas.Count);
        Assert.True(layers.Areas[0].Basic is { Kind: BasicShapeKind.Rectangle }, "The red area is a rectangle.");
    }

    private static void TestRecognitionEngine()
    {
        // Real models are too large for the repository. This one returns its picture, so bright pixels count as text.
        using (var detection = new OnnxModel(TinyModel.Identity()))
        {
            var page = new ColorImage(320, 160, FillRgb(320, 160, (x, y) =>
                x is >= 80 and < 240 && y is >= 60 and < 90 ? ((byte)255, (byte)255, (byte)255) : ((byte)0, (byte)0, (byte)0)));
            TextRegion region = new TextDetector(detection).Find(page).Single();
            Assert.True(region.Bounds is { X0: > 60 and < 81, X1: > 239 and < 260, Y0: > 40 and < 61, Y1: > 89 and < 110 }, $"Found {region.Bounds}.");
        }

        // This one always answers "nothing, O, O, nothing, K" over five steps, with the characters K and O.
        float[] answers = [.. new[] { 0, 2, 2, 0, 1 }.SelectMany(best => Enumerable.Range(0, 4).Select(i => i == best ? 0.9f : 0.02f))];
        using var recognition = new OnnxModel(TinyModel.Constant([1, 5, 4], answers, "character", "K\nO"));
        var line = new ColorImage(200, 40);
        var whole = new TextRegion(new PointD(0, 0), new PointD(200, 0), new PointD(200, 40), new PointD(0, 40));
        RecognizedLine read = new TextRecognizer(recognition).Read(line, [whole], CancellationToken.None).Single();
        Assert.Equal("OK", read.Text);
        AssertNear(0.9, read.Score, 0.001, "Score");
        Assert.Throws<InvalidOperationException>(() => new OnnxModel([1, 2, 3]).Dispose());
    }

    /// <summary>Writes the few fields of an ONNX file (protocol buffers) that a one-step model needs.</summary>
    private static class TinyModel
    {
        private const int FloatType = 1;
        private const int TensorAttribute = 4;

        public static byte[] Identity() => Model([.. Text(1, "x"), .. Text(2, "y"), .. Text(4, "Identity")]);

        public static byte[] Constant(long[] shape, float[] values, string key, string value)
        {
            byte[] raw = new byte[values.Length * sizeof(float)];
            MemoryMarshal.AsBytes(values.AsSpan()).CopyTo(raw);
            byte[] tensor = [.. shape.SelectMany(side => Number(1, side)), .. Number(2, FloatType), .. Block(9, raw)];
            byte[] attribute = [.. Text(1, "value"), .. Block(5, tensor), .. Number(20, TensorAttribute)];
            return [.. Model([.. Text(2, "y"), .. Text(4, "Constant"), .. Block(5, attribute)]), .. Block(14, [.. Text(1, key), .. Text(2, value)])];
        }

        private static byte[] Model(byte[] node)
        {
            static byte[] Value(string name) => [.. Text(1, name), .. Block(2, Block(1, Number(1, FloatType)))];
            byte[] graph = [.. Block(1, node), .. Text(2, "tiny"), .. Block(11, Value("x")), .. Block(12, Value("y"))];
            return [.. Number(1, 8), .. Block(7, graph), .. Block(8, [.. Text(1, ""), .. Number(2, 13)])];
        }

        private static byte[] Text(int field, string text) => Block(field, Encoding.UTF8.GetBytes(text));
        private static byte[] Number(int field, long value) => [.. Varint(field << 3), .. Varint(value)];
        private static byte[] Block(int field, byte[] content) => [.. Varint(field << 3 | 2), .. Varint(content.Length), .. content];

        private static IEnumerable<byte> Varint(long value)
        {
            for (; value > 127; value >>= 7)
                yield return (byte)(value & 127 | 128);
            yield return (byte)value;
        }
    }

    private const string ModelAddress = "https://models.example/package.zip";

    private sealed class FakeDownload(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(answer());
        }
    }

    private static void WithModelStore(byte[] detection, byte[] recognition, Action<string, FakeDownload, RecognitionModelStore, byte[]> check)
    {
        static string Hash(byte[] content) => Convert.ToHexString(SHA256.HashData(content));
        var packed = new MemoryStream();
        using (var archive = new ZipArchive(packed, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in new[] { ("models/a.onnx", detection), ("models/b.onnx", recognition) })
            {
                using Stream entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }
        byte[] download = packed.ToArray();
        string folder = Path.Combine(Path.GetTempPath(), $"clickra-models-{Guid.NewGuid():N}");
        var package = new ModelPackage(
            new Uri(ModelAddress), Hash(download),
            new ModelFile("a.onnx", "models/a.onnx", Hash(detection)), new ModelFile("b.onnx", "models/b.onnx", Hash(recognition)));
        using var handler = new FakeDownload(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(download) });
        using var client = new HttpClient(handler);
        try
        {
            check(folder, handler, new RecognitionModelStore(folder, package, client), download);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, true);
        }
    }

    private static RecognitionModels Load(RecognitionModelStore store, Action<int>? onPercent = null) =>
        store.LoadAsync(onPercent ?? (_ => { }), CancellationToken.None).GetAwaiter().GetResult();

    private static void TestModelsAreDownloadedOnce() => WithModelStore([1, 2, 3], [4, 5], (folder, handler, store, _) =>
    {
        var percents = new List<int>();
        Assert.Equal(3, Load(store, percents.Add).Detection.Length);
        Assert.Equal(100, percents[^1]);
        Assert.Equal(2, Load(store).Recognition.Length);
        Assert.Equal(1, handler.Requests);
        Assert.Equal("a.onnx,b.onnx", string.Join(',', Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal)));
    });

    private static void TestModelsAreVerified() => WithModelStore([1, 2, 3], [4, 5], (folder, handler, store, download) =>
    {
        Load(store);
        File.WriteAllBytes(Path.Combine(folder, "b.onnx"), [9, 9]);
        Assert.Equal("0405", Convert.ToHexString(Load(store).Recognition));
        Assert.Equal(2, handler.Requests);

        Directory.Delete(folder, true);
        download[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => Load(store));
        Assert.False(Directory.Exists(folder), "A download with the wrong checksum must not be saved.");
    });

    private static void TestModelsWithoutConnection()
    {
        using var handler = new FakeDownload(() => throw new HttpRequestException("offline"));
        using var client = new HttpClient(handler);
        string folder = Path.Combine(Path.GetTempPath(), $"clickra-models-{Guid.NewGuid():N}");
        var store = new RecognitionModelStore(folder, RecognitionModelStore.DefaultPackage, client);
        var problem = Assert.Throws<RecognitionUnavailableException>(() => TextRecognition.Open(store, _ => { }, CancellationToken.None));
        Assert.True(problem.Problem == RecognitionProblem.Download, "The user must hear that the download failed.");
        Assert.False(Directory.Exists(folder), "Nothing is saved without a download.");
    }
}
