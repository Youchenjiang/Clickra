using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>Fills polygons; overlapping rings cut holes into each other.</summary>
internal static class PolygonFill
{
    /// <summary>Sets every pixel whose middle lies inside.</summary>
    public static Mask Fill(IReadOnlyList<PointD[]> rings, int width, int height)
    {
        var mask = new Mask(width, height);
        var crossings = new List<double>();
        for (int y = 0; y < height; y++)
        {
            Cross(rings, y + 0.5, crossings);
            for (int i = 0; i + 1 < crossings.Count; i += 2)
            {
                int from = Math.Max((int)Math.Ceiling(crossings[i] - 0.5), 0);
                int to = Math.Min((int)Math.Ceiling(crossings[i + 1] - 0.5), width);
                for (int x = from; x < to; x++)
                    mask[x, y] = true;
            }
        }
        return mask;
    }

    /// <summary>The covered share of every pixel, for smooth edges.</summary>
    public static float[] Coverage(IReadOnlyList<PointD[]> rings, int width, int height)
    {
        const int rowsPerPixel = 4;
        var coverage = new float[width * height];
        var crossings = new List<double>();
        for (int row = 0; row < height * rowsPerPixel; row++)
        {
            Cross(rings, (row + 0.5) / rowsPerPixel, crossings);
            int line = row / rowsPerPixel * width;
            for (int i = 0; i + 1 < crossings.Count; i += 2)
            {
                double from = Math.Max(crossings[i], 0), to = Math.Min(crossings[i + 1], width);
                for (int x = (int)from; x < to; x++)
                    coverage[line + x] += (float)((Math.Min(to, x + 1) - Math.Max(from, x)) / rowsPerPixel);
            }
        }
        return coverage;
    }

    private static void Cross(IReadOnlyList<PointD[]> rings, double y, List<double> crossings)
    {
        crossings.Clear();
        foreach (PointD[] ring in rings)
        {
            for (int i = 0; i < ring.Length; i++)
            {
                PointD a = ring[i], b = ring[(i + 1) % ring.Length];
                if (a.Y <= y != b.Y <= y)
                    crossings.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
        }
        crossings.Sort();
    }
}
