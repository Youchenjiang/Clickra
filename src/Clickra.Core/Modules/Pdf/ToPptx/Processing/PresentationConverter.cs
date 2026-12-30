using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing;

/// <summary>Hears what is happening while pages are converted.</summary>
internal interface IPresentationProgress
{
    void StartPage(int page, int index, int count);
    void RecognizeText(int page, int index, int count);
    void DownloadModels(int percent);
}

/// <summary>Turns the chosen pages of one PDF into slides, page by page.</summary>
internal sealed class PresentationConverter(PdfPageReader reader, string path, ObjectNames names, TextReaderOpener openReader) : IDisposable
{
    private const double PointsPerInch = 72;

    /// <summary>Larger scans are looked at with fewer dots per inch, so a poster does not use up the memory.</summary>
    private const double LongestSide = 4800;

    // One scanned page keeps every processor busy, so several files take turns.
    private static readonly SemaphoreSlim ScanTurn = new(1, 1);

    private readonly FontSubstitution _fonts = FontSubstitution.ForThisComputer();
    private ITextReader? _textReader;

    public PresentationNotes Notes { get; } = new();

    /// <summary>A page as PDFium draws it, with the size of one pixel.</summary>
    private sealed record Rendering(ColorImage Image, double PointsPerPixel);

    public void Convert(IReadOnlyList<int> pages, Stream output, IPresentationProgress progress, CancellationToken cancellationToken)
    {
        PageContent? first = TryRead(pages[0]);
        (double width, double height) = first is null ? Measure(Render(pages[0], null), null) : (first.Width, first.Height);
        (long slideWidth, long slideHeight) = SlideFrame.SlideSizeFor(width, height);

        using var package = new PresentationPackage(output, slideWidth, slideHeight);
        for (int index = 0; index < pages.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress.StartPage(pages[index], index, pages.Count);
            PageContent? page = index == 0 ? first : TryRead(pages[index]);
            package.AddSlide(page is null || ScannedPageDetector.IsScanned(page)
                ? ConvertScanned(pages[index], page, package, () => progress.RecognizeText(pages[index], index, pages.Count), progress.DownloadModels, cancellationToken)
                : ConvertDrawn(pages[index], page, package));
        }
        package.Finish();
    }

    public void Dispose() => _textReader?.Dispose();

    /// <summary>A page that PdfPig cannot read is not lost: it goes the way of a scanned page.</summary>
    private PageContent? TryRead(int number)
    {
        try
        {
            return reader.Read(number);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException)) // skipcq: CS-R1008
        {
            ClickraLog.Warn("PdfToPptx", $"Could not read the objects of page {number}.", ex);
            return null;
        }
    }

    private SlideBuilder ConvertDrawn(int number, PageContent page, PresentationPackage package)
    {
        SlideBuilder slide = CreateSlide(package, page.Width, page.Height);
        PageConverter.Convert(page, slide, _fonts);
        if (page.Issues.Contains(ReadingIssue.ImageSkipped))
            Notes.MissingPictures.Add(number);
        return slide;
    }

    private SlideBuilder ConvertScanned(
        int number, PageContent? page, PresentationPackage package, Action onRecognize, Action<int> onDownload, CancellationToken cancellationToken)
    {
        ScanTurn.Wait(cancellationToken);
        try
        {
            ITextReader? textReader = OpenTextReader(onDownload, cancellationToken);
            if (textReader is null)
            {
                Notes.KeptAsPicture.Add(number);
                return ConvertToPicture(number, page, package);
            }

            onRecognize();
            Rendering rendering = Render(number, page);
            (double width, double height) = Measure(rendering, page);
            SlideBuilder slide = CreateSlide(package, width, height);
            var converter = new ScannedPageConverter(textReader, InstalledFonts.Current, _fonts);
            if (converter.Convert(rendering.Image, slide, rendering.PointsPerPixel, cancellationToken) == 0)
                return ConvertToPicture(number, page, package);
            Notes.Recognized.Add(number);
            return slide;
        }
        finally
        {
            ScanTurn.Release();
        }
    }

    private ITextReader? OpenTextReader(Action<int> onDownload, CancellationToken cancellationToken)
    {
        if (_textReader is not null || Notes.Problem is not null)
            return _textReader;
        try
        {
            _textReader = openReader(onDownload, cancellationToken);
        }
        catch (RecognitionUnavailableException ex)
        {
            Notes.Problem = ex.Problem;
        }
        return _textReader;
    }

    /// <summary>Keeps the original picture when it can be read, and a drawing of the page otherwise.</summary>
    private SlideBuilder ConvertToPicture(int number, PageContent? page, PresentationPackage package)
    {
        if (page is not null && !page.Issues.Contains(ReadingIssue.ImageSkipped))
            return ConvertDrawn(number, page, package);

        Rendering rendering = Render(number, page);
        (double width, double height) = Measure(rendering, page);
        SlideBuilder slide = CreateSlide(package, width, height);
        EncodedPicture picture = PictureEncoder.EncodePhoto(rendering.Image.Width, rendering.Image.Height, rendering.Image.Data);
        PictureWriter.WriteUpright(slide, picture, new RectD(0, 0, width, height));
        return slide;
    }

    private SlideBuilder CreateSlide(PresentationPackage package, double width, double height) =>
        new(SlideFrame.Fit(width, height, package.Width, package.Height), names, package.Media);

    private Rendering Render(int number, PageContent? page)
    {
        int dpi = ScannedPageConverter.Dpi;
        if (page is not null)
            dpi = (int)Math.Max(PointsPerInch / 2, Math.Min(dpi, LongestSide * PointsPerInch / Math.Max(page.Width, page.Height)));
        using IBitmapImage? bitmap = PdfPageRendererProvider.Current.RenderPageAtDpi(path, number, dpi);
        if (bitmap is null)
            throw new PageUnreadableException(number);
        return new Rendering(ColorImage.From(bitmap), page is null ? PointsPerInch / dpi : page.Width / bitmap.Width);
    }

    /// <summary>The exact size of the page where it is known; a drawing is rounded to whole pixels.</summary>
    private static (double Width, double Height) Measure(Rendering rendering, PageContent? page) => page is null
        ? (rendering.Image.Width * rendering.PointsPerPixel, rendering.Image.Height * rendering.PointsPerPixel)
        : (page.Width, page.Height);
}

/// <summary>Neither reader can open this page.</summary>
public sealed class PageUnreadableException(int page) : Exception($"Page {page} cannot be read.")
{
    public int Page { get; } = page;
}
