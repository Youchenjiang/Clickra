using System.Xml.Linq;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Writes text blocks as text boxes whose lines keep their place on the page.</summary>
internal static class TextBoxWriter
{
    /// <summary>
    /// With an exact line height PowerPoint puts the baseline about this share of the font size above the bottom of
    /// the line.
    /// </summary>
    private const double Descent = 0.2;

    private const int MaxNameLength = 20;

    public static void Write(SlideBuilder slide, TextBlock block, FontSubstitution fonts)
    {
        List<TextLine> lines = block.Lines;
        double[] heights = LineHeights(lines);
        RectD box = PlaceBox(block, heights);

        PointD direction = lines[0].Direction;
        PointD middle = new(
            box.Center.X * direction.X - box.Center.Y * direction.Y, box.Center.X * direction.Y + box.Center.Y * direction.X);
        var bounds = new RectD(
            middle.X - box.Width / 2, middle.Y - box.Height / 2, middle.X + box.Width / 2, middle.Y + box.Height / 2);
        double degrees = Math.Atan2(direction.Y, direction.X) * 180 / Math.PI;

        string text = lines[0].Text;
        string name = $"{slide.Names.Text} {(text.Length > MaxNameLength ? text[..MaxNameLength] : text)}";
        slide.Add(new XElement(
            SlideXml.P + "sp",
            slide.NonVisual("sp", name, new XAttribute("txBox", 1)),
            new XElement(
                SlideXml.P + "spPr",
                SlideXml.Transform(SlideXml.A + "xfrm", slide.Frame, bounds, degrees),
                new XElement(SlideXml.A + "prstGeom", new XAttribute("prst", "rect"), new XElement(SlideXml.A + "avLst")),
                new XElement(SlideXml.A + "noFill")),
            new XElement(
                SlideXml.P + "txBody",
                BodyProperties(),
                new XElement(SlideXml.A + "lstStyle"),
                lines.Select((line, index) => Paragraph(line, heights[index], block.Alignment, slide.Frame, fonts)))));
    }

    private static double[] LineHeights(List<TextLine> lines)
    {
        var heights = new double[lines.Count];
        heights[0] = 1.2 * lines[0].Size;
        for (int i = 1; i < lines.Count; i++)
            heights[i] = lines[i].Baseline - lines[i - 1].Baseline + Descent * (lines[i].Size - lines[i - 1].Size);
        return heights;
    }

    /// <summary>The text box in the direction of the text: x runs along the lines.</summary>
    private static RectD PlaceBox(TextBlock block, double[] heights)
    {
        List<TextLine> lines = block.Lines;
        double width = lines.Max(line => line.End - line.Start);
        // Room for a substitute font that runs a little wider.
        double room = 0.06 * width + 0.5 * lines[0].Size;
        double top = lines[0].Baseline - heights[0] + Descent * lines[0].Size;
        double height = heights.Sum() + Descent * lines[^1].Size;
        double left = block.Alignment switch
        {
            TextAlignment.Center => lines.Average(line => line.Middle) - (width + room) / 2,
            TextAlignment.Right => lines.Max(line => line.End) - width - room,
            _ => lines.Min(line => line.Start),
        };
        return new RectD(left, top, left + width + room, top + height);
    }

    private static XElement BodyProperties() => new(
        SlideXml.A + "bodyPr",
        new XAttribute("wrap", "none"),
        new XAttribute("lIns", 0),
        new XAttribute("tIns", 0),
        new XAttribute("rIns", 0),
        new XAttribute("bIns", 0),
        new XAttribute("anchor", "t"),
        new XElement(SlideXml.A + "noAutofit"));

    private static XElement Paragraph(
        TextLine line, double height, TextAlignment alignment, SlideFrame frame, FontSubstitution fonts)
    {
        string side = alignment switch { TextAlignment.Center => "ctr", TextAlignment.Right => "r", _ => "l" };
        int spacing = Math.Clamp((int)Math.Round(height * frame.PointScale * 100), 0, 158400);
        var paragraph = new XElement(
            SlideXml.A + "p",
            new XElement(
                SlideXml.A + "pPr",
                new XAttribute("algn", side),
                new XElement(SlideXml.A + "lnSpc", new XElement(SlideXml.A + "spcPts", new XAttribute("val", spacing)))));
        foreach (IReadOnlyList<TextCharacter> run in SplitRuns(line))
            paragraph.Add(Run(run, line.Tracking, frame, fonts));
        return paragraph;
    }

    private static IEnumerable<IReadOnlyList<TextCharacter>> SplitRuns(TextLine line)
    {
        var run = new List<TextCharacter>();
        foreach (TextCharacter character in line.Characters)
        {
            if (run.Count > 0 && !LooksAlike(run[0], character))
            {
                yield return run;
                run = [];
            }
            run.Add(character);
        }
        yield return run;
    }

    private static bool LooksAlike(TextCharacter a, TextCharacter b) =>
        a.Font == b.Font && a.Color == b.Color && Math.Abs(a.Size - b.Size) < 0.05;

    private static XElement Run(IReadOnlyList<TextCharacter> run, double tracking, SlideFrame frame, FontSubstitution fonts)
    {
        TextCharacter first = run[0];
        string text = XmlSafe.Clean(string.Concat(run.Select(character => character.Text)));
        // Half points are the finest step PowerPoint shows.
        int size = Math.Clamp((int)Math.Round(first.Size * frame.PointScale * 2) * 50, 100, 400000);
        int spacing = (int)Math.Round(tracking * frame.PointScale * 100);
        string face = fonts.Resolve(first.Font.Family, text);
        XElement Typeface(string kind) => new(SlideXml.A + kind, new XAttribute("typeface", face));
        return new XElement(
            SlideXml.A + "r",
            new XElement(
                SlideXml.A + "rPr",
                new XAttribute("sz", size),
                new XAttribute("b", first.Font.Bold ? 1 : 0),
                new XAttribute("i", first.Font.Italic ? 1 : 0),
                spacing != 0 ? new XAttribute("spc", Math.Clamp(spacing, -400000, 400000)) : null,
                new XAttribute("dirty", 0),
                SlideXml.SolidFill(first.Color),
                Typeface("latin"),
                Typeface("ea"),
                Typeface("cs")),
            new XElement(SlideXml.A + "t", text));
    }
}
