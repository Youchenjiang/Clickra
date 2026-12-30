namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

/// <summary>A point on the page, in PDF points with the origin at the top left corner.</summary>
internal readonly record struct PointD(double X, double Y)
{
    public static PointD operator +(PointD a, PointD b) => new(a.X + b.X, a.Y + b.Y);
    public static PointD operator -(PointD a, PointD b) => new(a.X - b.X, a.Y - b.Y);
    public static PointD operator *(PointD a, double k) => new(a.X * k, a.Y * k);

    public double Length => Math.Sqrt(X * X + Y * Y);

    public double DistanceTo(PointD other) => (this - other).Length;

    public double Dot(PointD other) => X * other.X + Y * other.Y;

    public double Cross(PointD other) => X * other.Y - Y * other.X;

    /// <summary>The same direction with length 1; a zero vector stays as it is.</summary>
    public PointD Unit() => this * (1 / Math.Max(Length, 1e-9));

    /// <summary>The same length, a quarter turn further from x towards y.</summary>
    public PointD QuarterTurn()
    {
        double across = -Y, down = X;
        return new PointD(across, down);
    }
}

/// <summary>An axis-aligned rectangle given by its left, top, right and bottom edges.</summary>
internal readonly record struct RectD(double X0, double Y0, double X1, double Y1)
{
    public double Width => X1 - X0;
    public double Height => Y1 - Y0;
    public double Area => Math.Max(Width, 0) * Math.Max(Height, 0);
    public PointD Center => new((X0 + X1) / 2, (Y0 + Y1) / 2);

    public bool Contains(RectD other, double tolerance = 0) =>
        other.X0 >= X0 - tolerance && other.Y0 >= Y0 - tolerance &&
        other.X1 <= X1 + tolerance && other.Y1 <= Y1 + tolerance;

    public bool Overlaps(RectD other) =>
        other.X0 < X1 && other.X1 > X0 && other.Y0 < Y1 && other.Y1 > Y0;

    public PointD[] ToRing() => [new(X0, Y0), new(X1, Y0), new(X1, Y1), new(X0, Y1)];

    public static RectD Around(IEnumerable<PointD> points)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (PointD point in points)
        {
            x0 = Math.Min(x0, point.X);
            y0 = Math.Min(y0, point.Y);
            x1 = Math.Max(x1, point.X);
            y1 = Math.Max(y1, point.Y);
        }
        return x0 > x1 ? default : new RectD(x0, y0, x1, y1);
    }
}
