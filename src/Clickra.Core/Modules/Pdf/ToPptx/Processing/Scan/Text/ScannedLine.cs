using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Text;

/// <summary>A single character with its own colour inside a word.</summary>
internal readonly record struct ColoredCharacter(string Text, double X0, double X1, PixelColor Color);

/// <summary>A word in Latin letters, or one Chinese character. Positions are pixels.</summary>
internal sealed class ScannedToken(string text, double x0, double x1, bool spaceBefore)
{
    public string Text { get; } = text;
    public double X0 { get; set; } = x0;
    public double X1 { get; set; } = x1;
    public bool SpaceBefore { get; set; } = spaceBefore;

    public double Size { get; set; }
    public double Baseline { get; set; }
    public PixelColor? Color { get; set; }
    public bool? Bold { get; set; }

    /// <summary>The stroke width in pixels, when it could be measured. Very short words are only a rough guide.</summary>
    public double? Stroke { get; set; }

    /// <summary>Set when the letters of the word do not share one colour.</summary>
    public IReadOnlyList<ColoredCharacter>? Parts { get; set; }

    public bool HasSize => Size > 0;
    public bool IsEastAsian { get; } = text.Any(CharacterFixer.IsEastAsian);
    public bool IsPunctuation { get; } = text.All(char.IsPunctuation);
    public bool IsLatinWord => !IsEastAsian && Text.Count(char.IsLetterOrDigit) >= 2;
}

/// <summary>A recognized line with everything needed to write and erase it.</summary>
internal sealed class ScannedLine(List<ScannedToken> tokens, PixelColor background, float threshold)
{
    public List<ScannedToken> Tokens { get; } = tokens;

    /// <summary>The colour behind the text.</summary>
    public PixelColor Background { get; } = background;

    /// <summary>How far a pixel must be from the background to count as ink.</summary>
    public float Threshold { get; } = threshold;

    public double Size { get; set; }
    public double Baseline { get; set; }
    public PixelColor Color { get; set; }
    public double X0 => Tokens[0].X0;
    public double X1 => Tokens[^1].X1;
    public string Text => string.Concat(Tokens.Select(token => token.SpaceBefore ? " " + token.Text : token.Text));
}
