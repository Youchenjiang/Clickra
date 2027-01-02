using System.Text;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Writes the lines of program code and of algorithms with the spaces in front of them.</summary>
internal static class CodeReader
{
    private const double SameLevel = 3;
    private const int SpacesPerLevel = 4;

    private static readonly Regex LineNumber = new(@"^(?<number>\d{1,3}[:.]?)\s*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex NumberOnly = new(@"^\d{1,4}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private sealed record CodeLine(string Number, double Left, string Text);

    /// <summary>Program code: each letter is equally wide, so the place of a letter gives the number of spaces.</summary>
    public static string ReadCode(List<TextLine> lines)
    {
        List<List<TextLine>> rows = TableFinder.GroupRows(lines);
        RemoveLineNumbers(rows);
        List<Glyph> letters = rows.SelectMany(row => row).SelectMany(line => line.Glyphs).ToList();
        if (letters.Count == 0) return "";
        double width = TextLine.Median(letters.Where(letter => letter.IsFixed).DefaultIfEmpty(letters[0]).Select(letter => letter.Right - letter.Left));
        double left = rows.Where(row => row.Count > 0).Min(row => row[0].Bounds.Left);
        double step = TextLine.Median(rows.Zip(rows.Skip(1), (above, below) => below[0].Baseline - above[0].Baseline).DefaultIfEmpty(0));
        var text = new StringBuilder();
        double last = rows[0][0].Baseline;
        foreach (List<TextLine> row in rows)
        {
            for (int i = 1; step > 0 && i < Math.Min(3, Math.Round((row[0].Baseline - last) / step)); i++) text.Append('\n');
            last = row[0].Baseline;
            text.Append(WriteRow(row, left, width)).Append('\n');
        }
        return text.ToString().TrimEnd('\n');
    }

    /// <summary>One line of code, with a letter in each place of a grid.</summary>
    private static string WriteRow(List<TextLine> row, double left, double width)
    {
        var line = new StringBuilder();
        int end = 0;
        foreach (Glyph letter in row.SelectMany(part => part.Glyphs).OrderBy(letter => letter.Left))
        {
            int place = (int)Math.Round((letter.Left - left) / width);
            if (place > end)
            {
                // Letters of a second font, such as Chinese comments, may not fit the grid.
                line.Append(' ', line.Length > 0 && !letter.IsFixed ? 1 : place - end);
                end = place;
            }
            line.Append(letter.Text);
            end += WordSpacing.IsWide(letter) ? 2 : letter.Text.Length;
        }
        return line.ToString().TrimEnd();
    }

    /// <summary>Numbers beside the code are not part of it. They are smaller, in another font or in a column of their own.</summary>
    private static void RemoveLineNumbers(List<List<TextLine>> rows)
    {
        int numbered = rows.Count(row => NumberOnly.IsMatch(FirstWord(row)));
        if (rows.Count < 2 || numbered < 0.8 * rows.Count) return;
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            string number = FirstWord(rows[i]);
            if (!NumberOnly.IsMatch(number)) continue;
            List<Glyph> rest = rows[i].SelectMany(line => line.Glyphs).Skip(number.Length).ToList();
            if (rest.Count == 0) rows.RemoveAt(i);
            else rows[i] = [new TextLine(rest)];
        }
    }

    private static string FirstWord(List<TextLine> row)
    {
        List<Glyph> glyphs = row[0].Glyphs;
        int count = 1;
        while (count < glyphs.Count && !WordSpacing.HasSpace(glyphs[count - 1], glyphs[count]) && glyphs[count].IsFixed == glyphs[count - 1].IsFixed
            && Math.Abs(glyphs[count].Size - glyphs[count - 1].Size) < 0.5) count++;
        return string.Concat(glyphs.Take(count).Select(glyph => glyph.Text));
    }

    /// <summary>An algorithm is set in ordinary letters, so the spaces come from comparing where its lines begin.</summary>
    public static string ReadAlgorithm(List<TextLine> lines, List<Rule> rules)
    {
        List<CodeLine> rows = [.. TableFinder.GroupRows(lines).Select(row => ReadLine(row, rules))];
        if (rows.Count == 0) return "";
        List<double> levels = FindLevels(rows);
        int widest = rows.Max(row => row.Number.Length);
        var text = new StringBuilder();
        foreach (CodeLine row in rows)
        {
            if (widest > 0 && row.Number.Length > 0) text.Append(row.Number.PadLeft(widest)).Append(' ');
            else if (widest > 0 && row.Left > levels[0] + SameLevel) text.Append(' ', widest + 1);
            int level = row.Number.Length == 0 && widest > 0 && row.Left <= levels[0] + SameLevel ? 0 : FindLevel(row.Left, levels);
            text.Append(' ', SpacesPerLevel * level).Append(row.Text).Append('\n');
        }
        return text.ToString().TrimEnd('\n');
    }

    private static CodeLine ReadLine(List<TextLine> row, List<Rule> rules)
    {
        List<Glyph> glyphs = row.SelectMany(line => line.Glyphs).OrderBy(glyph => glyph.Left).ToList();
        string text = PlainFormula.Write(glyphs, rules);
        Match number = LineNumber.Match(text);
        if (!number.Success || number.Length == text.Length) return new CodeLine("", glyphs[0].Left, text);
        int letters = number.Groups["number"].Length;
        bool isNumber = letters < glyphs.Count && (number.Groups["number"].Value[^1] is ':' or '.' || WordSpacing.HasSpace(glyphs[letters - 1], glyphs[letters]));
        return isNumber ? new CodeLine(number.Groups["number"].Value, glyphs[letters].Left, text[number.Length..]) : new CodeLine("", glyphs[0].Left, text);
    }

    private static List<double> FindLevels(List<CodeLine> rows)
    {
        bool isNumbered = rows.Exists(row => row.Number.Length > 0);
        var levels = new List<double>();
        foreach (double left in rows.Where(row => !isNumbered || row.Number.Length > 0).Select(row => row.Left).OrderBy(left => left))
        {
            if (levels.Count == 0 || left - levels[^1] > SameLevel) levels.Add(left);
        }
        return levels;
    }

    private static int FindLevel(double left, List<double> levels)
    {
        int level = levels.FindLastIndex(other => other <= left + SameLevel);
        return Math.Max(level, 0);
    }
}
