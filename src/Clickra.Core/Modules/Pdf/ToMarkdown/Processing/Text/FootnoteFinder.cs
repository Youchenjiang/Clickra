using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>A footnote at the end of a page.</summary>
/// <param name="mark">The number or sign that leads to it from the text.</param>
internal sealed class Footnote(string mark, List<TextLine> lines)
{
    public string Mark => mark;
    public List<TextLine> Lines => lines;

    /// <summary>Its number in the whole document, once its mark was found in the text.</summary>
    public int? Number { get; set; }
}

/// <summary>Finds footnotes: small lines at the end of a column that begin with a raised number or a sign.</summary>
internal static class FootnoteFinder
{
    private const double Smaller = 0.94;

    private static readonly Regex Sign = new(@"^(?:[*∗†‡§¶]+|\d{1,2}(?=\s*[\p{Lu}\p{Lo}h]))", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Takes the footnotes out of the blocks of a page.</summary>
    public static List<Footnote> Take(PageLayout page, double bodySize)
    {
        bool isFirstPage = page.Objects.Number == 1;
        var notes = new List<Footnote>();
        foreach (IGrouping<int, PageBlock> column in page.Blocks.GroupBy(block => block.Column).ToList())
        {
            List<LineBlock> end = FindSmallEnd(column, bodySize);
            int first = end.FindIndex(block => ReadMark(block.Line) is not null);
            // On the first page the name of the conference or the license often stands there without a mark.
            bool isBelowText = end.Count > 0 && column.Any(block => block is LineBlock line && line.Line.Size > Smaller * bodySize);
            if (first < 0 && isFirstPage && isBelowText) first = 0;
            if (first < 0 || !IsApart(end[first].Line, page)) continue;
            foreach (LineBlock block in end.Skip(first))
            {
                string? mark = ReadMark(block.Line);
                if (mark is not null || ReferenceEquals(block, end[first])) notes.Add(new Footnote(mark ?? "", []));
                notes[^1].Lines.Add(block.Line);
                page.Blocks.Remove(block);
            }
        }
        return notes;
    }

    /// <summary>The small lines at the end of a column.</summary>
    private static List<LineBlock> FindSmallEnd(IEnumerable<PageBlock> column, double bodySize)
    {
        List<LineBlock> end = [];
        foreach (PageBlock block in column.OrderByDescending(block => block.Bounds.Bottom))
        {
            if (block is not LineBlock line || line.Line.Size > Smaller * bodySize) break;
            end.Insert(0, line);
        }
        return end;
    }

    /// <summary>A footnote stands in the lower half of the page with nothing but other ones below it.</summary>
    private static bool IsApart(TextLine line, PageLayout page) => line.Bounds.Top > page.Objects.Height / 2;

    private static string? ReadMark(TextLine line)
    {
        List<Glyph> raised = line.Glyphs.TakeWhile(glyph => glyph.Script == ScriptPosition.Raised).ToList();
        if (raised.Count > 0 && raised.Count < line.Glyphs.Count) return string.Concat(raised.Select(glyph => glyph.Text));
        Match match = Sign.Match(line.Text);
        return match.Success && !char.IsDigit(match.Value[0]) ? match.Value : null;
    }

    /// <summary>The lines of a note without its mark.</summary>
    public static List<TextLine> RemoveMark(Footnote note)
    {
        List<Glyph> rest = note.Lines[0].Glyphs.Skip(note.Mark.Length).ToList();
        if (rest.Count == 0) return note.Lines.Skip(1).ToList();
        return [new TextLine(rest) { Column = note.Lines[0].Column }, .. note.Lines.Skip(1)];
    }
}
