using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Finds formulas on lines of their own. Parts of one formula, such as both sides of a fraction, are several lines here.</summary>
internal sealed class FormulaFinder(PageObjects page, Columns columns)
{
    private const double LeastFormula = 0.25;
    private const double MostWords = 0.5;
    private const double FewestWords = 0.1;
    private const double Indent = 1;
    private const double PartGap = 0.45;

    private static readonly Regex Number = new(@"^\([A-Z]?\.?\d+(?:[.\-]\d+)*[a-z]?\)$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Word = new(@"[\p{L}]{3,}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Relation = new(@"[=≤≥<>∈→≈∼∝≜≡⊆⊂←≠∑∫∏]", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex ListStart = new(@"^(?:[•▪–◦‣]|\d+[.)]\s|\([a-z\d]\)\s)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Takes the lines of formulas out of the list and returns what they became.</summary>
    public List<PageBlock> Take(List<TextLine> lines)
    {
        var blocks = new List<PageBlock>();
        for (int column = TextLine.AllColumns; column < columns.Count; column++)
        {
            int current = column;
            List<TextLine> own = lines.FindAll(line => line.Column == current);
            if (own.Count == 0) continue;
            double left = FindLeftEdge(own);
            while (own.Find(line => IsStart(line, own, left)) is { } start)
            {
                List<TextLine> parts = AddParts(start, own, left);
                own.RemoveAll(parts.Contains);
                lines.RemoveAll(parts.Contains);
                AddBlocks(parts, current, blocks);
            }
        }
        return blocks;
    }

    private void AddBlocks(List<TextLine> parts, int column, List<PageBlock> blocks)
    {
        List<Glyph> glyphs = parts.SelectMany(line => line.Glyphs).ToList();
        Box area = Box.Around(glyphs.Select(glyph => glyph.Bounds.Join(glyph.Ink)));
        List<Rule> rules = page.Rules.FindAll(rule => rule.IsHorizontal && area.Grow(2, 2).Holds(rule.Box));
        List<string>? formulas = FormulaReader.Read(glyphs, rules);
        if (formulas is null)
        {
            blocks.Add(new PictureBlock(PictureKind.Formula, area.Grow(4, 3).Limit(page.Area), page.Area, null, 0, false, area, column));
            return;
        }
        double step = area.Height / formulas.Count;
        for (int i = 0; i < formulas.Count; i++)
            blocks.Add(new FormulaBlock(formulas[i], area with { Top = area.Top + i * step, Bottom = area.Top + (i + 1) * step }, column));
    }

    private static double FindLeftEdge(List<TextLine> lines) =>
        lines.GroupBy(line => (int)Math.Round(line.Bounds.Left)).MaxBy(group => group.Count())!.Key;

    private static bool IsStart(TextLine line, List<TextLine> own, double left)
    {
        if (Number.IsMatch(line.Text) && line.Bounds.Left > left + 5 * line.Size)
            return own.Exists(other => !ReferenceEquals(other, line) && IsBeside(other, line) && !IsProse(other));
        bool isApart = line.Bounds.Left > left + Indent * line.Size || line.Glyphs.Exists(glyph => glyph.IsLargeSign) && CountWords(line) < FewestWords;
        return isApart && line.Glyphs.Count > 2 && !ListStart.IsMatch(line.Text) && !IsProse(line) && Relation.IsMatch(line.Text) && CountWords(line) < MostWords
            && (line.FormulaShare >= LeastFormula || line.IsItalic || CountWords(line) < FewestWords / 2 || own.Exists(other => IsBeside(other, line) && Number.IsMatch(other.Text)));
    }

    private static bool IsBeside(TextLine first, TextLine second) =>
        first.Bounds.SharedHeight(second.Bounds) > 0.3 * Math.Min(first.Size, second.Size);

    private static bool IsProse(TextLine line) => CountWords(line) >= MostWords && line.Text.Length > 12;

    /// <summary>How much of it is words of text, from 0 to 1.</summary>
    private static double CountWords(TextLine line)
    {
        string text = string.Concat(line.Glyphs.Select((glyph, index) =>
        {
            if (glyph.IsFormula || glyph.Script != ScriptPosition.None) return "·";
            return index > 0 && WordSpacing.HasSpace(line.Glyphs[index - 1], glyph) ? " " + glyph.Text : glyph.Text;
        }));
        int letters = Word.Matches(text).Where(match => !LatexSigns.IsFunction(match.Value)).Sum(match => match.Length);
        int wide = text.Count(WordSpacing.IsWide);
        return (double)(letters + wide) / text.Length;
    }

    private static List<TextLine> AddParts(TextLine start, List<TextLine> own, double left)
    {
        var parts = new List<TextLine> { start };
        Box box = start.Bounds.Join(Box.Around(start.Glyphs.Select(glyph => glyph.Ink)));
        for (bool grows = true; grows;)
        {
            grows = false;
            foreach (TextLine line in own)
            {
                if (parts.Contains(line) || !BelongsTo(line, box, start.Size, left)) continue;
                parts.Add(line);
                box = box.Join(line.Bounds).Join(Box.Around(line.Glyphs.Select(glyph => glyph.Ink)));
                grows = true;
            }
        }
        return parts;
    }

    private static bool BelongsTo(TextLine line, Box box, double size, double left)
    {
        double gap = -line.Bounds.SharedHeight(box);
        if (gap > PartGap * Math.Max(line.Size, size) || ListStart.IsMatch(line.Text)) return false;
        if (gap < -0.5 * line.Size) return !IsProse(line) || line.Bounds.Left > left + 2 * line.Size;
        bool isApart = line.Bounds.Left > left + Indent * line.Size;
        return isApart && !IsProse(line) && (line.FormulaShare > 0 || line.Text.Length < 8 || Relation.IsMatch(line.Text));
    }
}
