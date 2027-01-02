using System.Text;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>
/// Puts accents that are drawn on their own back to their letters. TeX draws "é" as an "e" and an accent; in a formula
/// the accent stays a sign of its own, but on the line of its letter.
/// </summary>
internal static class AccentJoiner
{
    private const double HighestAccent = 0.7;
    private const int Reach = 3;

    /// <summary>Accents and the same ones in the form that joins with the letter before it.</summary>
    private static readonly Dictionary<string, char> Joining = new(StringComparer.Ordinal)
    {
        ["´"] = '\u0301', ["`"] = '\u0300', ["ˆ"] = '\u0302', ["^"] = '\u0302', ["˜"] = '\u0303', ["¯"] = '\u0304', ["˘"] = '\u0306', ["˙"] = '\u0307',
        ["¨"] = '\u0308', ["˚"] = '\u030A', ["˝"] = '\u030B', ["ˇ"] = '\u030C', ["¸"] = '\u0327', ["˛"] = '\u0328', ["⃗"] = '\u20D7',
        ["\u0300"] = '\u0300', ["\u0301"] = '\u0301', ["\u0302"] = '\u0302', ["\u0303"] = '\u0303', ["\u0304"] = '\u0304', ["\u0306"] = '\u0306',
        ["\u0307"] = '\u0307', ["\u0308"] = '\u0308', ["\u030A"] = '\u030A', ["\u030C"] = '\u030C', ["\u0327"] = '\u0327'
    };

    public static List<Glyph> Join(List<Glyph> glyphs)
    {
        if (!glyphs.Exists(glyph => Joining.ContainsKey(glyph.Text))) return glyphs;
        var result = new List<Glyph>(glyphs);
        int next = 0;
        while (next < result.Count)
        {
            int place = next++;
            Glyph accent = result[place];
            if (!Joining.TryGetValue(accent.Text, out char joining)) continue;
            int index = FindLetter(result, place);
            if (index < 0) continue;
            Glyph letter = result[index];
            string joined = (letter.Text + joining).Normalize(NormalizationForm.FormC);
            bool isText = !letter.IsFormula && !accent.IsFormula && joined.Length == 1;
            if (!isText)
            {
                result[place] = accent with { Baseline = letter.Baseline, Size = letter.Size, Styles = accent.Styles | GlyphStyles.Formula };
                continue;
            }
            bool followsSpace = letter.FollowsSpace || accent.FollowsSpace && place < index;
            result[index] = letter with { Text = joined, FollowsSpace = followsSpace };
            result.RemoveAt(place);
            next = place;
        }
        return result;
    }

    private static int FindLetter(List<Glyph> glyphs, int index)
    {
        Glyph accent = glyphs[index];
        int best = -1;
        double nearest = double.MaxValue;
        for (int i = Math.Max(0, index - Reach); i < Math.Min(glyphs.Count, index + Reach + 1); i++)
        {
            Glyph other = glyphs[i];
            double raised = other.Baseline - accent.Baseline, distance = Math.Abs(other.Ink.CenterX - accent.Ink.CenterX);
            double inset = Math.Min(1, 0.15 * other.Ink.Width);
            bool isOver = accent.Ink.CenterX > other.Ink.Left + inset && accent.Ink.CenterX < other.Ink.Right - inset + (other.IsItalic ? 2 : 0);
            if (i == index || !char.IsLetter(other.Text[0]) || !isOver || raised < -0.1 * other.Size || raised > HighestAccent * other.Size || distance >= nearest) continue;
            (best, nearest) = (i, distance);
        }
        return best;
    }
}
