using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>Writes lines of text as the pieces of one paragraph: formats, formulas and marks of footnotes.</summary>
internal sealed class InlineText(Hyphenation hyphenation)
{
    private const double MostlyBold = 0.8;
    private const string Joiners = "=+−-–<>≤≥≠≈∼×·/|∈∉⊂⊆∪∩∧∨→←⇒±∗*:′'";
    private const string Brackets = "()[]{}⟨⟩|";
    private const string ClosingPunctuation = ".,;:!?";

    /// <summary>A letter and whether a space stands in front of it.</summary>
    private sealed class Token(Glyph glyph, bool hasSpace)
    {
        public Glyph Glyph => glyph;
        public bool HasSpace { get; set; } = hasSpace;
        public bool IsFormula { get; set; }
        public bool StartsLine { get; init; }
        public int? Note { get; set; }
    }

    /// <summary>Finds the footnote that a raised sign leads to; null when there is none.</summary>
    public delegate int? NoteFinder(string mark);

    public List<MarkdownInlinePiece> Write(IReadOnlyList<TextLine> lines, NoteFinder? findNote = null, bool keepsLines = false, bool isHeading = false)
    {
        List<Token> tokens = CreateTokens(lines, keepsLines);
        if (tokens.Count == 0) return [];
        List<Rule> rules = lines.SelectMany(line => line.Rules).ToList();
        if (findNote is not null) MarkNotes(tokens, findNote);
        MarkFormulas(tokens);

        MarkdownTextFormats usual = FindUsualFormat(tokens, isHeading);
        var pieces = new List<MarkdownInlinePiece>();
        int i = 0;
        while (i < tokens.Count)
        {
            int end = i + 1;
            if (WriteSpace(tokens, i, keepsLines, usual) is { } space) pieces.Add(space);
            if (tokens[i].Note is { } note)
            {
                pieces.Add(new MarkdownNotePiece(note));
                while (end < tokens.Count && tokens[end].Note == note) end++;
            }
            else if (tokens[i].IsFormula)
            {
                end = FindFormulaEnd(tokens, i, keepsLines);
                pieces.AddRange(WriteFormula(tokens.GetRange(i, end - i), rules, usual));
            }
            else
            {
                pieces.Add(WriteLetter(tokens, i, usual));
            }
            i = end;
        }
        return pieces;
    }

    private static int FindFormulaEnd(List<Token> tokens, int start, bool keepsLines)
    {
        int end = start + 1;
        while (end < tokens.Count && tokens[end].IsFormula && tokens[end].Note is null && !(keepsLines && tokens[end].StartsLine)) end++;
        return end;
    }

    /// <summary>The space or the line break in front of a letter, or null.</summary>
    private static MarkdownInlinePiece? WriteSpace(List<Token> tokens, int index, bool keepsLines, MarkdownTextFormats usual)
    {
        Token token = tokens[index];
        string before = index > 0 ? tokens[index - 1].Glyph.Text : "";
        bool isCut = before is "," or "-" or "‐" or "&" or "、";
        if (keepsLines && token.StartsLine && index > 0 && !isCut) return new MarkdownBreakPiece(true);
        bool hasSpace = token.HasSpace || token.StartsLine && before is "," or "&";
        return hasSpace ? new MarkdownTextPiece(" ", SpaceFormat(tokens, index, usual)) : null;
    }

    private static MarkdownTextPiece WriteLetter(List<Token> tokens, int index, MarkdownTextFormats usual)
    {
        Glyph glyph = tokens[index].Glyph;
        bool isDegree = glyph.Text is "◦" or "∘" && glyph.Script == ScriptPosition.Raised;
        return isDegree
            ? new MarkdownTextPiece("°", ReadFormat(tokens[index - 1].Glyph) & ~usual & ~MarkdownTextFormats.Superscript)
            : new MarkdownTextPiece(glyph.Text, ReadFormat(glyph) & ~usual);
    }

    private List<Token> CreateTokens(IReadOnlyList<TextLine> lines, bool keepsLines)
    {
        var tokens = new List<Token>();
        foreach (TextLine line in lines)
        {
            for (int i = 0; i < line.Glyphs.Count; i++)
            {
                Glyph glyph = line.Glyphs[i];
                if (i > 0) tokens.Add(new Token(glyph, WordSpacing.HasSpace(line.Glyphs[i - 1], glyph)));
                else tokens.Add(new Token(glyph, !keepsLines && tokens.Count > 0 && JoinLines(tokens, line)) { StartsLine = true });
            }
        }
        JoinQuotes(tokens);
        return tokens;
    }

    /// <summary>Two single quotes in a row are how TeX writes a double one.</summary>
    private static void JoinQuotes(List<Token> tokens)
    {
        for (int i = tokens.Count - 1; i > 0; i--)
        {
            (Glyph first, Glyph second) = (tokens[i - 1].Glyph, tokens[i].Glyph);
            string? joined = (first.Text, second.Text) switch
            {
                ("`", "`") or ("‘", "‘") => "“",
                ("'", "'") or ("’", "’") => "”",
                _ => null
            };
            if (joined is null || tokens[i].HasSpace || first.IsFixed || first.IsFormula) continue;
            tokens[i - 1] = new Token(first with { Text = joined, Right = second.Right }, tokens[i - 1].HasSpace) { StartsLine = tokens[i - 1].StartsLine };
            tokens.RemoveAt(i);
        }
    }

    /// <summary>Takes away a hyphen that only splits a word and returns whether a space stands between both lines.</summary>
    private bool JoinLines(List<Token> tokens, TextLine next)
    {
        Glyph last = tokens[^1].Glyph, first = next.Glyphs[0];
        if (WordSpacing.IsWide(last) && WordSpacing.IsWide(first)) return false;
        bool isHyphen = last.Text is "-" or "‐" && tokens.Count > 1 && char.IsLetter(tokens[^2].Glyph.Text[^1]) && !tokens[^1].HasSpace && char.IsLetter(first.Text[0]);
        int start = tokens.Count - 1;
        while (start > 0 && !tokens[start].HasSpace) start--;
        string word = string.Concat(tokens.Skip(start).SkipLast(1).Select(token => token.Glyph.Text));
        bool isAddress = word.Contains("://", StringComparison.Ordinal) && last.Text is "." or "/" or "-" or "_" or "=" or "&" or "?";
        if (isAddress) return false;
        if (!isHyphen) return last.Text is not ("-" or "–" or "—" or "/") || tokens[^1].HasSpace;
        string rest = string.Concat(next.Glyphs.TakeWhile((glyph, index) => index == 0 || !WordSpacing.HasSpace(next.Glyphs[index - 1], glyph)).Select(glyph => glyph.Text));
        if (!hyphenation.KeepsHyphen(word, rest)) tokens.RemoveAt(tokens.Count - 1);
        return false;
    }

    private static void MarkNotes(List<Token> tokens, NoteFinder findNote)
    {
        for (int i = 1; i < tokens.Count; i++)
        {
            if (tokens[i].Glyph.Script != ScriptPosition.Raised || tokens[i - 1].Glyph.Script != ScriptPosition.None || tokens[i - 1].Glyph.IsFormula) continue;
            int end = i + 1;
            while (end < tokens.Count && tokens[end].Glyph.Script == ScriptPosition.Raised && !tokens[end].HasSpace) end++;
            if (findNote(string.Concat(tokens.GetRange(i, end - i).Select(token => token.Glyph.Text))) is not { } note) continue;
            for (int j = i; j < end; j++) tokens[j].Note = note;
        }
    }

    /// <summary>
    /// A formula begins with a letter of a formula font or one with an index. Numbers, brackets and signs beside it belong
    /// to it as well, but not the full stop behind it.
    /// </summary>
    private static void MarkFormulas(List<Token> tokens)
    {
        int next = 0;
        while (next < tokens.Count)
        {
            int core = next++;
            if (!IsFormulaLetter(tokens, core) || tokens[core].IsFormula) continue;
            int start = core, end = core + 1;
            while (start > 0 && IsNeutral(tokens, start - 1)) start--;
            while (end < tokens.Count && (IsFormulaLetter(tokens, end) || IsNeutral(tokens, end) || IsFunctionName(tokens, end))) end++;
            (start, end) = Trim(tokens, start, end, core);
            List<Token> span = tokens.GetRange(start, end - start);
            bool isPlainSign = !span.Exists(token => token.Glyph.Text.Any(char.IsLetter) || token.Glyph.Script != ScriptPosition.None || token.Glyph.Text == "√");
            if (!isPlainSign) span.ForEach(token => token.IsFormula = true);
            next = end;
        }
    }

    private static bool IsFormulaLetter(List<Token> tokens, int index)
    {
        Token token = tokens[index];
        if (token.Glyph.IsInFraction) return true;
        if (token.Note is not null || token.Glyph.IsFixed) return false;
        if (token.Glyph.Script != ScriptPosition.None)
        {
            int host = index - 1;
            while (host >= 0 && tokens[host].Glyph.Script != ScriptPosition.None) host--;
            return host >= 0 && (tokens[host].Glyph.IsFormula || IsVariable(tokens, host) || IsPower(tokens, index) || tokens[host].Glyph.Text is ")" or "]" && HasFormulaScript(tokens, index));
        }
        return token.Glyph.IsFormula || IsVariable(tokens, index);
    }

    /// <summary>A bracket with a raised formula, not with the mark of a footnote.</summary>
    private static bool HasFormulaScript(List<Token> tokens, int index)
    {
        int first = index, last = index;
        while (tokens[first - 1].Glyph.Script != ScriptPosition.None) first--;
        while (last + 1 < tokens.Count && tokens[last + 1].Glyph.Script != ScriptPosition.None) last++;
        return tokens.GetRange(first, last - first + 1).Exists(token => token.Glyph.IsFormula && char.IsLetter(token.Glyph.Text[0]));
    }

    /// <summary>"10" with a raised number: a number has no footnote.</summary>
    private static bool IsPower(List<Token> tokens, int index) =>
        tokens[index].Glyph.IsFormula && tokens[index].Glyph.Text is "−" && index > 0 && char.IsAsciiDigit(tokens[index - 1].Glyph.Text[^1])
        || index > 1 && tokens[index - 1].Glyph.Script == ScriptPosition.Raised && IsPower(tokens, index - 1);

    /// <summary>A single slanted letter with an index, in documents that take their letters for formulas from a text font.</summary>
    private static bool IsVariable(List<Token> tokens, int index)
    {
        Glyph glyph = tokens[index].Glyph;
        if (!glyph.IsItalic || glyph.Text.Length != 1 || !char.IsLetter(glyph.Text[0]) || WordSpacing.IsWide(glyph)) return false;
        bool isAlone = index == 0 || tokens[index].HasSpace || !char.IsLetter(tokens[index - 1].Glyph.Text[^1]);
        return isAlone && index + 1 < tokens.Count && !tokens[index + 1].HasSpace && tokens[index + 1].Glyph.Script == ScriptPosition.Lowered;
    }

    private static bool IsNeutral(List<Token> tokens, int index)
    {
        Token token = tokens[index];
        if (token.Note is not null || token.Glyph.Script != ScriptPosition.None || token.Glyph.IsFixed) return false;
        char sign = token.Glyph.Text[0];
        return char.IsAsciiDigit(sign) || Joiners.Contains(sign, StringComparison.Ordinal) || Brackets.Contains(sign, StringComparison.Ordinal)
            || ClosingPunctuation.Contains(sign, StringComparison.Ordinal) || sign == '√' || token.Glyph.IsFormula;
    }

    private static bool IsFunctionName(List<Token> tokens, int index)
    {
        int start = index, end = index + 1;
        while (start > 0 && !tokens[start].HasSpace && IsPlainLetter(tokens[start - 1])) start--;
        while (end < tokens.Count && !tokens[end].HasSpace && IsPlainLetter(tokens[end])) end++;
        return IsPlainLetter(tokens[index]) && end - start is > 1 and < 7 && LatexSigns.IsFunction(string.Concat(tokens.GetRange(start, end - start).Select(token => token.Glyph.Text)));
    }

    private static bool IsPlainLetter(Token token) => token.Glyph.Script == ScriptPosition.None && !token.Glyph.IsFormula && char.IsAsciiLetter(token.Glyph.Text[0]);

    /// <summary>A number in front belongs to the formula only when a sign joins both: "0.5 &lt; x", but not "Table 3 x".</summary>
    private static int TrimFront(List<Token> tokens, int start, int core)
    {
        for (int i = core; i > start; i--)
        {
            bool isJoined = !tokens[i].HasSpace || IsJoiner(tokens[i]) || IsJoiner(tokens[i - 1]);
            if (!isJoined) return i;
        }
        return start;
    }

    private static (int Start, int End) Trim(List<Token> tokens, int start, int end, int core)
    {
        start = TrimFront(tokens, start, core);
        int last = core;
        for (int i = core + 1; i < end; i++)
        {
            bool isJoined = !tokens[i].HasSpace || IsJoiner(tokens[i]) || IsJoiner(tokens[i - 1]) || IsFormulaLetter(tokens, i) || !IsNeutral(tokens, i)
                || tokens[i - 1].Glyph.Text is "," && char.IsAsciiDigit(tokens[i].Glyph.Text[0]) || !IsNeutral(tokens, i - 1);
            // "x, y" outside of brackets are two formulas.
            bool isSeparate = tokens[i].HasSpace && tokens[i - 1].Glyph.Text is "," or ";" && CountOpen(tokens, start, i) == 0;
            if (!isJoined || isSeparate) break;
            last = i;
        }
        end = last + 1;
        while (end - 1 > core && IsLooseEnd(tokens, start, end)) end--;
        while (start < core && (ClosingPunctuation.Contains(tokens[start].Glyph.Text, StringComparison.Ordinal) || IsUnmatched(tokens, start, end, start))) start++;
        return (start, end);
    }

    /// <summary>A full stop, half a pair of brackets, or the hyphen in "x-axis".</summary>
    private static bool IsLooseEnd(List<Token> tokens, int start, int end)
    {
        Glyph last = tokens[end - 1].Glyph;
        bool isHyphen = last.Text is "-" or "–" or ":" && last.Script == ScriptPosition.None;
        return isHyphen || ClosingPunctuation.Contains(last.Text, StringComparison.Ordinal) || IsUnmatched(tokens, start, end, end - 1);
    }

    private static int CountOpen(List<Token> tokens, int start, int end)
    {
        int open = 0;
        for (int i = start; i < end; i++)
        {
            if (tokens[i].Glyph.Text is "(" or "[" or "{" or "⟨") open++;
            else if (tokens[i].Glyph.Text is ")" or "]" or "}" or "⟩" && open > 0) open--;
        }
        return open;
    }

    private static bool IsJoiner(Token token) => Joiners.Contains(token.Glyph.Text, StringComparison.Ordinal) && token.Glyph.Text != ":";

    /// <summary>A bracket whose other half is not part of the formula stands around it: "(x is".</summary>
    private static bool IsUnmatched(List<Token> tokens, int start, int end, int index)
    {
        (string open, string close) = tokens[index].Glyph.Text switch
        {
            "(" or ")" => ("(", ")"),
            "[" or "]" => ("[", "]"),
            _ => ("", "")
        };
        if (open.Length == 0) return false;
        int depth = 0;
        int step = tokens[index].Glyph.Text == open ? 1 : -1;
        for (int i = index; i >= start && i < end; i += step)
        {
            if (tokens[i].Glyph.Text == open) depth++;
            else if (tokens[i].Glyph.Text == close) depth--;
            if (depth == 0) return false;
        }
        return true;
    }

    private static IEnumerable<MarkdownInlinePiece> WriteFormula(List<Token> tokens, List<Rule> rules, MarkdownTextFormats usual)
    {
        List<Glyph> glyphs = tokens.ConvertAll(token => token.Glyph);
        List<List<Glyph>> parts = SplitAtLineEnds(tokens);
        List<string?> formulas = parts.ConvertAll(part => FormulaReader.ReadInline(part, rules.FindAll(rule => part.Exists(glyph =>
            rule.Box.Grow(1, 2 * glyph.Size).Overlaps(glyph.Bounds) && (glyph.IsInFraction || glyph.Text == "√")))));
        if (formulas.TrueForAll(formula => formula is not null)) return [new MarkdownMathPiece(string.Join(' ', formulas))];
        return glyphs.Select((glyph, index) => new MarkdownTextPiece((index > 0 && tokens[index].HasSpace ? " " : "") + glyph.Text, ReadFormat(glyph) & ~usual));
    }

    /// <summary>A formula can go on in the next line, where its places on the page start anew.</summary>
    private static List<List<Glyph>> SplitAtLineEnds(List<Token> tokens)
    {
        var parts = new List<List<Glyph>>();
        foreach (Token token in tokens)
        {
            if (parts.Count == 0 || token.StartsLine) parts.Add([]);
            parts[^1].Add(token.Glyph);
        }
        return parts;
    }

    private static MarkdownTextFormats ReadFormat(Glyph glyph)
    {
        MarkdownTextFormats format = glyph.Script switch
        {
            ScriptPosition.Raised => MarkdownTextFormats.Superscript,
            ScriptPosition.Lowered => MarkdownTextFormats.Subscript,
            _ => MarkdownTextFormats.None
        };
        if (glyph.IsFixed) return format == MarkdownTextFormats.None ? MarkdownTextFormats.Code : format;
        if (glyph.IsBold) format |= MarkdownTextFormats.Bold;
        if (glyph.IsItalic && !glyph.IsFormula) format |= MarkdownTextFormats.Italic;
        return format;
    }

    /// <summary>When nearly all of a paragraph is bold, as in some abstracts, that is its look and not a stress.</summary>
    private static MarkdownTextFormats FindUsualFormat(List<Token> tokens, bool isHeading)
    {
        if (isHeading) return MarkdownTextFormats.Bold | MarkdownTextFormats.Italic;
        MarkdownTextFormats usual = MarkdownTextFormats.None;
        foreach (MarkdownTextFormats format in (MarkdownTextFormats[])[MarkdownTextFormats.Bold, MarkdownTextFormats.Italic])
        {
            int count = tokens.Count(token => ReadFormat(token.Glyph).HasFlag(format));
            if (count > MostlyBold * tokens.Count) usual |= format;
        }
        return usual;
    }

    private static MarkdownTextFormats SpaceFormat(List<Token> tokens, int index, MarkdownTextFormats usual)
    {
        if (index == 0 || tokens[index].IsFormula || tokens[index - 1].IsFormula) return MarkdownTextFormats.None;
        return ReadFormat(tokens[index].Glyph) & ReadFormat(tokens[index - 1].Glyph) & ~usual;
    }
}
