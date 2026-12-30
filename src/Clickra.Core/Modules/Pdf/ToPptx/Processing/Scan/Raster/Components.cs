namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

/// <summary>Pixels that touch each other, also at the corners unless stated otherwise.</summary>
internal readonly record struct Component(int Label, PixelRect Bounds, int Area);

/// <summary>Splits a mask into connected areas.</summary>
internal sealed class Components
{
    private Components(int width, int height, int[] labels, IReadOnlyList<Component> items) =>
        (Width, Height, Labels, Items) = (width, height, labels, items);

    public int Width { get; }
    public int Height { get; }

    /// <summary>The label of every pixel; 0 where nothing is set.</summary>
    public int[] Labels { get; } // skipcq: CS-W1096 — one label per pixel; a copy for every reader would be slow.

    public IReadOnlyList<Component> Items { get; }

    public static Components Find(Mask mask, bool joinCorners = true)
    {
        int width = mask.Width, height = mask.Height;
        var labels = new int[width * height];
        var items = new List<Component>();
        for (int first = 0; first < labels.Length; first++)
        {
            if (mask.Bits[first] == 0 || labels[first] != 0)
                continue;
            items.Add(Flood(mask, labels, first, items.Count + 1, joinCorners));
        }
        return new Components(width, height, labels, items);
    }

    /// <summary>Gives the label to every pixel that is connected to the first one.</summary>
    private static Component Flood(Mask mask, int[] labels, int first, int label, bool joinCorners)
    {
        int width = mask.Width, height = mask.Height, area = 0;
        int x0 = width, y0 = height, x1 = 0, y1 = 0;
        var pending = new Stack<int>();
        labels[first] = label;
        pending.Push(first);
        while (pending.TryPop(out int at))
        {
            int x = at % width, y = at / width;
            area++;
            (x0, x1) = (Math.Min(x0, x), Math.Max(x1, x + 1));
            (y0, y1) = (Math.Min(y0, y), Math.Max(y1, y + 1));
            for (int ny = Math.Max(y - 1, 0); ny <= Math.Min(y + 1, height - 1); ny++)
            {
                for (int nx = Math.Max(x - 1, 0); nx <= Math.Min(x + 1, width - 1); nx++)
                {
                    int next = ny * width + nx;
                    if (mask.Bits[next] == 0 || labels[next] != 0 || (!joinCorners && nx != x && ny != y))
                        continue;
                    labels[next] = label;
                    pending.Push(next);
                }
            }
        }
        return new Component(label, new PixelRect(x0, y0, x1, y1), area);
    }

    public Mask Select(IReadOnlySet<int> labels) => Mask.From(Width, Height, i => Labels[i] != 0 && labels.Contains(Labels[i]));

    /// <summary>One component cut out to its bounds.</summary>
    public Mask Cut(Component component)
    {
        PixelRect bounds = component.Bounds;
        return Mask.From(bounds.Width, bounds.Height, i =>
            Labels[(bounds.Y0 + i / bounds.Width) * Width + bounds.X0 + i % bounds.Width] == component.Label);
    }
}
