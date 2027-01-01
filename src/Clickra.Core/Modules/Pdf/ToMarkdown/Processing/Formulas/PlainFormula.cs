using System.Text;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;

/// <summary>Writes a formula with plain signs for places where LaTeX can't be used, such as algorithms.</summary>
internal static class PlainFormula
{
    private const string RaisedDigits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
    private const string LoweredDigits = "₀₁₂₃₄₅₆₇₈₉";

    public static string Write(List<Glyph> glyphs, List<Rule> rules)
    {
        var text = new StringBuilder();
        double rootEnd = 0;
        for (int i = 0; i < glyphs.Count; i++)
        {
            Glyph glyph = glyphs[i];
            if (rootEnd > 0 && glyph.Left > rootEnd)
            {
                text.Append(')');
                rootEnd = 0;
            }
            bool isScript = glyph.Script != ScriptPosition.None && i > 0;
            bool isNewScript = isScript && glyphs[i - 1].Script != glyph.Script;
            if (i > 0 && !isScript && WordSpacing.HasSpace(glyphs[i - 1], glyph) && rootEnd == 0) text.Append(' ');
            if (isScript) WriteScript(text, glyph, isNewScript);
            else text.Append(glyph.Text);
            if (glyph.Text == "√" && FindRootEnd(glyph, rules) is { } end)
            {
                text.Append('(');
                rootEnd = end;
            }
        }
        return rootEnd > 0 ? text.Append(')').ToString() : text.ToString();
    }

    private static void WriteScript(StringBuilder text, Glyph glyph, bool isNew)
    {
        bool isRaised = glyph.Script == ScriptPosition.Raised;
        if (glyph.Text.Length == 1 && char.IsAsciiDigit(glyph.Text[0]))
        {
            text.Append((isRaised ? RaisedDigits : LoweredDigits)[glyph.Text[0] - '0']);
            return;
        }
        if (isNew) text.Append(isRaised ? '^' : '_');
        text.Append(glyph.Text);
    }

    /// <summary>The line over what stands in a root shows where it ends.</summary>
    private static double? FindRootEnd(Glyph root, List<Rule> rules)
    {
        Rule? line = rules.Find(rule => rule.IsHorizontal && Math.Abs(rule.Start - root.Right) < 2 && rule.Position < root.Baseline && rule.Position > root.Baseline - 2 * root.Size);
        return line?.End;
    }
}
