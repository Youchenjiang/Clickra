namespace Clickra.Core.Rendering;

/// <summary>
/// Turns and cuts rows of 32-bit pixels by moving them, so every pixel keeps its exact value. Drawing the picture
/// on a canvas instead would blend transparent pixels.
/// </summary>
internal static class PixelMover
{
    /// <summary>A picture in memory; <paramref name="Stride"/> is the length of a row in pixels.</summary>
    internal readonly ref struct Plane(Span<uint> pixels, int width, int height, int stride)
    {
        public Span<uint> Pixels { get; } = pixels;
        public int Width { get; } = width;
        public int Height { get; } = height;
        public int Stride { get; } = stride;

        public Span<uint> Row(int y) => Pixels.Slice(y * Stride, Width);
    }

    /// <summary>Fills <paramref name="target"/>, whose sides are swapped when the turn swaps them.</summary>
    public static void Turn(Plane source, Plane target, ImageTurn turn)
    {
        for (int y = 0; y < source.Height; y++)
        {
            Span<uint> row = source.Row(y);
            switch (turn)
            {
                case ImageTurn.Right:
                    FillColumn(row, target, source.Height - 1 - y, fromBottom: false);
                    break;
                case ImageTurn.Left:
                    FillColumn(row, target, y, fromBottom: true);
                    break;
                case ImageTurn.MirrorVertical:
                    row.CopyTo(target.Row(source.Height - 1 - y));
                    break;
                default:
                    Span<uint> mirrored = target.Row(turn == ImageTurn.HalfTurn ? source.Height - 1 - y : y);
                    row.CopyTo(mirrored);
                    mirrored.Reverse();
                    break;
            }
        }
    }

    public static void Crop(Plane source, Plane target, PixelArea area)
    {
        for (int y = 0; y < area.Height; y++)
            source.Row(area.Y + y).Slice(area.X, area.Width).CopyTo(target.Row(y));
    }

    private static void FillColumn(ReadOnlySpan<uint> row, Plane target, int column, bool fromBottom)
    {
        int step = fromBottom ? -target.Stride : target.Stride;
        int at = column + (fromBottom ? (target.Height - 1) * target.Stride : 0);
        foreach (uint pixel in row)
        {
            target.Pixels[at] = pixel;
            at += step;
        }
    }
}
