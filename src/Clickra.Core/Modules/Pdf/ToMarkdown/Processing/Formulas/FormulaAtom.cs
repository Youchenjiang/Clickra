using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;

internal enum AtomKind
{
    Ordinary,

    /// <summary>A letter that stands upright, as the ones in names of functions do.</summary>
    Upright,

    /// <summary>A slanted letter of a font for text, as in names of several letters.</summary>
    Slanted,

    /// <summary>A sum, an integral or a function such as max, which can have signs above and below.</summary>
    Operator,
    Opening,
    Closing,

    /// <summary>A fraction, a root or something else that was put together.</summary>
    Compound
}

/// <summary>A sign of a formula, or a part of it that is already in LaTeX.</summary>
/// <param name="Baseline">The height on the page that other signs of the same row share.</param>
internal sealed record FormulaAtom(string Latex, Box Box, double Baseline, double Size, AtomKind Kind)
{
    private const double SameSize = 0.01;

    /// <summary>Whether both signs are set equally large.</summary>
    public bool HasSizeOf(FormulaAtom other) => Math.Abs(Size - other.Size) < SameSize;

    public double Left => Box.Left;
    public double Right => Box.Right;

    /// <summary>A bracket taller than a letter, which can stand beside several rows.</summary>
    public bool IsTall => Kind is AtomKind.Opening or AtomKind.Closing && Box.Height > 1.9 * Size;
}
