using System.Text;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;

/// <summary>
/// Writes a formula in LaTeX from where its signs stand. It gives up as soon as something is not understood: a picture
/// of the formula is better than a wrong one.
/// </summary>
internal sealed class FormulaReader
{
    private const double SmallSign = 0.87;
    private const double LeastShift = 0.08;
    private const double SameRow = 0.3;
    private const double AxisHeight = 0.25;
    private const double TouchesRule = 2;
    private const double FarthestFromRule = 1.1;
    private const double WideGap = 0.9;
    private const double CellGap = 0.85;
    private const double NarrowCellGap = 0.4;
    private const int DeepestNesting = 8;

    private static readonly Regex TagText = new(@"^\(([A-Z]?\.?\d+(?:[.\-]\d+)*[a-z]?)\)$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>One LaTeX text for each formula with a number of its own, or null.</summary>
    public static List<string>? Read(IReadOnlyList<Glyph> glyphs, IReadOnlyList<Rule> rules)
    {
        try
        {
            return new FormulaReader().ReadDisplay(glyphs, rules);
        }
        catch (FormulaNotUnderstoodException)
        {
            return null;
        }
    }

    /// <summary>A formula inside a line of text, or null.</summary>
    public static string? ReadInline(IReadOnlyList<Glyph> glyphs, IReadOnlyList<Rule> rules)
    {
        try
        {
            var reader = new FormulaReader();
            List<FormulaAtom> atoms = AtomReader.Read(glyphs) ?? throw new FormulaNotUnderstoodException();
            reader.BuildRulesAndRoots(atoms, rules);
            string latex = reader.Write(atoms, 0);
            return latex.Length == 0 ? null : latex;
        }
        catch (FormulaNotUnderstoodException)
        {
            return null;
        }
    }

    private List<string> ReadDisplay(IReadOnlyList<Glyph> glyphs, IReadOnlyList<Rule> rules)
    {
        (List<Glyph> rest, List<(string Tag, double Baseline)> tags) = TakeTags(glyphs);
        List<FormulaAtom> atoms = AtomReader.Read(rest) ?? throw new FormulaNotUnderstoodException();
        if (atoms.Count == 0) throw new FormulaNotUnderstoodException();
        BuildRulesAndRoots(atoms, rules);
        BuildLimits(atoms);
        List<List<FormulaAtom>> rows = SplitRows(atoms);
        if (tags.Count <= 1)
        {
            string latex = rows.Count == 1 ? Write(rows[0], 0) : WriteRows(rows);
            return [tags.Count == 0 ? latex : $"{latex} \\tag{{{tags[0].Tag}}}"];
        }
        var result = new List<string>();
        foreach (List<FormulaAtom> row in rows)
        {
            double baseline = FindBaseline(row), size = row.Max(atom => atom.Size);
            (string Tag, double Baseline) tag = tags.Find(other => Math.Abs(other.Baseline - baseline) < size);
            string latex = Write(row, 0);
            result.Add(tag.Tag is null ? latex : $"{latex} \\tag{{{tag.Tag}}}");
        }
        return result;
    }

    /// <summary>Takes out the number in brackets at the right end.</summary>
    private static (List<Glyph> Signs, List<(string Tag, double Baseline)> Tags) TakeTags(IReadOnlyList<Glyph> glyphs)
    {
        var tags = new List<(string, double)>();
        List<Glyph> rest = glyphs.OrderBy(glyph => glyph.Left).ToList();
        double right = rest.Max(glyph => glyph.Right);
        foreach (Glyph close in rest.FindAll(glyph => glyph.Text == ")" && right - glyph.Right < 2))
        {
            List<Glyph> row = rest.FindAll(glyph => Math.Abs(glyph.Baseline - close.Baseline) < 1 && glyph.Left <= close.Left);
            int open = row.FindLastIndex(glyph => glyph.Text == "(");
            if (open < 0) continue;
            Match match = TagText.Match(string.Concat(row.Skip(open).Select(glyph => glyph.Text)));
            bool isApart = open == 0 || row[open].Left - row[open - 1].Right > row[open].Size;
            if (!match.Success || !isApart) continue;
            tags.Add((match.Groups[1].Value, close.Baseline));
            rest.RemoveAll(glyph => row.IndexOf(glyph) >= open);
        }
        return (rest, tags);
    }

    /// <summary>Starts with the shortest line, so what stands inside another fraction or root is put together first.</summary>
    private void BuildRulesAndRoots(List<FormulaAtom> atoms, IReadOnlyList<Rule> rules)
    {
        foreach (Rule rule in rules.OrderBy(rule => rule.Length))
        {
            FormulaAtom? root = atoms.Find(atom => atom.Latex == AtomReader.Root
                && Math.Abs(atom.Right - rule.Start) < TouchesRule && rule.Position > atom.Box.Top - TouchesRule - 1 && rule.Position < atom.Box.CenterY);
            if (root is not null) BuildRoot(atoms, root, rule);
            else BuildFraction(atoms, rule);
        }
        if (atoms.Exists(atom => atom.Latex == AtomReader.Root)) throw new FormulaNotUnderstoodException();
    }

    private void BuildRoot(List<FormulaAtom> atoms, FormulaAtom root, Rule rule)
    {
        List<FormulaAtom> inside = atoms.FindAll(atom => !ReferenceEquals(atom, root) && atom.Box.CenterX > rule.Start - 1 && atom.Box.CenterX < rule.End + 1
            && atom.Box.CenterY > rule.Position && atom.Box.CenterY < root.Box.Bottom + 0.3 * atom.Size);
        if (inside.Count == 0) throw new FormulaNotUnderstoodException();
        List<FormulaAtom> degree = atoms.FindAll(atom => atom.Size < SmallSign * inside.Max(other => other.Size)
            && atom.Right < root.Left + 0.8 * root.Box.Width && atom.Right > root.Left - 1 && atom.Box.CenterX > root.Left - atom.Size && atom.Box.Bottom < root.Box.CenterY + 2 && atom.Box.CenterY > root.Box.Top - atom.Size);
        string index = degree.Count == 0 ? "" : $"[{Write(degree, 1)}]";
        Box box = Box.Around(inside.Select(atom => atom.Box)).Join(root.Box).Join(rule.Box);
        Replace(atoms, [root, .. inside, .. degree], new FormulaAtom($"\\sqrt{index}{{{Write(inside, 1)}}}", box, FindBaseline(inside), inside.Max(atom => atom.Size), AtomKind.Compound));
    }

    private void BuildFraction(List<FormulaAtom> atoms, Rule rule)
    {
        List<FormulaAtom> near = atoms.FindAll(atom => atom.Box.CenterX > rule.Start - TouchesRule && atom.Box.CenterX < rule.End + TouchesRule
            && atom.Left > rule.Start - atom.Size && atom.Right < rule.End + atom.Size);
        List<FormulaAtom> above = TakeNearest(near.FindAll(atom => atom.Box.CenterY < rule.Position), rule.Position, isAbove: true);
        List<FormulaAtom> below = TakeNearest(near.FindAll(atom => atom.Box.CenterY > rule.Position), rule.Position, isAbove: false);
        if (below.Count == 0) throw new FormulaNotUnderstoodException();
        Box box = Box.Around([.. above.Select(atom => atom.Box), .. below.Select(atom => atom.Box), rule.Box]);
        if (above.Count == 0)
        {
            string command = below.Count == 1 && below[0].Kind != AtomKind.Compound ? "bar" : "overline";
            Replace(atoms, below, new FormulaAtom($"\\{command}{{{Write(below, 1)}}}", box, FindBaseline(below), below.Max(atom => atom.Size), AtomKind.Compound));
            return;
        }
        double size = Math.Max(above.Max(atom => atom.Size), below.Max(atom => atom.Size));
        // The line stands at the height of a minus sign. The size around it is not known, so letters beside it set the row.
        FormulaAtom? beside = atoms.Find(atom => !above.Contains(atom) && !below.Contains(atom)
            && Math.Abs(atom.Baseline - AxisHeight * atom.Size - rule.Position) < 0.12 * atom.Size && atom.Size >= size - 0.1);
        double main = beside?.Size ?? size;
        Replace(atoms, [.. above, .. below], new FormulaAtom(
            $"\\frac{{{Write(above, 1)}}}{{{Write(below, 1)}}}", box, rule.Position + AxisHeight * main, main, AtomKind.Compound));
    }

    /// <summary>The signs that reach up or down to the line without a gap of a row.</summary>
    private static List<FormulaAtom> TakeNearest(List<FormulaAtom> atoms, double position, bool isAbove)
    {
        var taken = new List<FormulaAtom>();
        double end = position;
        foreach (FormulaAtom atom in atoms.OrderBy(atom => isAbove ? position - atom.Box.Bottom : atom.Box.Top - position))
        {
            double gap = isAbove ? end - atom.Box.Bottom : atom.Box.Top - end;
            if (gap > (taken.Count == 0 ? FarthestFromRule : 0.35) * atom.Size) break;
            taken.Add(atom);
            end = isAbove ? Math.Min(end, atom.Box.Top) : Math.Max(end, atom.Box.Bottom);
        }
        return taken;
    }

    /// <summary>Small signs above and below a sum or a function such as max.</summary>
    private void BuildLimits(List<FormulaAtom> atoms)
    {
        foreach (FormulaAtom sign in atoms.FindAll(atom => atom.Kind == AtomKind.Operator))
        {
            List<FormulaAtom> below = FindLimit(atoms, sign, isAbove: false), above = FindLimit(atoms, sign, isAbove: true);
            if (below.Count + above.Count == 0) continue;
            string latex = sign.Latex + (below.Count > 0 ? $"_{{{Write(below, 1)}}}" : "") + (above.Count > 0 ? $"^{{{Write(above, 1)}}}" : "");
            Box box = Box.Around([sign.Box, .. below.Select(atom => atom.Box), .. above.Select(atom => atom.Box)]);
            Replace(atoms, [sign, .. below, .. above], new FormulaAtom(latex, box, sign.Baseline, sign.Size, AtomKind.Compound));
        }
    }

    private static List<FormulaAtom> FindLimit(List<FormulaAtom> atoms, FormulaAtom sign, bool isAbove)
    {
        List<FormulaAtom> side = atoms.FindAll(atom => atom.Size < SmallSign * sign.Size
            && (isAbove ? atom.Box.CenterY < sign.Box.Top + 1 && atom.Box.Bottom > sign.Box.Top - atom.Size : atom.Box.CenterY > sign.Box.Bottom - 1 && atom.Box.Top < sign.Box.Bottom + atom.Size));
        // It starts with what is right above or below and goes on to both sides without a gap.
        List<FormulaAtom> limit = side.FindAll(atom => atom.Box.SharedWidth(sign.Box) > 0 && IsNearestTo(atom, sign, atoms));
        if (limit.Count == 0) return limit;
        FormulaAtom first = limit.MinBy(atom => Math.Abs(atom.Box.CenterX - sign.Box.CenterX))!;
        limit.RemoveAll(atom => !IsOnSameRow(atom, first));
        for (bool grows = true; grows;)
        {
            Box box = Box.Around(limit.Select(atom => atom.Box));
            List<FormulaAtom> more = side.FindAll(atom => !limit.Contains(atom) && -atom.Box.SharedWidth(box) < 0.35 * atom.Size && IsOnSameRow(atom, first));
            grows = more.Count > 0;
            limit.AddRange(more);
        }
        return limit;
    }

    private static bool IsOnSameRow(FormulaAtom atom, FormulaAtom other) =>
        Math.Abs(atom.Baseline - other.Baseline) < (atom.Size < SmallSign * other.Size ? 0.5 : 0.1) * other.Size;

    private static bool IsNearestTo(FormulaAtom atom, FormulaAtom sign, List<FormulaAtom> atoms) => !atoms.Exists(other =>
        other.Kind == AtomKind.Operator && !ReferenceEquals(other, sign) && Math.Abs(other.Box.CenterX - atom.Box.CenterX) < Math.Abs(sign.Box.CenterX - atom.Box.CenterX));

    private static void Replace(List<FormulaAtom> atoms, List<FormulaAtom> old, FormulaAtom atom)
    {
        atoms.RemoveAll(old.Contains);
        atoms.Add(atom);
    }

    private static double FindBaseline(List<FormulaAtom> atoms)
    {
        double largest = atoms.Max(atom => atom.Size);
        List<FormulaAtom> main = atoms.FindAll(atom => atom.Size > SmallSign * largest);
        List<FormulaAtom> plain = main.FindAll(atom => atom.Kind is not (AtomKind.Opening or AtomKind.Closing) || !atom.IsTall);
        return TextLine.Median((plain.Count > 0 ? plain : main).Select(atom => atom.Baseline));
    }

    /// <summary>Signs of full size give the rows; the small ones go to the row they are nearest to.</summary>
    private static List<List<FormulaAtom>> SplitRows(List<FormulaAtom> atoms)
    {
        double largest = atoms.Max(atom => atom.Size);
        var rows = new List<List<FormulaAtom>>();
        foreach (FormulaAtom atom in atoms.Where(atom => atom.Size > SmallSign * largest && !atom.IsTall).OrderBy(atom => atom.Baseline))
        {
            if (rows.Count > 0 && atom.Baseline - rows[^1][^1].Baseline < SameRow * atom.Size) rows[^1].Add(atom);
            else rows.Add([atom]);
        }
        if (rows.Count <= 1 || atoms.Exists(atom => atom.IsTall)) return [atoms];
        List<double> baselines = rows.ConvertAll(row => TextLine.Median(row.Select(atom => atom.Baseline)));
        foreach (FormulaAtom atom in atoms.Where(atom => atom.Size <= SmallSign * largest))
        {
            int nearest = Enumerable.Range(0, rows.Count).MinBy(index => Math.Abs(baselines[index] - AxisHeight * largest - atom.Box.CenterY));
            rows[nearest].Add(atom);
        }
        // Two rows that reach into each other are one row that was not understood.
        for (int i = 1; i < rows.Count; i++)
        {
            if (Box.Around(rows[i].Select(atom => atom.Box)).SharedHeight(Box.Around(rows[i - 1].Select(atom => atom.Box))) > 0.35 * largest) throw new FormulaNotUnderstoodException();
        }
        return rows;
    }

    private string WriteRows(List<List<FormulaAtom>> rows)
    {
        IEnumerable<string> texts = rows.Select(row =>
        {
            string latex = Write(row, 0);
            int relation = latex.IndexOf('=', StringComparison.Ordinal);
            return relation < 0 || latex.LastIndexOf('{', relation) >= 0 ? "& " + latex : latex.Insert(relation, "&");
        });
        return $"\\begin{{aligned}}\n{string.Join(" \\\\\n", texts)}\n\\end{{aligned}}";
    }

    /// <summary>Writes signs of one row with the small ones beside them.</summary>
    private string Write(List<FormulaAtom> atoms, int depth)
    {
        if (depth > DeepestNesting) throw new FormulaNotUnderstoodException();
        List<FormulaAtom> sorted = atoms.OrderBy(atom => atom.Left).ToList();
        FormulaAtom? tall = sorted.Find(atom => atom.IsTall && atom.Kind == AtomKind.Opening);
        if (tall is not null && TryWriteStack(sorted, tall, depth) is { } stack) return stack;

        double baseline = FindBaseline(sorted), largest = sorted.Max(atom => atom.Size);
        var text = new LatexText();
        double right = 0;
        for (int i = 0; i < sorted.Count;)
        {
            FormulaAtom atom = sorted[i];
            bool isMain = atom.IsTall || Math.Abs(atom.Baseline - baseline) < SameRow * largest && atom.Size > 0.6 * largest;
            if (!isMain) throw new FormulaNotUnderstoodException();
            if (i > 0 && atom.Left - right > WideGap * atom.Size) text.AddGap();
            List<FormulaAtom> scripts = TakeScripts(sorted, i + 1, atom);
            int first = i;
            i = WriteAtom(text, sorted, i, scripts.Count);
            if (scripts.Count > 0) WriteScripts(text, scripts, atom, baseline, depth);
            i += scripts.Count;
            right = sorted.GetRange(first, i - first).Max(other => other.Right);
        }
        return text.ToString();
    }

    private void WriteScripts(LatexText text, List<FormulaAtom> scripts, FormulaAtom host, double baseline, int depth)
    {
        double middle = host.IsTall || host.Kind == AtomKind.Compound ? host.Box.CenterY + AxisHeight * host.Size : baseline;
        List<FormulaAtom> raised = scripts.FindAll(atom => atom.Box.CenterY < middle - AxisHeight * host.Size || IsPrime(atom)), lowered = scripts.FindAll(atom => !raised.Contains(atom));
        if (lowered.Count > 0) text.AddScript('_', Write(lowered, depth + 1));
        if (raised.Count == 0) return;
        if (raised.TrueForAll(IsPrime)) text.AddPrimes(raised.Sum(atom => atom.Latex.Length));
        else text.AddScript('^', Write(raised, depth + 1).Replace("'", "\\prime ", StringComparison.Ordinal).TrimEnd());
    }

    private static bool IsPrime(FormulaAtom atom) => atom.Latex is "'" or "''";

    private static List<FormulaAtom> TakeScripts(List<FormulaAtom> sorted, int first, FormulaAtom host)
    {
        var scripts = new List<FormulaAtom>();
        for (int i = first; i < sorted.Count; i++)
        {
            FormulaAtom atom = sorted[i];
            bool isSmall = atom.Size < SmallSign * host.Size;
            bool isShifted = Math.Abs(atom.Baseline - host.Baseline) > LeastShift * host.Size || host.IsTall || host.Kind == AtomKind.Compound;
            if (!isSmall || !isShifted) break;
            scripts.Add(atom);
        }
        return scripts;
    }

    /// <summary>Writes the sign at the given place, or the whole word that starts there, and returns what follows.</summary>
    private static int WriteAtom(LatexText text, List<FormulaAtom> sorted, int index, int scripts)
    {
        FormulaAtom atom = sorted[index];
        if (scripts > 0 || atom.Kind is not (AtomKind.Upright or AtomKind.Slanted))
        {
            if (atom.Kind is AtomKind.Upright or AtomKind.Slanted) text.AddWord(atom.Latex, atom.Kind == AtomKind.Slanted);
            else text.Add(atom.Latex);
            return index + 1;
        }
        var word = new StringBuilder();
        int next = index;
        for (; next < sorted.Count; next++)
        {
            FormulaAtom letter = sorted[next];
            if (letter.Kind != atom.Kind || !letter.HasSizeOf(atom) || Math.Abs(letter.Baseline - atom.Baseline) > 0.5) break;
            bool hasSpace = next > index && letter.Left - sorted[next - 1].Right > 0.18 * letter.Size;
            if (hasSpace) word.Append(' ');
            word.Append(letter.Latex);
        }
        text.AddWord(word.ToString(), atom.Kind == AtomKind.Slanted);
        return next;
    }

    /// <summary>A tall bracket with several rows beside it: cases behind a brace, or a matrix between two brackets.</summary>
    private string? TryWriteStack(List<FormulaAtom> sorted, FormulaAtom open, int depth)
    {
        int start = sorted.IndexOf(open);
        int end = sorted.FindIndex(start, atom => atom.IsTall && atom.Kind == AtomKind.Closing && Math.Abs(atom.Box.Height - open.Box.Height) < 0.2 * open.Box.Height);
        if (end < 0) end = sorted.Count;
        List<FormulaAtom> inside = sorted.GetRange(start + 1, end - start - 1);
        if (inside.Count == 0 || inside.Exists(atom => atom.IsTall)) return null;
        List<List<FormulaAtom>> rows = SplitRows(inside);
        if (rows.Count < 2) return null;
        string? kind = (open.Latex, end < sorted.Count ? sorted[end].Latex : "") switch
        {
            ("\\{", "") => "cases",
            ("(", ")") => "pmatrix",
            ("[", "]") => "bmatrix",
            ("|", "|") => "vmatrix",
            _ => null
        };
        if (kind is null) throw new FormulaNotUnderstoodException();
        List<List<List<FormulaAtom>>> table = rows.ConvertAll(row => SplitCells(row, CellGap));
        if (table.Exists(row => row.Count != table[0].Count))
        {
            List<List<List<FormulaAtom>>> narrower = rows.ConvertAll(row => SplitCells(row, NarrowCellGap));
            if (narrower.TrueForAll(row => row.Count == narrower[0].Count)) table = narrower;
        }
        string cells = string.Join(" \\\\\n", table.Select(row => string.Join(" & ", row.Select(cell => Write(cell, depth + 1)))));
        string before = start == 0 ? "" : Write(sorted.GetRange(0, start), depth + 1) + " ";
        string after = end + 1 >= sorted.Count ? "" : " " + Write(sorted.GetRange(end + 1, sorted.Count - end - 1), depth + 1);
        return $"{before}\\begin{{{kind}}}\n{cells}\n\\end{{{kind}}}{after}";
    }

    private static List<List<FormulaAtom>> SplitCells(List<FormulaAtom> row, double gap)
    {
        var cells = new List<List<FormulaAtom>>();
        double right = double.MinValue;
        foreach (FormulaAtom atom in row.OrderBy(atom => atom.Left))
        {
            if (cells.Count == 0 || atom.Left - right > gap * atom.Size) cells.Add([]);
            cells[^1].Add(atom);
            right = Math.Max(right, atom.Right);
        }
        return cells;
    }
}
