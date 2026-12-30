using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>
/// Text recognition often misses the small Chinese comma and full stop. This looks for them between the parts of a
/// line and at its end.
/// </summary>
internal static class PunctuationFinder
{
    private const string ListComma = "\u3001";
    private const string FullStop = "\u3002";

    public static void AddMissing(IReadOnlyList<ScannedLine> lines, ColorImage image, Mask eraser)
    {
        foreach (List<ScannedLine> row in GroupRows(lines))
        {
            for (int i = 0; i < row.Count; i++)
            {
                ScannedLine line = row[i];
                if (!line.Tokens[^1].IsEastAsian || line.Tokens[^1].IsPunctuation)
                    continue;
                double next = i + 1 < row.Count ? row[i + 1].X0 : line.X1 + 1.1 * line.Size;
                double gap = next - line.X1;
                if (gap >= 0.25 * line.Size && gap <= 1.8 * line.Size)
                    AddBetween(line, next, image, eraser);
            }
        }
    }

    private static List<List<ScannedLine>> GroupRows(IReadOnlyList<ScannedLine> lines)
    {
        var rows = new List<List<ScannedLine>>();
        foreach (ScannedLine line in lines.OrderBy(line => line.X0))
        {
            List<ScannedLine>? row = rows.Find(candidate =>
                Math.Abs(candidate[^1].Baseline - line.Baseline) < 0.3 * candidate[^1].Size &&
                Math.Abs(candidate[^1].Size - line.Size) < 0.2 * candidate[^1].Size);
            if (row is null)
                rows.Add([line]);
            else
                row.Add(line);
        }
        return rows;
    }

    private static void AddBetween(ScannedLine line, double next, ColorImage image, Mask eraser)
    {
        var area = new PixelRect(
            (int)line.X1 + 1, (int)(line.Baseline - line.Size), (int)next - 1, (int)(line.Baseline + 0.15 * line.Size))
            .ClampTo(image.Width, image.Height);
        if (area.Width < 2 || area.Height < 2)
            return;
        Mask ink = image.FurtherThan(line.Background, line.Threshold, area);
        Components components = Components.Find(ink);
        // Ink at the sides belongs to the neighbouring characters.
        Component? largest = components.Items
            .Where(item => item.Bounds.X0 > 0 && item.Bounds.X1 < ink.Width && item.Area >= 4)
            .OrderByDescending(item => item.Area)
            .Select(item => (Component?)item)
            .FirstOrDefault();
        if (largest is not { } mark)
            return;

        PixelRect bounds = mark.Bounds;
        double middle = area.Y0 + (bounds.Y0 + bounds.Y1 - 1) / 2.0;
        if (bounds.Height > 0.45 * line.Size || bounds.Width > 0.6 * line.Size || middle < line.Baseline - 0.5 * line.Size)
            return;

        string text = IsRing(components.Cut(mark)) ? FullStop : ListComma;
        line.Tokens.Add(new ScannedToken(text, area.X0 + bounds.X0, area.X0 + bounds.X1, false)
        {
            Size = line.Size,
            Baseline = line.Baseline,
            Color = line.Color,
            Bold = line.Tokens[^1].Bold,
        });
        eraser.Add(Mask.From(bounds.Width, bounds.Height, _ => true), area.X0 + bounds.X0, area.Y0 + bounds.Y0);
    }

    /// <summary>The full stop is a small ring, the comma a filled stroke.</summary>
    private static bool IsRing(Mask mark)
    {
        double shape = (double)mark.Width / Math.Max(mark.Height, 1);
        int left = Math.Max(1, mark.Width / 3), top = Math.Max(1, mark.Height / 3);
        var middle = new PixelRect(left, top, mark.Width - left, mark.Height - top);
        return shape is > 0.7 and < 1.4 && !middle.IsEmpty && mark.Crop(middle).Count < 0.1 * middle.Width * middle.Height;
    }
}
