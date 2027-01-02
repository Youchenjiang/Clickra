using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;

/// <summary>Turns the letters of a formula into signs: joins pieces of tall brackets, puts accents on letters, finds function names.</summary>
internal static class AtomReader
{
    public const string Root = "√";

    private const double SameBaseline = 0.01;
    private const string OpeningPieces = "⎧⎨⎩⎛⎜⎝⎡⎢⎣⎰";
    private const string ClosingPieces = "⎫⎬⎭⎞⎟⎠⎤⎥⎦⎱";
    private const string Blackboard = "msbm,bbm,dsrom,bbold";
    private const string Handwriting = "cmsy,cmbsy,eusm,rsfs,mtsy,txsy,pxsy";

    /// <summary>An accent over a letter and its command.</summary>
    private static readonly Dictionary<string, string> Accents = new(StringComparer.Ordinal)
    {
        ["ˆ"] = "hat", ["^"] = "hat", ["\u0302"] = "hat", ["˜"] = "tilde", ["\u0303"] = "tilde", ["¯"] = "bar", ["\u0304"] = "bar", ["ˉ"] = "bar",
        ["⃗"] = "vec", ["˙"] = "dot", ["\u0307"] = "dot", ["¨"] = "ddot", ["\u0308"] = "ddot", ["ˇ"] = "check", ["˘"] = "breve", ["´"] = "acute", ["`"] = "grave"
    };

    /// <summary>The signs from left to right, or null when one of them is not known.</summary>
    public static List<FormulaAtom>? Read(IReadOnlyList<Glyph> glyphs)
    {
        List<Glyph> sorted = glyphs.OrderBy(glyph => glyph.Left).ToList();
        var atoms = new List<FormulaAtom>();
        AddTallBrackets(sorted, atoms);
        if (!AddAccented(sorted, atoms)) return null;
        int i = 0;
        while (i < sorted.Count)
        {
            bool isNegated = IsSlashOverNext(sorted, i);
            if (isNegated) i++;
            if (Create(sorted[i]) is not { } atom) return null;
            atoms.Add(isNegated ? atom with { Latex = Negate(atom.Latex) } : atom);
            i++;
        }
        atoms.Sort((first, second) => first.Left.CompareTo(second.Left));
        JoinFunctionNames(atoms);
        return atoms;
    }

    private static bool IsSlashOverNext(List<Glyph> sorted, int index)
    {
        Glyph glyph = sorted[index];
        return glyph.Text is "\u0338" or "̸" or "/" && index + 1 < sorted.Count
            && sorted[index + 1].Left < glyph.Left + 0.3 * glyph.Size && sorted[index + 1].Left < glyph.Right;
    }

    private static string Negate(string latex) => latex switch { "=" => "\\neq", "\\in" => "\\notin", _ => "\\not" + latex };

    private static bool AddAccented(List<Glyph> sorted, List<FormulaAtom> atoms)
    {
        int next = 0;
        while (next < sorted.Count)
        {
            int index = next++;
            Glyph glyph = sorted[index];
            if (!Accents.TryGetValue(glyph.Text, out string? accent) || FindAccented(sorted, index) is not { } letter) continue;
            if (Create(letter) is not { } plain) return false;
            atoms.Add(plain with { Latex = $"\\{accent}{{{plain.Latex}}}", Kind = AtomKind.Compound });
            sorted.Remove(letter);
            sorted.Remove(glyph);
            next = Math.Max(0, index - 1);
        }
        return true;
    }

    private static Glyph? FindAccented(List<Glyph> sorted, int index)
    {
        Glyph accent = sorted[index];
        Glyph? best = null;
        for (int i = Math.Max(0, index - 2); i < Math.Min(sorted.Count, index + 3); i++)
        {
            Glyph other = sorted[i];
            if (i == index || !char.IsLetter(other.Text[0]) || Math.Abs(other.Baseline - accent.Baseline) > 0.5 * other.Size) continue;
            bool isOver = accent.Ink.CenterX > other.Ink.Left - 1 && accent.Ink.CenterX < other.Ink.Right + 1;
            if (isOver && (best is null || Math.Abs(other.Ink.CenterX - accent.Ink.CenterX) < Math.Abs(best.Ink.CenterX - accent.Ink.CenterX))) best = other;
        }
        return best;
    }

    private static FormulaAtom? Create(Glyph glyph)
    {
        // The box of a letter is as high as its ink: that shows what stands above and below a line.
        Box box = new(glyph.Left, glyph.Ink.Height > 0 ? glyph.Ink.Top : glyph.Bounds.Top, glyph.Right, glyph.Ink.Height > 0 ? glyph.Ink.Bottom : glyph.Bounds.Bottom);
        if (glyph.Text is "√")
            return new FormulaAtom(Root, box, glyph.Baseline, glyph.Size, AtomKind.Ordinary);
        if (LatexSigns.IsLargeOperator(glyph.Text))
            return new FormulaAtom(LatexSigns.Find(glyph.Text)!, box, glyph.IsLargeSign ? box.CenterY + glyph.Size / 4 : glyph.Baseline, glyph.Size, AtomKind.Operator);
        if (LatexSigns.Find(glyph.Text) is not { } latex) return null;

        double baseline = glyph.IsLargeSign ? box.CenterY + glyph.Size / 4 : glyph.Baseline;
        AtomKind kind = glyph.Text switch
        {
            "(" or "[" or "{" or "⟨" or "⌊" or "⌈" => AtomKind.Opening,
            ")" or "]" or "}" or "⟩" or "⌋" or "⌉" => AtomKind.Closing,
            _ => AtomKind.Ordinary
        };
        if (glyph.Text.Length == 1 && char.IsAsciiLetter(glyph.Text[0])) (latex, kind) = ReadLetter(glyph);
        return new FormulaAtom(latex, box, baseline, glyph.Size, kind);
    }

    private static (string Latex, AtomKind Kind) ReadLetter(Glyph glyph)
    {
        string letter = glyph.Text;
        if (HasName(glyph, Blackboard)) return ($"\\mathbb{{{letter}}}", AtomKind.Ordinary);
        if (HasName(glyph, Handwriting) && char.IsUpper(letter[0])) return ($"\\mathcal{{{letter}}}", AtomKind.Ordinary);
        if (glyph.IsBold) return ($"\\mathbf{{{letter}}}", AtomKind.Ordinary);
        if (glyph.IsFormula) return (letter, AtomKind.Ordinary);
        return (letter, glyph.IsItalic ? AtomKind.Slanted : AtomKind.Upright);
    }

    private static bool HasName(Glyph glyph, string names) =>
        names.Split(',').Any(name => glyph.FontName.StartsWith(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A bracket over several rows is drawn from a top, a middle, an end and straight pieces.</summary>
    private static void AddTallBrackets(List<Glyph> glyphs, List<FormulaAtom> atoms)
    {
        List<Glyph> pieces = glyphs.FindAll(glyph => OpeningPieces.Contains(glyph.Text, StringComparison.Ordinal) || ClosingPieces.Contains(glyph.Text, StringComparison.Ordinal) || glyph.Text == "⎪");
        while (pieces.Count > 0)
        {
            List<Glyph> bracket = pieces.FindAll(piece => Math.Abs(piece.Ink.CenterX - pieces[0].Ink.CenterX) < pieces[0].Size / 2);
            pieces.RemoveAll(bracket.Contains);
            glyphs.RemoveAll(bracket.Contains);
            Glyph end = bracket.Find(piece => piece.Text != "⎪") ?? bracket[0];
            bool isOpening = OpeningPieces.Contains(end.Text, StringComparison.Ordinal);
            string latex = end.Text[0] switch
            {
                '⎧' or '⎨' or '⎩' or '⎰' => "\\{",
                '⎫' or '⎬' or '⎭' or '⎱' => "\\}",
                '⎛' or '⎜' or '⎝' => "(",
                '⎞' or '⎟' or '⎠' => ")",
                '⎡' or '⎢' or '⎣' => "[",
                _ => "]"
            };
            Box box = Box.Around(bracket.Select(piece => piece.Ink));
            atoms.Add(new FormulaAtom(latex, box, box.CenterY + end.Size / 4, end.Size, isOpening ? AtomKind.Opening : AtomKind.Closing));
        }
    }

    /// <summary>Names such as max become one sign, as their limits stand in the middle below them.</summary>
    private static void JoinFunctionNames(List<FormulaAtom> atoms)
    {
        for (int i = 0; i < atoms.Count; i++)
        {
            if (atoms[i].Kind != AtomKind.Upright) continue;
            // Limits below the name stand between its letters here, as all are sorted from left to right.
            List<FormulaAtom> letters = [atoms[i]];
            foreach (FormulaAtom atom in atoms.Skip(i + 1).Where(atom => atom.HasSizeOf(letters[0]) && Math.Abs(atom.Baseline - letters[0].Baseline) < 0.5))
            {
                if (atom.Kind != AtomKind.Upright || atom.Left - letters[^1].Right > 0.12 * atom.Size) break;
                letters.Add(atom);
            }
            bool isInsideWord = atoms.Take(i).Any(atom => atom.Kind == AtomKind.Upright && Math.Abs(atom.Baseline - letters[0].Baseline) < SameBaseline && letters[0].Left - atom.Right < 0.12 * atom.Size);
            string name = string.Concat(letters.Select(atom => atom.Latex));
            if (isInsideWord || !LatexSigns.TakesLimits(name)) continue;
            FormulaAtom joined = new(LatexSigns.WriteFunction(name), Box.Around(letters.Select(atom => atom.Box)), letters[0].Baseline, letters[0].Size, AtomKind.Operator);
            atoms.RemoveAll(letters.Contains);
            atoms.Insert(i, joined);
        }
    }
}
