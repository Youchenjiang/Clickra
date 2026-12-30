namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>A picture whose pixels are either set or not.</summary>
internal sealed class Mask(int width, int height)
{
    private readonly byte[] _bits = new byte[width * height];

    public int Width { get; } = width;
    public int Height { get; } = height;

    /// <summary>One byte per pixel, 0 or 1, row by row.</summary>
    public byte[] Bits => _bits;

    public bool this[int x, int y]
    {
        get => _bits[y * Width + x] != 0;
        set => _bits[y * Width + x] = value ? (byte)1 : (byte)0;
    }

    public int Count => _bits.Count(bit => bit != 0);

    public bool IsEmpty => Array.TrueForAll(_bits, bit => bit == 0);

    public Mask Clone()
    {
        var copy = new Mask(Width, Height);
        _bits.CopyTo(copy._bits, 0);
        return copy;
    }

    public static Mask From(int width, int height, Func<int, bool> isSet)
    {
        var mask = new Mask(width, height);
        for (int i = 0; i < mask._bits.Length; i++)
            mask._bits[i] = isSet(i) ? (byte)1 : (byte)0;
        return mask;
    }

    /// <summary>The smallest rectangle around all set pixels; empty when none is set.</summary>
    public PixelRect Bounds()
    {
        int x0 = Width, y0 = Height, x1 = 0, y1 = 0;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (_bits[y * Width + x] == 0)
                    continue;
                x0 = Math.Min(x0, x);
                x1 = Math.Max(x1, x + 1);
                y0 = Math.Min(y0, y);
                y1 = Math.Max(y1, y + 1);
            }
        }
        return x0 >= x1 ? default : new PixelRect(x0, y0, x1, y1);
    }

    public Mask Crop(PixelRect area)
    {
        var part = new Mask(area.Width, area.Height);
        for (int y = 0; y < area.Height; y++)
            Array.Copy(_bits, (area.Y0 + y) * Width + area.X0, part._bits, y * area.Width, area.Width);
        return part;
    }

    /// <summary>Sets the pixels of <paramref name="part"/>, whose top left corner lies at the given position.</summary>
    public void Add(Mask part, int left, int top)
    {
        for (int y = Math.Max(0, -top); y < Math.Min(part.Height, Height - top); y++)
        {
            for (int x = Math.Max(0, -left); x < Math.Min(part.Width, Width - left); x++)
            {
                if (part[x, y])
                    this[left + x, top + y] = true;
            }
        }
    }

    public Mask Minus(Mask other) => From(Width, Height, i => _bits[i] != 0 && other._bits[i] == 0);

    public Mask And(Mask other) => From(Width, Height, i => _bits[i] != 0 && other._bits[i] != 0);

    /// <summary>Grows the set area by a square with the given odd side.</summary>
    public Mask Dilate(int side) => Sweep(side, true);

    /// <summary>Shrinks the set area by a square with the given odd side. The outside counts as set.</summary>
    public Mask Erode(int side) => Sweep(side, false);

    public Mask Open(int side) => Erode(side).Dilate(side);

    public Mask Close(int side) => Dilate(side).Erode(side);

    /// <summary>Grows the set area by a disc with the given odd diameter.</summary>
    public Mask DilateRound(int diameter)
    {
        float reach = diameter / 2f;
        float[] distance = DistanceField.ToNearest(this, true);
        return From(Width, Height, i => distance[i] < reach);
    }

    /// <summary>Shrinks the set area by a disc with the given odd diameter. The outside counts as set.</summary>
    public Mask ErodeRound(int diameter)
    {
        float reach = diameter / 2f;
        float[] distance = DistanceField.ToNearest(this, false);
        return From(Width, Height, i => distance[i] >= reach);
    }

    public Mask OpenRound(int diameter) => ErodeRound(diameter).DilateRound(diameter);

    public Mask CloseRound(int diameter) => DilateRound(diameter).ErodeRound(diameter);

    private Mask Sweep(int side, bool grow)
    {
        int reach = side / 2;
        if (reach == 0)
            return Clone();
        var rows = new Mask(Width, Height);
        Parallel.For(0, Height, y => SweepRow(_bits.AsSpan(y * Width, Width), rows._bits.AsSpan(y * Width, Width), reach, grow));
        var result = new Mask(Width, Height);
        SweepColumns(rows._bits, result._bits, reach, grow);
        return result;
    }

    /// <summary>Counts how many of the wanted pixels lie within reach while moving along a row.</summary>
    private static void SweepRow(ReadOnlySpan<byte> source, Span<byte> target, int reach, bool grow)
    {
        int wanted = grow ? 1 : 0, count = 0;
        for (int x = 0; x < Math.Min(reach, source.Length); x++)
            count += source[x] == wanted ? 1 : 0;
        for (int x = 0; x < source.Length; x++)
        {
            if (x + reach < source.Length && source[x + reach] == wanted)
                count++;
            if (x - reach - 1 >= 0 && source[x - reach - 1] == wanted)
                count--;
            target[x] = (byte)(count > 0 ? wanted : 1 - wanted);
        }
    }

    /// <summary>The same for all columns at once, row by row, which is much faster than column by column.</summary>
    private void SweepColumns(byte[] source, byte[] target, int reach, bool grow)
    {
        byte wanted = grow ? (byte)1 : (byte)0;
        var counts = new int[Width];
        for (int y = 0; y < Math.Min(reach, Height); y++)
            CountRow(source.AsSpan(y * Width, Width), wanted, 1, counts);
        for (int y = 0; y < Height; y++)
        {
            if (y + reach < Height)
                CountRow(source.AsSpan((y + reach) * Width, Width), wanted, 1, counts);
            if (y - reach - 1 >= 0)
                CountRow(source.AsSpan((y - reach - 1) * Width, Width), wanted, -1, counts);
            Span<byte> line = target.AsSpan(y * Width, Width);
            for (int x = 0; x < line.Length; x++)
                line[x] = counts[x] > 0 ? wanted : (byte)(1 - wanted);
        }
    }

    private static void CountRow(ReadOnlySpan<byte> row, byte wanted, int change, int[] counts)
    {
        for (int x = 0; x < row.Length; x++)
            counts[x] += row[x] == wanted ? change : 0;
    }
}
