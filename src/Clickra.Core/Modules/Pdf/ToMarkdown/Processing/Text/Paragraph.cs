using System.Globalization;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>Lines that belong together.</summary>
internal sealed class Paragraph(TextLine first, double left, double right)
{
    public List<TextLine> Lines { get; } = [first];

    /// <summary>From where to where the text around it reaches.</summary>
    public double Left { get; set; } = left;
    public double Right { get; set; } = right;

    public TextLine First => Lines[0];
    public TextLine Last => Lines[^1];
    public string Text => string.Join(' ', Lines.Select(line => line.Text));
    public ListMark? Mark { get; } = ListMark.Read(first);
}

/// <summary>What a list item begins with.</summary>
/// <param name="Number">The number of the item, or null for a bullet.</param>
/// <param name="Length">How many letters of the line the mark takes.</param>
/// <param name="IsLabel">A letter or a source such as "[3]", which Markdown has no list for.</param>
internal sealed record ListMark(int? Number, int Length, bool IsLabel)
{
    private static readonly Regex Bullet = new(@"^(?:[•◦▪▫■□●○‣∙⋅➢➤✓✔❖◆⁃]|[–—\-*∗·](?=\s))\s*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Numbered = new(@"^\(?(\d{1,3})(?:\)|\.(?!\d)|、|．)\s*(?=\S)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    private static readonly Regex Label = new(@"^(?:\[[\p{L}\d+\-]{1,12}\]|\([a-zA-Z]\)|\([ivx]{1,5}\)|[a-z]\)|[（(][一二三四五六七八九十]+[)）])\s*(?=\S)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static ListMark? Read(TextLine line)
    {
        if (Bullet.Match(line.Text) is { Success: true } bullet) return new ListMark(null, CountLetters(bullet.Value), false);
        if (Numbered.Match(line.Text) is { Success: true } numbered && int.TryParse(numbered.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            return new ListMark(number, CountLetters(numbered.Value), false);
        return Label.Match(line.Text) is { Success: true } label ? new ListMark(null, CountLetters(label.Value), true) : null;
    }

    private static int CountLetters(string text) => text.Count(letter => !char.IsWhiteSpace(letter));

    /// <summary>The line without the mark.</summary>
    public TextLine? Remove(TextLine line)
    {
        List<Glyph> rest = [];
        int skipped = 0;
        foreach (Glyph glyph in line.Glyphs)
        {
            if (skipped < Length) skipped += glyph.Text.Length;
            else rest.Add(glyph);
        }
        return rest.Count == 0 ? null : new TextLine(rest) { Column = line.Column, Rules = line.Rules };
    }
}
