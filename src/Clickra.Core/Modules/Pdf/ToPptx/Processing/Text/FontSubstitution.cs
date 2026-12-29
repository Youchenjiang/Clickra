namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;

/// <summary>
/// Chooses the font name written into the presentation. A font that this computer lacks is replaced as a whole, so
/// Chinese text and the numbers inside it stay in the same font.
/// </summary>
internal sealed class FontSubstitution(InstalledFonts? installed)
{
    public const string EastAsianFallback = "Microsoft JhengHei";
    public const string LatinFallback = "Arial";

    private static readonly string[] EastAsianNameParts =
        ["cjk", "sanstc", "sanssc", "sansjp", "sanskr", "seriftc", "serifsc", "hei", "ming", "song", "kai", "gothic", "mincho", "sourcehan"];

    private readonly HashSet<string> _eastAsianFamilies = new(StringComparer.Ordinal);

    /// <summary>
    /// On Windows missing fonts are replaced. Elsewhere the original names stay, because PowerPoint usually opens the
    /// file on another computer.
    /// </summary>
    public static FontSubstitution ForThisComputer() =>
        new(OperatingSystem.IsWindows() ? InstalledFonts.Current : null);

    /// <summary>Remembers which fonts write Chinese, Japanese or Korean, before the first text is placed.</summary>
    public void Note(string family, string text)
    {
        if (text.Any(CharacterFixer.IsEastAsian))
            _eastAsianFamilies.Add(family);
    }

    public string Resolve(string family, string text)
    {
        if (installed is null)
            return family;
        if (installed.Find(family) is { } name)
            return name;
        return IsEastAsian(family, text) ? EastAsianFallback : LatinFallback;
    }

    private bool IsEastAsian(string family, string text)
    {
        if (_eastAsianFamilies.Contains(family) || text.Any(CharacterFixer.IsEastAsian))
            return true;
        string normalized = FontNameParser.Normalize(family);
        return Array.Exists(EastAsianNameParts, part => normalized.Contains(part, StringComparison.Ordinal));
    }
}
