namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

/// <summary>What the font of a letter tells about it.</summary>
[Flags]
internal enum GlyphStyles
{
    None = 0,
    Bold = 1,
    Italic = 1 << 1,

    /// <summary>All letters of the font are equally wide, as in program code.</summary>
    Fixed = 1 << 2,

    /// <summary>The font holds letters or signs for formulas.</summary>
    Formula = 1 << 3,

    /// <summary>The font holds brackets, roots and sums in large sizes, which hang below their baseline.</summary>
    LargeSigns = 1 << 4,

    White = 1 << 5
}

/// <summary>Where a small letter stands beside a larger one.</summary>
internal enum ScriptPosition
{
    None,
    Raised,
    Lowered
}

/// <summary>One letter on a page.</summary>
/// <param name="Ink">The area the letter covers, without the space around it.</param>
/// <param name="FollowsSpace">Whether the PDF has a space in front of it.</param>
internal sealed record Glyph(
    string Text,
    double Left,
    double Right,
    double Baseline,
    double Size,
    Box Ink,
    string FontName,
    GlyphStyles Styles,
    bool FollowsSpace)
{
    private const double Ascent = 0.75;
    private const double Descent = 0.25;

    /// <summary>Set once the letter next to it is known.</summary>
    public ScriptPosition Script { get; set; }

    /// <summary>Whether it stands above or below the line of a fraction in running text.</summary>
    public bool IsInFraction { get; set; }

    /// <summary>Whether it was a large first letter that reached over several lines.</summary>
    public bool IsDropCapital { get; init; }

    public bool IsBold => Styles.HasFlag(GlyphStyles.Bold);
    public bool IsItalic => Styles.HasFlag(GlyphStyles.Italic);
    public bool IsFixed => Styles.HasFlag(GlyphStyles.Fixed);
    public bool IsFormula => Styles.HasFlag(GlyphStyles.Formula);
    public bool IsWhite => Styles.HasFlag(GlyphStyles.White);
    public bool IsLargeSign => Styles.HasFlag(GlyphStyles.LargeSigns);

    /// <summary>The height of a text line of this size, whatever the letter looks like.</summary>
    public Box Bounds => IsLargeSign
        ? Ink
        : new Box(Left, Baseline - Ascent * Size, Right, Baseline + Descent * Size);
}
