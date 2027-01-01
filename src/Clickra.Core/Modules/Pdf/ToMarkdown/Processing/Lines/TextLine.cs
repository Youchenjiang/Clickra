using System.Text;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;

/// <summary>Letters that stand next to each other on one baseline, from left to right, with their raised and lowered ones.</summary>
internal sealed class TextLine
{
    /// <summary>Number of a line that runs across several columns.</summary>
    public const int AllColumns = -1;

    private const double MostOfIt = 0.7;

    public TextLine(List<Glyph> glyphs)
    {
        glyphs.Sort((first, second) => first.Left.CompareTo(second.Left));
        Glyphs = glyphs;
        List<Glyph> main = glyphs.FindAll(glyph => glyph.Script == ScriptPosition.None && !glyph.IsLargeSign);
        if (main.Count == 0) main = glyphs;
        Size = FindMainSize(main);
        Baseline = Median(main.Select(glyph => glyph.Baseline));
        Bounds = Box.Around(main.Select(glyph => glyph.Bounds)) with
        {
            Left = glyphs.Min(glyph => glyph.Left),
            Right = glyphs.Max(glyph => glyph.Right)
        };
        Text = WordSpacing.Join(glyphs);
        IsBold = Share(main, glyph => glyph.IsBold) > MostOfIt;
        IsItalic = Share(main, glyph => glyph.IsItalic) > MostOfIt;
        IsFixed = Share(main, glyph => glyph.IsFixed) > MostOfIt;
        FormulaShare = Share(glyphs, glyph => glyph.IsFormula || glyph.Script != ScriptPosition.None);
    }

    public List<Glyph> Glyphs { get; }

    /// <summary>The height is that of the font, not of the letters in it, so lines of one size are equally high.</summary>
    public Box Bounds { get; }

    public double Baseline { get; }

    /// <summary>Size of most of its letters.</summary>
    public double Size { get; }

    public string Text { get; }
    public bool IsBold { get; }
    public bool IsItalic { get; }
    public bool IsFixed { get; }

    /// <summary>How much of it is a formula, from 0 to 1.</summary>
    public double FormulaShare { get; }

    /// <summary>The column of the page it belongs to, counted from 0.</summary>
    public int Column { get; set; }

    /// <summary>Drawn lines that are part of its formulas, such as the one over a root.</summary>
    public List<Rule> Rules { get; set; } = [];

    public override string ToString() => $"[{Bounds.Left:F0},{Bounds.Top:F0},{Bounds.Right:F0},{Bounds.Bottom:F0} {Size:F1} c{Column}] {Text}";

    private static double FindMainSize(List<Glyph> glyphs)
    {
        var counts = new Dictionary<int, int>();
        foreach (Glyph glyph in glyphs)
        {
            int size = (int)Math.Round(glyph.Size * 10);
            counts[size] = counts.GetValueOrDefault(size) + glyph.Text.Length;
        }
        int best = 0, most = 0;
        foreach ((int size, int count) in counts)
        {
            if (count > most || count == most && size > best) (best, most) = (size, count);
        }
        return best / 10.0;
    }

    private static double Share(List<Glyph> glyphs, Predicate<Glyph> matches) => (double)glyphs.Count(glyph => matches(glyph)) / glyphs.Count;

    internal static double Median(IEnumerable<double> values)
    {
        List<double> sorted = values.ToList();
        sorted.Sort();
        return sorted[sorted.Count / 2];
    }
}

/// <summary>Finds the spaces between words from the gaps between letters. Many PDFs have no letters for them.</summary>
internal static class WordSpacing
{
    /// <summary>Smallest gap between two words, for a font of size 1.</summary>
    private const double SmallestGap = 0.16;

    public static bool HasSpace(Glyph before, Glyph after)
    {
        double gap = after.Left - before.Right;
        double size = Math.Max(before.Size, after.Size);
        if (IsWide(before) && IsWide(after)) return gap > size;
        if (after.FollowsSpace && gap > 0.05 * size) return true;
        return gap > SmallestGap * size;
    }

    public static string Join(IReadOnlyList<Glyph> glyphs)
    {
        var text = new StringBuilder();
        for (int i = 0; i < glyphs.Count; i++)
        {
            if (i > 0 && HasSpace(glyphs[i - 1], glyphs[i])) text.Append(' ');
            text.Append(glyphs[i].Text);
        }
        return text.ToString();
    }

    /// <summary>Chinese, Japanese and Korean signs follow each other without spaces. Korean words do have spaces between them.</summary>
    public static bool IsWide(Glyph glyph) => IsWide(glyph.Text[0]);

    public static bool IsWide(char letter) =>
        letter is >= '\u2E80' and <= '\uA4CF' or >= '\uF900' and <= '\uFAFF' or >= '\uFE30' and <= '\uFE4F' or >= '\uFF00' and <= '\uFFEF'
        || char.IsHighSurrogate(letter) && letter is >= '\uD840' and <= '\uD888';
}
