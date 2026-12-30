using System.Text;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

/// <summary>
/// One character inside a line. Positions are measured along the line (<paramref name="Start"/>,
/// <paramref name="End"/>) and across it (<paramref name="Baseline"/>), so rotated text works like any other.
/// </summary>
internal readonly record struct TextCharacter(
    string Text, double Start, double End, double Baseline, double Size, FontFace Font, InkColor Color)
{
    public bool IsSpace => Text is " " or "\u00A0";
}

/// <summary>Characters that share one baseline.</summary>
internal sealed class TextLine(PointD direction, int sequence)
{
    public List<TextCharacter> Characters { get; } = [];

    public PointD Direction { get; } = direction;
    public int Sequence { get; } = sequence;

    /// <summary>Extra room after every character, as in widely spaced titles; 0 for normal text.</summary>
    public double Tracking { get; private set; }

    public double Start => Characters.Min(character => character.Start);
    public double End => Characters.Max(character => character.End);
    public double Middle => (Start + End) / 2;
    public double Baseline => Characters[0].Baseline;
    public double Size => Characters.Max(character => character.Size);

    public string Text
    {
        get
        {
            var text = new StringBuilder();
            foreach (TextCharacter character in Characters)
                text.Append(character.Text);
            return text.ToString();
        }
    }

    /// <summary>
    /// Adds the spaces that the PDF only shows as gaps. In a line that is spaced out as a whole, the common gap is
    /// kept as <see cref="Tracking"/> instead.
    /// </summary>
    public void AddMissingSpaces(double spaceGap)
    {
        double[] gaps = Characters.Zip(Characters.Skip(1))
            .Where(pair => !pair.First.IsSpace && !pair.Second.IsSpace)
            .Select(pair => pair.Second.Start - pair.First.End)
            .Order()
            .ToArray();
        double common = gaps.Length >= 3 ? gaps[gaps.Length / 2] : 0;
        if (Math.Abs(common) > 0.03 * Size)
            Tracking = common;
        for (int i = Characters.Count - 1; i > 0; i--)
        {
            TextCharacter last = Characters[i - 1], next = Characters[i];
            if (!last.IsSpace && !next.IsSpace && next.Start - last.End - Math.Max(Tracking, 0) > spaceGap * next.Size)
                Characters.Insert(i, last with { Text = " ", Start = last.End, End = next.Start });
        }
    }

    public void TrimSpaces()
    {
        Characters.RemoveRange(0, Characters.TakeWhile(character => character.IsSpace).Count());
        int kept = Characters.FindLastIndex(character => !character.IsSpace) + 1;
        Characters.RemoveRange(kept, Characters.Count - kept);
    }
}

internal enum TextAlignment
{
    Left,
    Center,
    Right,
}

/// <summary>Lines that belong to one text box.</summary>
internal sealed class TextBlock(TextLine first)
{
    public List<TextLine> Lines { get; } = [first];
    public TextAlignment Alignment { get; set; } = TextAlignment.Left;
    public int Sequence => Lines.Min(line => line.Sequence);
}
