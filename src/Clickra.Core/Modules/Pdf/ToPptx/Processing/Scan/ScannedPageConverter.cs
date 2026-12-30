using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Layers;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;

/// <summary>
/// Rebuilds a page that is one flat picture: recognizes the text, erases it from the picture, takes the rest apart
/// into shapes and pictures, and puts text boxes on top.
/// </summary>
internal sealed class ScannedPageConverter(ITextReader reader, InstalledFonts installed, FontSubstitution fonts)
{
    /// <summary>The resolution a page is looked at with.</summary>
    public const int Dpi = 200;

    private const double LowestScore = 0.85;
    private const string DrawnLetters = "OoQAVIl0";

    private readonly LineFontChooser _fontChooser = new(new FontMatcher(installed));

    private sealed record PlacedLine(ScannedLine Line, TextTurn Turn, LineFonts Fonts);

    /// <summary>
    /// Returns the number of text lines written. A page without text stays untouched and gives 0, so a photo is not
    /// taken apart.
    /// </summary>
    public int Convert(ColorImage page, SlideBuilder slide, double pointsPerPixel, CancellationToken cancellationToken)
    {
        page.RepeatLastPixels();
        RecognizedLine[] recognized = reader.Read(page, cancellationToken)
            .Where(line => line.Score >= LowestScore && !string.IsNullOrWhiteSpace(line.Text))
            .ToArray();
        recognized = recognized.Where(line => !IsDrawing(line, recognized)).ToArray();
        if (recognized.Length == 0)
            return 0;

        var eraser = new Mask(page.Width, page.Height);
        var lines = new List<PlacedLine>();
        var logos = new List<KeptLogo>();
        foreach (IGrouping<TextTurn, RecognizedLine> group in recognized.GroupBy(line => line.Turn))
        {
            ColorImage view = Turning.Turn(page, group.Key);
            var viewEraser = new Mask(view.Width, view.Height);
            List<ScannedLine> scanned = Analyze(group, view, viewEraser, page);
            PunctuationFinder.AddMissing(scanned, view, viewEraser);
            foreach (ScannedLine line in scanned)
            {
                LineFonts chosen = _fontChooser.Choose(line, view);
                LineSizer.Fit(line, chosen);
                if (group.Key == TextTurn.Upright && chosen.Logo.Count > 0 && LogoKeeper.Keep(chosen.Logo, line, view) is { } logo)
                    logos.Add(logo);
                else
                    chosen = chosen with { Logo = [] };
                lines.Add(new PlacedLine(line, group.Key, chosen));
            }
            eraser.Add(Turning.TurnBack(viewEraser, group.Key, page.Width, page.Height), 0, 0);
        }

        Inpainter.Fill(page, eraser.Dilate((int)Math.Round(Dpi / 60.0) | 1));
        cancellationToken.ThrowIfCancellationRequested();
        WriteLayers(page, slide, pointsPerPixel, cancellationToken);
        foreach (KeptLogo logo in logos)
            PictureWriter.WriteUpright(slide, logo.Picture, ToPoints(logo.Place, pointsPerPixel));
        return WriteText(lines, slide, page, pointsPerPixel);
    }

    /// <summary>
    /// A ring or triangle can look like a letter to the model. A single such letter counts as text only when other
    /// text of its size stands on the page.
    /// </summary>
    private static bool IsDrawing(RecognizedLine line, IReadOnlyList<RecognizedLine> all)
    {
        string text = line.Text.Trim();
        return text.Length == 1 && DrawnLetters.Contains(text[0]) && all.All(other =>
            other.Turn != line.Turn || other.Text.Trim().Length <= 1 ||
            Math.Abs(other.Region.Height - line.Region.Height) >= 0.25 * line.Region.Height);
    }

    private static List<ScannedLine> Analyze(IEnumerable<RecognizedLine> group, ColorImage view, Mask eraser, ColorImage page)
    {
        var analyzer = new LineAnalyzer(view, eraser, Dpi);
        return group
            .Select(line => analyzer.Analyze(line, Turning.Turn(line.Region.Bounds, line.Turn, page.Width, page.Height)))
            .OfType<ScannedLine>()
            .ToList();
    }

    private static void WriteLayers(ColorImage page, SlideBuilder slide, double pointsPerPixel, CancellationToken cancellationToken)
    {
        PageLayers layers = LayerSplitter.Split(page, cancellationToken);
        if (layers.IsPhoto)
        {
            EncodedPicture photo = PictureEncoder.EncodePhoto(page.Width, page.Height, page.Data);
            PictureWriter.WriteUpright(slide, photo, ToPoints(new PixelRect(0, 0, page.Width, page.Height), pointsPerPixel));
            return;
        }
        if (slide.IsPageSized)
            slide.SetBackground(ToInk(layers.Background));
        else
            ShapeWriter.WriteTraced(slide, [], new BasicShape(BasicShapeKind.Rectangle, new RectD(0, 0, page.Width * pointsPerPixel, page.Height * pointsPerPixel)), ToInk(layers.Background));

        double scale = pointsPerPixel / layers.Scale;
        foreach (ColorArea area in layers.Areas)
        {
            BasicShape? basic = area.Basic is { } shape
                ? shape with { Bounds = Scale(shape.Bounds, scale), Radius = shape.Radius * scale }
                : null;
            ShapeWriter.WriteTraced(slide, area.Outlines.Select(outline => Scale(outline, scale)).ToArray(), basic, ToInk(area.Color));
        }
        foreach (PictureRegion region in layers.Pictures)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (EncodedPicture picture, PixelRect place) = PictureCutter.Cut(page, layers, region);
            PictureWriter.WriteUpright(slide, picture, ToPoints(place, pointsPerPixel));
        }
    }

    private int WriteText(List<PlacedLine> lines, SlideBuilder slide, ColorImage page, double pointsPerPixel)
    {
        var assembler = new ScannedTextAssembler(pointsPerPixel);
        int count = 0;
        foreach (IGrouping<TextTurn, PlacedLine> group in lines.GroupBy(line => line.Turn))
        {
            PointD offset = Turning.LineOffset(group.Key, page.Width, page.Height);
            List<TextLine> textLines = assembler.Assemble(
                group.Select(line => (line.Line, line.Fonts)), Turning.Direction(group.Key), offset);
            foreach (TextBlock block in TextAssembler.GroupBlocks(textLines))
            {
                ScannedTextAssembler.Even(block);
                TextBoxWriter.Write(slide, block, fonts);
            }
            count += textLines.Count;
        }
        return count;
    }

    private static RectD Scale(RectD rect, double by) => new(rect.X0 * by, rect.Y0 * by, rect.X1 * by, rect.Y1 * by);

    private static OutlinePath Scale(OutlinePath outline, double by)
    {
        var scaled = new OutlinePath(outline.Start * by) { IsClosed = true };
        scaled.Steps.AddRange(outline.Steps.Select(step => step.IsCurve
            ? new OutlineStep(step.End * by, step.Control1!.Value * by, step.Control2!.Value * by)
            : new OutlineStep(step.End * by)));
        return scaled;
    }

    private static RectD ToPoints(PixelRect place, double pointsPerPixel) => Scale(new RectD(place.X0, place.Y0, place.X1, place.Y1), pointsPerPixel);

    private static InkColor ToInk(PixelColor color) =>
        new(PictureCutter.ToByte(color.R), PictureCutter.ToByte(color.G), PictureCutter.ToByte(color.B));
}
