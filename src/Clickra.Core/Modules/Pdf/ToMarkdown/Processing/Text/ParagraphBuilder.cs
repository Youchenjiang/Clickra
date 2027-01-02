using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>Finds where paragraphs begin from indents, gaps, short lines and changes of the letters.</summary>
internal sealed class ParagraphBuilder(DocumentStyle style)
{
    private const double Indent = 0.6;
    private const double LargestIndent = 5;
    private const double SameSize = 0.06;
    private const double ExtraGap = 0.18;
    private const double SmallGap = 0.1;
    private const double WidestStep = 1.7;
    private const int LinesOfDropCapital = 5;
    private const int StepRange = 5;
    private const int FewestSteps = 4;
    private const double VeryShort = 0.3;
    private const double SameCenter = 2.5;
    private const int ShortestSentence = 25;
    private const double Smaller = 0.94;
    private const double SameEnd = 1.5;

    /// <summary>A line of a table of contents: dots and the number of a page.</summary>
    public static readonly Regex EndOfEntry = new(@"(?:[.⋯…·]\s?){4,}\s*\d+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Puts the lines of one stretch of text into paragraphs.</summary>
    public List<Paragraph> Build(List<TextLine> lines)
    {
        var paragraphs = new List<Paragraph>();
        for (int i = 0; i < lines.Count; i++)
        {
            (double left, double right) = FindEdges(lines, i);
            TextLine? next = i + 1 < lines.Count ? lines[i + 1] : null;
            if (paragraphs.Count > 0 && !IsStart(paragraphs[^1], lines[i], next, left, right, FindStep(lines, i)) && !IsNextHeading(paragraphs[^1], lines[i], lines))
            {
                paragraphs[^1].Lines.Add(lines[i]);
                paragraphs[^1].Right = Math.Max(paragraphs[^1].Right, right);
            }
            else
            {
                paragraphs.Add(new Paragraph(lines[i], left, right));
            }
        }
        return paragraphs;
    }

    /// <summary>Two headings in a row look like one with two lines, but a line that breaks is as long as the text below.</summary>
    private static bool IsNextHeading(Paragraph paragraph, TextLine line, List<TextLine> lines) =>
        line.IsBold && paragraph.Lines.TrueForAll(other => other.IsBold) && Math.Abs(line.Bounds.Left - paragraph.Last.Bounds.Left) < 1
        && EndsEarly(paragraph.Last, line, lines.Max(other => other.Bounds.Right));

    /// <summary>From where to where the lines around this one reach.</summary>
    private static (double Left, double Right) FindEdges(List<TextLine> lines, int index)
    {
        double left = lines[index].Bounds.Left, right = lines[index].Bounds.Right, size = lines[index].Size;
        foreach (int step in (int[])[-1, 1])
        {
            for (int i = index + step; i >= 0 && i < lines.Count && Math.Abs(i - index) <= 12; i += step)
            {
                if (Math.Abs(lines[i].Size - size) > SameSize * size || Math.Abs(lines[i].Baseline - lines[i - step].Baseline) > 3 * size) break;
                left = Math.Min(left, lines[i].Bounds.Left);
                right = Math.Max(right, lines[i].Bounds.Right);
            }
        }
        return (left, right);
    }

    /// <summary>The distance between lines here. A column of notes can be set wider than other text of the same size.</summary>
    private double FindStep(List<TextLine> lines, int index)
    {
        double size = lines[index].Size;
        var steps = new List<double>();
        for (int i = Math.Max(1, index - StepRange); i < Math.Min(lines.Count, index + StepRange); i++)
        {
            double step = lines[i].Baseline - lines[i - 1].Baseline;
            if (Math.Abs(lines[i].Size - size) < SameSize * size && Math.Abs(lines[i - 1].Size - size) < SameSize * size && step > 0.8 * size && step < WidestStep * size) steps.Add(step);
        }
        return steps.Count < FewestSteps ? style.LineStep(size) : TextLine.Median(steps);
    }

    private bool IsStart(Paragraph paragraph, TextLine line, TextLine? next, double left, double right, double usual)
    {
        TextLine last = paragraph.Last;
        double size = Math.Max(line.Size, last.Size), step = line.Baseline - last.Baseline;
        // Some notes have lines farther apart than others of their size, but a sentence that goes on shows that they belong together.
        bool isSentence = char.IsLower(line.Text[0]) && !IsFinished(last) && step < WidestStep * size && Math.Abs(line.Bounds.Left - last.Bounds.Left) < 1;
        if (!HasSameLook(paragraph, line) || step > usual + ExtraGap * size && !isSentence) return true;
        if (ListMark.Read(line) is { } mark && StartsItem(paragraph, line, mark)) return true;
        if (DocumentStyle.StartsNumberedPart(line)) return true;
        if (GoesOnWithHeading(paragraph, line) || IsCentered(paragraph, line, left, right) || GoesOn(last, line, paragraph.Right)) return false;

        // The lines beside a large first letter are indented by it.
        if (paragraph.First.Glyphs[0].IsDropCapital && paragraph.Lines.Count < LinesOfDropCapital) return false;
        return StartsByPlace(paragraph, line, next, size, step > usual + SmallGap * size);
    }

    /// <summary>The second or third line of a numbered heading.</summary>
    private static bool GoesOnWithHeading(Paragraph paragraph, TextLine line) =>
        paragraph.Lines.TrueForAll(other => other.IsBold) && line.IsBold && DocumentStyle.StartsNumberedPart(paragraph.First) && paragraph.Lines.Count < 3
        && line.Bounds.Left > paragraph.Last.Bounds.Left - 1;

    /// <summary>Tells from the left edge of a line and from the room in the one above whether a paragraph begins.</summary>
    private bool StartsByPlace(Paragraph paragraph, TextLine line, TextLine? next, double size, bool hasGap)
    {
        TextLine last = paragraph.Last;
        double shift = line.Bounds.Left - last.Bounds.Left;
        bool isSecond = paragraph.Lines.Count == 1;
        if (shift > Indent * size)
        {
            bool hangs = isSecond && (paragraph.Mark is not null || next is not null && Math.Abs(next.Bounds.Left - line.Bounds.Left) < Indent * size && style.HasHangingLines(line, next, last));
            return (!hangs || EndsEarly(last, line, paragraph.Right)) && shift < LargestIndent * size;
        }
        if (isSecond && paragraph.Mark is not null && line.Bounds.Left < last.Bounds.Left + Indent * size)
        {
            // Some lists go on below the mark; then only the end of a sentence tells that the list is over.
            return IsFinished(last) || hasGap || EndsEarly(last, line, paragraph.Right);
        }
        if (shift < -Indent * size) return !isSecond || paragraph.Mark is not null && !paragraph.Mark.IsLabel && line.Bounds.Left < paragraph.First.Bounds.Left - Indent * size;
        return EndsEarly(last, line, paragraph.Right);
    }

    /// <summary>Headings, captions and text have letters of their own. Small capitals and formulas change only a part of a line.</summary>
    private static bool HasSameLook(Paragraph paragraph, TextLine line)
    {
        TextLine last = paragraph.Last;
        if (Math.Abs(last.Size - line.Size) > SameSize * last.Size && !IsMixed(last) && !IsMixed(line)) return false;
        bool isWholeBold = paragraph.Lines.TrueForAll(other => other.IsBold);
        return line.IsBold ? isWholeBold : !isWholeBold || !paragraph.Lines.TrueForAll(other => other.Glyphs.TrueForAll(glyph => glyph.IsBold || glyph.IsFormula));
    }

    private static bool IsMixed(TextLine line)
    {
        double largest = line.Glyphs.Max(glyph => glyph.Size);
        return largest > line.Size * (1 + SameSize) || line.FormulaShare > 0.4;
    }

    private bool StartsItem(Paragraph paragraph, TextLine line, ListMark mark)
    {
        // "(a)" and "[3]" stand in the middle of sentences as well.
        if (mark.IsLabel) return style.IsInReferences || paragraph.Mark is { IsLabel: true } || line.Text[0] != '[' && IsFinished(paragraph.Last);
        if (mark.Number is null) return true;
        // "in 2019." can begin any line; an item stands where the item before it stood or after a finished sentence.
        if (paragraph.Mark?.Number == mark.Number - 1) return true;
        return mark.Number <= 1 && paragraph.Text[^1] is ':' or '：' or '.' or '。' or ';' && Math.Abs(line.Bounds.Left - paragraph.Last.Bounds.Left) > 0.1;
    }

    private static bool IsCentered(Paragraph paragraph, TextLine line, double left, double right)
    {
        bool isInMiddle = Math.Abs(line.Bounds.CenterX - paragraph.Last.Bounds.CenterX) < SameCenter;
        bool isIndented = Math.Min(line.Bounds.Left, paragraph.Last.Bounds.Left) > Math.Min(left, paragraph.Left) + Indent * line.Size
            || Math.Abs(line.Bounds.Width - paragraph.Last.Bounds.Width) > 2 * line.Size;
        return isInMiddle && isIndented && (paragraph.Lines.Count > 1 || Math.Abs(line.Bounds.Left - paragraph.Last.Bounds.Left) > Indent * line.Size) && right > 0;
    }

    /// <summary>The first word of this line would have had room at the end of the last one.</summary>
    private static bool EndsEarly(TextLine last, TextLine line, double right)
    {
        double room = right - last.Bounds.Right;
        double word = line.Bounds.Width;
        for (int i = 1; i < line.Glyphs.Count; i++)
        {
            bool isEnd = WordSpacing.HasSpace(line.Glyphs[i - 1], line.Glyphs[i]) || WordSpacing.IsWide(line.Glyphs[i - 1]);
            if (!isEnd) continue;
            word = line.Glyphs[i - 1].Right - line.Bounds.Left;
            break;
        }
        if (EndOfEntry.IsMatch(last.Text)) return true;
        bool isCutWord = last.Text.Length > 1 && last.Text[^1] == '-' && char.IsLetter(last.Text[^2]) && char.IsLower(line.Text[0]);
        if (isCutWord) return false;
        bool hasRoom = room > word + 1.2 * line.Size;
        // Chinese lines can end after any sign, so they are all equally long.
        if (hasRoom && WordSpacing.IsWide(last.Glyphs[^1]) && WordSpacing.IsWide(line.Glyphs[0])) return true;
        bool isFinished = IsFinished(last) || last.Text[^1] is ')' or '"' or '”';
        return hasRoom && (isFinished || room > VeryShort * (right - last.Bounds.Left));
    }

    /// <summary>A full line without the end of a sentence, and a small letter below it, are one sentence, wherever the two lines begin.</summary>
    private static bool GoesOn(TextLine last, TextLine line, double right) =>
        char.IsLower(line.Text[0]) && last.Text.Length > ShortestSentence && !IsFinished(last)
        // Beside a figure all lines are shorter than those above.
        && (!EndsEarly(last, line, right) || Math.Abs(last.Bounds.Right - line.Bounds.Right) < SameEnd * line.Size);

    private static bool IsFinished(TextLine line) => line.Text[^1] is '.' or '。' or '!' or '?' or '！' or '？' or ':' or '：';

    /// <summary>Whether a sentence is open at the end of a column and this is only a note below it, such as the copyright or the address of a figure.</summary>
    public bool IsNoteBelow(Paragraph before, Paragraph note) =>
        !IsFinished(before.Last) && !style.IsHeading(before) && note.First.Size < Smaller * style.BodySize && note.First.Size < Smaller * before.Last.Size && !style.IsHeading(note);

    /// <summary>Whether text at the top of a column or page goes on with the last paragraph of the one before.</summary>
    public bool Continues(Paragraph before, Paragraph after)
    {
        TextLine last = before.Last, first = after.First;
        if (after.Mark is not null || !HasSameLook(before, first) || style.IsHeading(before) || style.IsHeading(after)) return false;
        bool isIndented = after.Lines.Count > 1 && first.Bounds.Left > after.Lines[1].Bounds.Left + Indent * first.Size;
        if (isIndented && before.Mark is null) return false;
        if (!IsFinished(last)) return true;
        bool isFull = last.Bounds.Right > before.Right - 1.5 * last.Size;
        return isFull && style.IndentsParagraphs;
    }
}
