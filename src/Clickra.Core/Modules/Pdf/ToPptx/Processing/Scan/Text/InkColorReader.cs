using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>Reads the colour of letters from their ink.</summary>
internal static class InkColorReader
{
    private const float DifferentColor = 60;

    /// <summary>Letters that belong together: columns from and to, component labels and ink area.</summary>
    private sealed record InkGroup(int X0, int X1, HashSet<int> Labels, int Area);

    /// <summary>The colour of the ink that is furthest from the background; the rest is softened by edges.</summary>
    public static PixelColor? StrongestColor(ColorImage image, Mask ink, PixelRect origin, Func<int, int, float> distance)
    {
        var pixels = new List<(float Distance, PixelColor Color)>();
        for (int y = 0; y < ink.Height; y++)
        {
            for (int x = 0; x < ink.Width; x++)
            {
                if (ink[x, y])
                    pixels.Add((distance(x, y), image[origin.X0 + x, origin.Y0 + y]));
            }
        }
        if (pixels.Count == 0)
            return null;
        float middle = Statistics.Median(pixels.Select(pixel => pixel.Distance));
        return PixelColor.Median(pixels.Where(pixel => pixel.Distance >= middle).Select(pixel => pixel.Color).ToArray());
    }

    /// <summary>
    /// The colour of every letter of a Latin word, when the letters can be told apart and do not all look alike.
    /// </summary>
    public static IReadOnlyList<ColoredCharacter>? SplitByColor(
        string word, ColorImage image, Mask ink, PixelRect origin, Func<int, int, float> distance)
    {
        if (word.Length < 2 || !word.All(char.IsAscii))
            return null;
        Components components = Components.Find(ink);
        List<InkGroup> groups = GroupColumns(components);
        DropSpecks(groups, word.Length);
        if (groups.Count != word.Length)
            return null;

        var letters = new ColoredCharacter[word.Length];
        for (int i = 0; i < letters.Length; i++)
        {
            if (StrongestColor(image, components.Select(groups[i].Labels), origin, distance) is not { } color)
                return null;
            letters[i] = new ColoredCharacter(word[i].ToString(), origin.X0 + groups[i].X0, origin.X0 + groups[i].X1, color);
        }
        PixelColor usual = PixelColor.Median(letters.Select(letter => letter.Color).ToArray());
        return letters.Any(letter => letter.Color.LargestGap(usual) >= DifferentColor) ? letters : null;
    }

    private static List<InkGroup> GroupColumns(Components components)
    {
        var groups = new List<InkGroup>();
        foreach (Component part in components.Items.Where(item => item.Area >= 3).OrderBy(item => item.Bounds.X0))
        {
            // Parts above each other are one letter, such as the dot of an i.
            if (groups.Count > 0 && part.Bounds.X0 < groups[^1].X1 - 1)
            {
                InkGroup last = groups[^1];
                last.Labels.Add(part.Label);
                groups[^1] = last with { X1 = Math.Max(last.X1, part.Bounds.X1), Area = last.Area + part.Area };
            }
            else
            {
                groups.Add(new InkGroup(part.Bounds.X0, part.Bounds.X1, [part.Label], part.Area));
            }
        }
        return groups;
    }

    private static void DropSpecks(List<InkGroup> groups, int wanted)
    {
        if (groups.Count <= wanted)
            return;
        double usual = Statistics.Median(groups.Select(group => (double)group.Area));
        foreach (InkGroup speck in groups.Where(group => group.Area < 0.15 * usual).OrderBy(group => group.Area)
                     .Take(groups.Count - wanted).ToArray())
        {
            groups.Remove(speck);
        }
    }
}
