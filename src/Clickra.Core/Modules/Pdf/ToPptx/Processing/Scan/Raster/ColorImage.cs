using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>A rectangle of whole pixels; the right and bottom edges are not part of it.</summary>
internal readonly record struct PixelRect(int X0, int Y0, int X1, int Y1)
{
    public int Width => X1 - X0;
    public int Height => Y1 - Y0;
    public bool IsEmpty => X1 <= X0 || Y1 <= Y0;

    public PixelRect Grow(int by) => new(X0 - by, Y0 - by, X1 + by, Y1 + by);

    public PixelRect ClampTo(int width, int height) =>
        new(Math.Clamp(X0, 0, width), Math.Clamp(Y0, 0, height), Math.Clamp(X1, 0, width), Math.Clamp(Y1, 0, height));
}

/// <summary>A colour with decimals, for averages of pixels.</summary>
internal readonly record struct PixelColor(float R, float G, float B)
{
    public float DistanceTo(PixelColor other) => MathF.Sqrt(
        (R - other.R) * (R - other.R) + (G - other.G) * (G - other.G) + (B - other.B) * (B - other.B));

    /// <summary>The largest difference of any channel.</summary>
    public float LargestGap(PixelColor other) =>
        Math.Max(Math.Abs(R - other.R), Math.Max(Math.Abs(G - other.G), Math.Abs(B - other.B)));

    public static PixelColor Median(IReadOnlyList<PixelColor> colors)
    {
        if (colors.Count == 0)
            return default;
        float Middle(Func<PixelColor, float> channel)
        {
            var values = new float[colors.Count];
            for (int i = 0; i < values.Length; i++)
                values[i] = channel(colors[i]);
            return Statistics.Median(values);
        }
        return new PixelColor(Middle(color => color.R), Middle(color => color.G), Middle(color => color.B));
    }
}

/// <summary>An opaque picture with three bytes (red, green, blue) per pixel.</summary>
internal sealed class ColorImage(int width, int height, byte[] data)
{
    public ColorImage(int width, int height) : this(width, height, new byte[width * height * 3])
    {
    }

    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Data { get; } = data; // skipcq: CS-W1096 — the pixels themselves; a copy for every reader would be slow.

    public PixelColor this[int x, int y]
    {
        get
        {
            int at = (y * Width + x) * 3;
            return new PixelColor(Data[at], Data[at + 1], Data[at + 2]);
        }
        set
        {
            int at = (y * Width + x) * 3;
            Data[at] = ToByte(value.R);
            Data[at + 1] = ToByte(value.G);
            Data[at + 2] = ToByte(value.B);
        }
    }

    public static ColorImage From(IBitmapImage bitmap) =>
        new(bitmap.Width, bitmap.Height, BitmapServiceProvider.Current.EncodeRawPixels(bitmap, 3));

    /// <summary>
    /// The last column and row of a rendered page are often only partly covered and look washed out; they take the
    /// colour of their neighbours.
    /// </summary>
    public void RepeatLastPixels()
    {
        for (int y = 0; y < Height && Width > 1; y++)
            this[Width - 1, y] = this[Width - 2, y];
        for (int x = 0; x < Width && Height > 1; x++)
            this[x, Height - 1] = this[x, Height - 2];
    }

    public ColorImage Crop(PixelRect area)
    {
        var part = new ColorImage(area.Width, area.Height);
        for (int y = 0; y < area.Height; y++)
            Array.Copy(Data, ((area.Y0 + y) * Width + area.X0) * 3, part.Data, y * area.Width * 3, area.Width * 3);
        return part;
    }

    /// <summary>Marks the pixels whose colour is further than <paramref name="threshold"/> from <paramref name="color"/>.</summary>
    public Mask FurtherThan(PixelColor color, float threshold, PixelRect area)
    {
        var mask = new Mask(area.Width, area.Height);
        for (int y = 0; y < area.Height; y++)
        {
            for (int x = 0; x < area.Width; x++)
                mask[x, y] = this[area.X0 + x, area.Y0 + y].DistanceTo(color) > threshold;
        }
        return mask;
    }

    private static byte ToByte(float value) => (byte)Math.Clamp(MathF.Round(value), 0, 255);
}
