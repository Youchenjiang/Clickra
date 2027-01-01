using Clickra.Core.Modules.Pdf.Rotate.Application;
using Clickra.Core.Modules.Pdf.Rotate.Processing;
using Clickra.Core.Rendering;
using Clickra.Shared;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Clickra.Core.Tests;

/// <summary>Turning PDF files, and PDF files together with pictures.</summary>
static partial class TestSuite
{
    private const string RotatedPdf = "pages.pdf";

    public static void RegisterRotateTests(TestRunner runner)
    {
        runner.Run("Rotate PDF: adds to the direction each page already has", TestPdfRotateAngles);
        runner.Run("Rotate PDF: text, bookmarks and size stay as they are", TestPdfRotateKeepsContent);
        runner.Run("Rotate PDF: a protected file asks for its password", TestPdfRotatePassword);
        runner.Run("Rotate: one command turns PDF files and pictures together", TestRotateMixedSelection);
        runner.Run("Rotate: the three directions and the right-click menu agree on the files", TestRotateCommands);
    }

    private static void TestPdfRotateAngles() => RunWithTempDirectory(directory =>
    {
        AssertAngles(RotateUseCase.RightCommand, "90,180,0,0");
        AssertAngles(RotateUseCase.LeftCommand, "270,0,180,180");
        AssertAngles(RotateUseCase.HalfCommand, "180,270,90,90");

        void AssertAngles(string command, string expected)
        {
            string pdf = new PdfSketch(200, 100).Page("").Page("", rotation: 90).Page("", rotation: 270).Page("", rotation: -90)
                .Save(Path.Combine(directory, RotatedPdf));
            string rotated = EditPicture(new RotateUseCase(command), directory, pdf);
            using PdfDocument document = PdfReader.Open(rotated, PdfDocumentOpenMode.Import);
            Assert.Equal(expected, string.Join(',', document.Pages.Cast<PdfPage>().Select(page => page.Rotate)));
        }
    });

    private static void TestPdfRotateKeepsContent() => RunWithTempDirectory(directory =>
    {
        string pdf = new PdfSketch(200, 100).Page("BT /F1 12 Tf 20 20 Td (Hello pages) Tj ET").Page("").Save(Path.Combine(directory, RotatedPdf));
        string withBookmark = Path.Combine(directory, "bookmark.pdf");
        using (PdfDocument document = PdfReader.Open(pdf, PdfDocumentOpenMode.Modify))
        {
            document.Outlines.Add("Second page", document.Pages[1]);
            document.Save(withBookmark);
        }

        string rotated = EditPicture(new RotateUseCase(RotateUseCase.RightCommand), directory, withBookmark);

        Assert.Equal("bookmark_rotated.pdf", Path.GetFileName(rotated));
        using (PdfDocument document = PdfReader.Open(rotated, PdfDocumentOpenMode.Modify))
        {
            Assert.Equal("Second page", document.Outlines[0].Title);
            Assert.Equal(200, (long)document.Pages[0].MediaBox.Width);
        }
        using var reader = UglyToad.PdfPig.PdfDocument.Open(rotated);
        Assert.Equal("Hello pages", reader.GetPage(1).Text);
        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfRotateProcessor(ImageTurn.MirrorVertical).Process([pdf], Path.Combine(directory, "no.pdf")));
        Assert.False(File.Exists(Path.Combine(directory, "no.pdf")), "A page cannot be mirrored this way, so nothing is written.");
    });

    private static void TestPdfRotatePassword() => RunWithTempDirectory(directory =>
    {
        string pdf = CreateTestPdf("rotate", SampleUnlockValue);
        try
        {
            var useCase = new RotateUseCase(RotateUseCase.RightCommand);
            ConversionPlan plan = useCase.Plan(new ConversionRequest(useCase.Command, [pdf], OutputOverride: directory, TrackTaskLifecycle: false));
            var interaction = new MockPasswordInteraction(SampleUnlockValue);

            ConversionResult result = useCase.ExecuteAsync(plan, interaction, null).GetAwaiter().GetResult();

            Assert.True(result.Status == ConversionResultStatus.Succeeded, $"The right password opens the file: {result.Error}");
            Assert.Equal(1, interaction.CallCount);
            using PdfDocument document = PdfReader.Open(result.Outputs.Single(), PdfDocumentOpenMode.Import);
            Assert.Equal(90, document.Pages[0].Rotate);
        }
        finally
        {
            TryDeleteDecryptFixture(pdf);
        }
    });

    private static void TestRotateMixedSelection() => RunWithTempDirectory(directory =>
    {
        string pdf = new PdfSketch(200, 100).Page("").Save(Path.Combine(directory, RotatedPdf));
        string picture = SaveGrayPicture(directory, EditedPng, 3, 10, 20, 30, 40, 50, 60);

        ConversionResult result = RunEdit(new RotateUseCase(RotateUseCase.RightCommand), directory, null, pdf, picture);

        Assert.Equal("pages_rotated.pdf,picture_rotated.png", string.Join(',', result.Outputs.Select(Path.GetFileName)));
        using PdfDocument document = PdfReader.Open(result.Outputs[0], PdfDocumentOpenMode.Import);
        Assert.Equal(90, document.Pages[0].Rotate);
        AssertGray(result.Outputs[1], 2, 40, 10, 50, 20, 60, 30);
    });

    private static void TestRotateCommands()
    {
        string[] mixed = ["a.pdf", "b.JPG", "c.heif"];
        foreach (string command in ContextMenuVisibility.RotateCommands)
        {
            IConversionUseCase useCase = ConversionUseCases.GetRequired(command);
            Assert.True(useCase.Validate(new ConversionRequest(command, mixed)).IsValid, $"{command} has to take PDF files and pictures together.");
            Assert.False(useCase.Validate(new ConversionRequest(command, ["a.docx"])).IsValid, $"{command} cannot turn a document.");
        }
        foreach (string command in ContextMenuVisibility.FlipCommands.Append("img-crop"))
            Assert.False(ConvertCommandRegistry.GetAllowedExtensions(command).Contains(".pdf"), $"{command} is for pictures only.");
    }
}
