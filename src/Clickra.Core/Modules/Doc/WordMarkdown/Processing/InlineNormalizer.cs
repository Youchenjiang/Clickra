using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>
/// Prepares the pieces of a paragraph for Markdown. In Word a bold stretch can begin or end with a space, or between
/// any two letters; the signs of Markdown only count next to certain others.
/// </summary>
internal static class InlineNormalizer
{
    private const string Brackets = "（）()「」『』【】《》〈〉[]“”‘’\"\"''";

    private static readonly MarkdownTextFormats[] Formats =
    [
        MarkdownTextFormats.Bold, MarkdownTextFormats.Italic, MarkdownTextFormats.Strikethrough, MarkdownTextFormats.Underline,
        MarkdownTextFormats.Highlight, MarkdownTextFormats.Superscript, MarkdownTextFormats.Subscript
    ];

    private const MarkdownTextFormats WithSigns = MarkdownTextFormats.Bold | MarkdownTextFormats.Italic | MarkdownTextFormats.Strikethrough;

    /// <summary>One letter, or anything else that stands in a line.</summary>
    private sealed class Unit(string text, MarkdownInlinePiece piece)
    {
        public string Text { get; } = text;
        public MarkdownInlinePiece Piece { get; } = piece;
        public MarkdownTextFormats Format { get; set; } = piece.Format;
        public MarkdownLink? Link { get; set; } = piece.Link;
        public bool IsText => Piece is MarkdownTextPiece;
        public bool IsBreak => Piece is MarkdownBreakPiece;
        public bool IsSpace => IsText && string.IsNullOrWhiteSpace(Text);
        public bool IsPunctuation => IsText && (char.IsPunctuation(Text, 0) || char.IsSymbol(Text, 0));
    }

    public static List<MarkdownInlinePiece> Normalize(IEnumerable<MarkdownInlinePiece> pieces)
    {
        List<Unit> units = pieces.SelectMany(Split).ToList();
        TrimLines(units);
        SeparateFormulas(units);
        foreach (MarkdownTextFormats format in Formats) TrimFormat(units, format);
        TrimLinks(units);
        return Join(units);
    }

    private static IEnumerable<Unit> Split(MarkdownInlinePiece piece)
    {
        if (piece is not MarkdownTextPiece text)
        {
            yield return new Unit("", piece);
            yield break;
        }
        for (int i = 0; i < text.Text.Length; i++)
        {
            int length = char.IsSurrogatePair(text.Text, i) ? 2 : 1;
            string letter = text.Text.Substring(i, length);
            yield return new Unit(letter == "\t" ? " " : letter, piece);
            i += length - 1;
        }
    }

    private static List<MarkdownInlinePiece> Join(List<Unit> units)
    {
        var pieces = new List<MarkdownInlinePiece>();
        foreach (Unit unit in units)
        {
            if (!unit.IsText)
                pieces.Add(unit.Piece with { Format = unit.Format, Link = unit.Link });
            else if (pieces is [.., MarkdownTextPiece last] && last.Format == unit.Format && last.Link == unit.Link)
                pieces[^1] = last with { Text = last.Text + unit.Text };
            else
                pieces.Add(new MarkdownTextPiece(unit.Text, unit.Format, unit.Link));
        }
        return pieces;
    }

    /// <summary>Leaves out spaces at both ends of every line, such as the two wide ones that indent Chinese text.</summary>
    private static void TrimLines(List<Unit> units)
    {
        for (int i = units.Count - 1; i >= 0; i--)
        {
            bool endsLine = i == units.Count - 1 || units[i + 1].IsBreak;
            if (units[i].IsSpace && endsLine) units.RemoveAt(i);
        }
        for (int i = 0; i < units.Count;)
        {
            bool startsLine = i == 0 || units[i - 1].IsBreak;
            if (units[i].IsSpace && startsLine) units.RemoveAt(i);
            else i++;
        }
        while (units is [.., { IsBreak: true }]) units.RemoveAt(units.Count - 1);
        while (units is [{ IsBreak: true }, ..]) units.RemoveAt(0);
    }

    /// <summary>The signs around a formula do not count right next to a letter, which is usual in Chinese text.</summary>
    private static void SeparateFormulas(List<Unit> units)
    {
        for (int i = units.Count - 1; i > 0; i--)
        {
            bool touches = (units[i].Piece is MarkdownMathPiece && IsLetter(units[i - 1])) || (units[i - 1].Piece is MarkdownMathPiece && IsLetter(units[i]));
            if (touches) units.Insert(i, new Unit(" ", new MarkdownTextPiece(" ")));
        }
    }

    private static bool IsLetter(Unit unit) => unit is { IsText: true, IsSpace: false, IsPunctuation: false };

    private static void TrimFormat(List<Unit> units, MarkdownTextFormats format)
    {
        foreach ((int start, int end) in FindRuns(units, unit => unit.Format.HasFlag(format)))
        {
            (int first, int last) = SkipSpaces(units, start, end);
            if ((format & WithSigns) != 0) (first, last) = SkipPunctuation(units, first, last);
            for (int i = start; i < end; i++)
            {
                if (i < first || i >= last) units[i].Format &= ~format;
            }
        }
    }

    private static void TrimLinks(List<Unit> units)
    {
        foreach ((int start, int end) in FindRuns(units, unit => unit.Link is not null))
        {
            (int first, int last) = SkipSpaces(units, start, end);
            for (int i = start; i < end; i++)
            {
                if (i < first || i >= last) units[i].Link = null;
            }
        }
    }

    private static List<(int Start, int End)> FindRuns(List<Unit> units, Predicate<Unit> matches)
    {
        var runs = new List<(int, int)>();
        for (int start = 0; start < units.Count; start++)
        {
            if (!matches(units[start])) continue;
            int end = start;
            while (end < units.Count && matches(units[end])) end++;
            runs.Add((start, end));
            start = end;
        }
        return runs;
    }

    private static (int First, int Last) SkipSpaces(List<Unit> units, int first, int last)
    {
        while (first < last && (units[first].IsSpace || units[first].IsBreak)) first++;
        while (last > first && (units[last - 1].IsSpace || units[last - 1].IsBreak)) last--;
        return (first, last);
    }

    /// <summary>
    /// "**Note:**text" is not bold: a sign after punctuation and before a letter does not close. The punctuation then
    /// stands outside the signs, with the bracket that belongs to it.
    /// </summary>
    private static (int First, int Last) SkipPunctuation(List<Unit> units, int first, int last)
    {
        while (first < last && units[last - 1].IsPunctuation && last < units.Count && IsLetter(units[last]))
        {
            if (IsPair(units[first], units[last - 1])) first++;
            last--;
        }
        while (first < last && units[first].IsPunctuation && first > 0 && IsLetter(units[first - 1]))
        {
            if (IsPair(units[first], units[last - 1])) last--;
            first++;
        }
        return (first, Math.Max(first, last));
    }

    private static bool IsPair(Unit open, Unit close)
    {
        for (int i = 0; i < Brackets.Length; i += 2)
        {
            if (open.Text == Brackets[i].ToString() && close.Text == Brackets[i + 1].ToString()) return true;
        }
        return false;
    }
}
