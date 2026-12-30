using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>
/// Headings of a document that uses no heading styles. Many people only make them larger, so short lines larger than
/// the body text are headings, and the largest size is the first level.
/// </summary>
internal sealed class WordVisualHeadings
{
    private const int MaxLength = 100;
    private const int MaxLevel = 6;
    private const string SentenceEnds = "。，；：,;:";

    private readonly Dictionary<XElement, int> _levels = [];

    private WordVisualHeadings()
    {
    }

    public static WordVisualHeadings Find(XElement? body, WordStyles styles)
    {
        var headings = new WordVisualHeadings();
        List<XElement> paragraphs = body.Children("p").ToList();
        if (paragraphs.Exists(paragraph => styles.HeadingLevel(paragraph.Child("pPr")) > 0)) return headings;

        var sizes = paragraphs.ConvertAll(paragraph => ReadSizes(paragraph, styles));
        int bodySize = FindCommonSize(sizes);
        var steps = new SortedSet<int>();
        for (int i = 0; i < paragraphs.Count; i++)
        {
            int size = sizes[i].Count == 1 ? sizes[i].Keys.First() : 0;
            if (size <= bodySize || !IsTitle(paragraphs[i])) continue;
            headings._levels[paragraphs[i]] = size;
            steps.Add(size);
        }
        // Until here the size stands for the level: the largest is level 1.
        foreach (XElement paragraph in headings._levels.Keys.ToList())
            headings._levels[paragraph] = Math.Min(steps.GetViewBetween(headings._levels[paragraph], int.MaxValue).Count, MaxLevel);
        return headings;
    }

    /// <summary>The font size of most of the text.</summary>
    private static int FindCommonSize(List<Dictionary<int, int>> sizes)
    {
        var letters = new Dictionary<int, int>();
        int common = 0;
        foreach (Dictionary<int, int> paragraph in sizes)
        {
            foreach ((int size, int count) in paragraph)
            {
                letters[size] = letters.GetValueOrDefault(size) + count;
                if (letters[size] > letters.GetValueOrDefault(common)) common = size;
            }
        }
        return common;
    }

    /// <summary>Level of a paragraph from 1, or 0 when it is no heading.</summary>
    public int LevelOf(XElement paragraph) => _levels.GetValueOrDefault(paragraph);

    /// <summary>Counts the letters of each font size in a paragraph, in half points.</summary>
    private static Dictionary<int, int> ReadSizes(XElement paragraph, WordStyles styles)
    {
        var sizes = new Dictionary<int, int>();
        foreach (XElement run in paragraph.Inside("r"))
        {
            int length = run.Children("t").Sum(text => text.Value.Trim().Length);
            if (length == 0) continue;
            int size = styles.FontSizeOf(paragraph.Child("pPr"), run.Child("rPr"));
            sizes[size] = sizes.GetValueOrDefault(size) + length;
        }
        return sizes;
    }

    private static bool IsTitle(XElement paragraph)
    {
        string text = string.Concat(paragraph.Inside("t").Select(part => part.Value)).Trim();
        return text.Length is > 0 and <= MaxLength && !SentenceEnds.Contains(text[^1], StringComparison.Ordinal);
    }
}
