using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>Turns a page so that text on its side can be worked on as if it stood upright.</summary>
internal static class Turning
{
    public static ColorImage Turn(ColorImage image, TextTurn turn)
    {
        if (turn == TextTurn.Upright)
            return image;
        var turned = new ColorImage(image.Height, image.Width);
        for (int y = 0; y < turned.Height; y++)
        {
            for (int x = 0; x < turned.Width; x++)
            {
                (int fromX, int fromY) = Back(x, y, turn, image.Width, image.Height);
                image.Data.AsSpan((fromY * image.Width + fromX) * 3, 3).CopyTo(turned.Data.AsSpan((y * turned.Width + x) * 3, 3));
            }
        }
        return turned;
    }

    /// <summary>Turns a mask of the turned page back; the size given is that of the original page.</summary>
    public static Mask TurnBack(Mask mask, TextTurn turn, int width, int height)
    {
        if (turn == TextTurn.Upright)
            return mask;
        var original = new Mask(width, height);
        for (int y = 0; y < mask.Height; y++)
        {
            for (int x = 0; x < mask.Width; x++)
            {
                if (!mask[x, y])
                    continue;
                (int toX, int toY) = Back(x, y, turn, width, height);
                original[toX, toY] = true;
            }
        }
        return original;
    }

    /// <summary>Where a rectangle of the page lies after turning.</summary>
    public static RectD Turn(RectD area, TextTurn turn, int width, int height) => turn switch
    {
        TextTurn.ReadsUp => new RectD(height - area.Y1, area.X0, height - area.Y0, area.X1),
        TextTurn.ReadsDown => new RectD(area.Y0, width - area.X1, area.Y1, width - area.X0),
        _ => area,
    };

    /// <summary>The direction of the text on the original page.</summary>
    public static PointD Direction(TextTurn turn) => turn switch
    {
        TextTurn.ReadsUp => new PointD(0, -1),
        TextTurn.ReadsDown => new PointD(0, 1),
        _ => new PointD(1, 0),
    };

    /// <summary>
    /// The distance between a place on the turned page and the same place measured along (X) and across (Y) the text
    /// direction on the original page.
    /// </summary>
    public static PointD LineOffset(TextTurn turn, int width, int height) => turn switch
    {
        TextTurn.ReadsUp => new PointD(-height, 0),
        TextTurn.ReadsDown => new PointD(0, -width),
        _ => default,
    };

    private static (int X, int Y) Back(int x, int y, TextTurn turn, int width, int height) => turn switch
    {
        TextTurn.ReadsUp => (y, height - 1 - x),
        TextTurn.ReadsDown => (width - 1 - y, x),
        _ => (x, y),
    };
}
