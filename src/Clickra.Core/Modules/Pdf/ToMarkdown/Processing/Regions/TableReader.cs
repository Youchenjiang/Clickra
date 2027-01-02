using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>Reads the cells of a table, or says that they are too complex for Markdown, which has no joined cells.</summary>
internal sealed class TableReader
{
    private const double WordGap = 0.65;
    private const double NarrowStripe = 0.45;
    private const double NarrowCellGap = 0.38;
    private const int RowsForNarrowStripe = 5;
    private const double MostCrossing = 0.1;
    private const double LeastFilled = 0.35;
    private const double LeastFilledAlone = 0.5;
    private const int LongestCells = 90;
    private const double SameEdge = 1.5;

    private readonly Box _area;
    private readonly List<Rule> _level;
    private readonly List<Rule> _upright;
    private readonly List<Row> _rows;

    /// <summary>Text of a cell that stands on one line.</summary>
    private sealed record Piece(TextLine Line)
    {
        public double Left => Line.Bounds.Left;
        public double Right => Line.Bounds.Right;
    }

    private sealed class Row(double baseline, double size, List<Piece> pieces)
    {
        public double Baseline => baseline;
        public double Size => size;
        public List<Piece> Pieces => pieces;
        public bool IsHeader { get; set; }
    }

    private TableReader(Box area, PageObjects page)
    {
        _area = area;
        _level = page.Rules.Where(rule => rule.IsHorizontal && area.Grow(1, 1).Overlaps(rule.Box.Grow(0, 0.1))).OrderBy(rule => rule.Position).ToList();
        _upright = page.Rules.Where(rule => !rule.IsHorizontal && area.Grow(1, 1).Overlaps(rule.Box.Grow(0.1, 0))).ToList();
        _rows = ReadRows(page.Glyphs.FindAll(glyph => area.HoldsCenterOf(glyph.Bounds)));
    }

    public static TableBlock? Read(Box area, PageObjects page, Caption? caption, Box bounds, int column)
    {
        if (page.Pictures.Exists(picture => picture.Box.Overlaps(area))) return null;
        return new TableReader(area, page).Read(caption, bounds, column);
    }

    private TableBlock? Read(Caption? caption, Box bounds, int column)
    {
        if (_rows.Count < 2 || HasFraction()) return null;
        MarkHeader();
        List<double> separators = FindSeparators();
        foreach (Row row in _rows) SplitAtSeparators(row, separators);
        if (separators.Count == 0 || CountCrossing(separators) > MostCrossing) return null;

        List<List<List<TextLine>>> cells = [];
        List<List<TextLine>> header = CreateRow(separators.Count + 1);
        foreach (Row row in _rows.Where(row => row.IsHeader)) AddHeaderRow(row, separators, header);
        cells.Add(header);
        AddBody(separators, cells);
        RemoveEmptyColumns(cells);
        if (cells.Count < 2 || cells[0].Count < 2 || !LooksLikeTable(cells, caption is null ? LeastFilledAlone : LeastFilled)) return null;
        var alignments = new List<ColumnAlignment>();
        for (int i = 0; i < cells[0].Count; i++) alignments.Add(FindAlignment(cells, i));
        return new TableBlock(cells, alignments, caption, bounds, column);
    }

    private bool HasFraction() => _level.Exists(rule => rule.Length < 1.2 * _rows[0].Size && rule.Position > _rows[0].Baseline);

    private static List<List<TextLine>> CreateRow(int count) => Enumerable.Range(0, count).Select(_ => new List<TextLine>()).ToList();

    private List<Row> ReadRows(List<Glyph> glyphs)
    {
        var rows = new List<Row>();
        foreach (List<TextLine> line in TableFinder.GroupRows(LineBuilder.Build(glyphs, Columns.One(_area.Right))))
        {
            List<Piece> pieces = [.. line.SelectMany(SplitAtGaps)];
            rows.Add(new Row(line[0].Baseline, line.Max(part => part.Size), pieces));
        }
        return rows;
    }

    private IEnumerable<Piece> SplitAtGaps(TextLine line)
    {
        var part = new List<Glyph>();
        double right = line.Bounds.Left;
        foreach (Glyph glyph in line.Glyphs)
        {
            bool isDivided = part.Count > 0 && _upright.Exists(rule =>
                rule.Position >= right - 1 && rule.Position <= glyph.Left + 1 && rule.Start < line.Baseline && rule.End > line.Baseline - line.Size / 2);
            if (part.Count > 0 && (isDivided || glyph.Left - right > WordGap * line.Size))
            {
                yield return new Piece(new TextLine(part));
                part = [];
            }
            part.Add(glyph);
            right = Math.Max(right, glyph.Right);
        }
        if (part.Count > 0) yield return new Piece(new TextLine(part));
    }

    /// <summary>The header ends at the first line that is as wide as the table and has text above it.</summary>
    private void MarkHeader()
    {
        double end = double.MinValue;
        foreach (double position in _level.Select(rule => rule.Position))
        {
            bool isWide = WidthAt(position) > 0.9 * _area.Width;
            if (!isWide || position < _rows[0].Baseline - _rows[0].Size / 4 || position > _rows[^1].Baseline - _rows[^1].Size / 2) continue;
            end = position;
            break;
        }
        foreach (Row row in _rows) row.IsHeader = row.Baseline < end;
        if (!_rows.Exists(row => row.IsHeader)) _rows[0].IsHeader = true;
    }

    private double WidthAt(double position) => _level.Where(rule => Math.Abs(rule.Position - position) < 1).Sum(rule => rule.Length);

    /// <summary>The middle of each upright stripe without text, and the upright lines.</summary>
    private List<double> FindSeparators()
    {
        List<Row> body = _rows.FindAll(row => !row.IsHeader && row.Pieces.Count > 1);
        if (body.Count == 0) body = _rows.FindAll(row => row.Pieces.Count > 1);
        var separators = new List<double>();
        if (body.Count == 0) return separators;
        double size = TextLine.Median(body.Select(row => row.Size));
        double smallest = (body.Count >= RowsForNarrowStripe ? NarrowStripe : WordGap) * size;

        List<Box> texts = body.SelectMany(row => row.Pieces).Select(piece => piece.Line.Bounds).OrderBy(box => box.Left).ToList();
        double right = texts[0].Right;
        foreach (Box text in texts)
        {
            if (text.Left - right >= smallest) separators.Add(FindRuleBetween(right, text.Left) ?? (right + text.Left) / 2);
            right = Math.Max(right, text.Right);
        }
        foreach (IGrouping<int, Rule> group in _upright.GroupBy(rule => (int)Math.Round(rule.Position / 3)))
        {
            double position = group.First().Position;
            bool isInside = position > _area.Left + 3 && position < _area.Right - 3;
            bool isNew = !separators.Exists(other => Math.Abs(other - position) < size || !texts.Exists(text => text.CenterX > Math.Min(other, position) && text.CenterX < Math.Max(other, position)));
            if (isInside && isNew && group.Sum(rule => rule.Length) > 0.4 * _area.Height) separators.Add(position);
        }
        separators.Sort();
        return separators;
    }

    /// <summary>Cells that nearly touch look like one; the columns found from other rows tell them apart.</summary>
    private static void SplitAtSeparators(Row row, List<double> separators)
    {
        int i = 0;
        while (i < row.Pieces.Count)
        {
            List<Glyph> glyphs = row.Pieces[i].Line.Glyphs;
            double size = row.Pieces[i].Line.Size;
            int cut = -1;
            double widest = NarrowCellGap * size;
            for (int j = 1; j < glyphs.Count; j++)
            {
                double left = glyphs.Take(j).Max(glyph => glyph.Right), gap = glyphs[j].Left - left;
                if (gap <= widest || !separators.Exists(separator => separator > left - size && separator < glyphs[j].Left + size)) continue;
                (cut, widest) = (j, gap);
            }
            if (cut < 0)
            {
                i++;
                continue;
            }
            row.Pieces[i] = new Piece(new TextLine(glyphs.GetRange(0, cut)));
            row.Pieces.Insert(i + 1, new Piece(new TextLine(glyphs.GetRange(cut, glyphs.Count - cut))));
        }
    }

    private double? FindRuleBetween(double left, double right) =>
        _upright.Find(rule => rule.Position > left - 1 && rule.Position < right + 1)?.Position;

    private double CountCrossing(List<double> separators)
    {
        int all = 0, crossing = 0;
        foreach (Row row in _rows.Where(row => !row.IsHeader && row.Pieces.Count > 1))
        {
            foreach (Piece piece in row.Pieces)
            {
                all++;
                if (separators.Exists(separator => piece.Left < separator - SameEdge && piece.Right > separator + SameEdge)) crossing++;
            }
        }
        return all == 0 ? 1 : (double)crossing / all;
    }

    /// <summary>A title over several columns is put into each of them, as Markdown can't join cells.</summary>
    private void AddHeaderRow(Row row, List<double> separators, List<List<TextLine>> header)
    {
        for (int i = 0; i < row.Pieces.Count; i++)
        {
            Piece piece = row.Pieces[i];
            (double left, double right) = (piece.Left, piece.Right);
            Rule? under = _level.Find(rule => rule.Position > row.Baseline && rule.Position < row.Baseline + 1.2 * row.Size
                && rule.Length < 0.9 * _area.Width && rule.Start < piece.Line.Bounds.CenterX && rule.End > piece.Line.Bounds.CenterX);
            if (under is not null) (left, right) = (Math.Min(left, under.Start), Math.Max(right, under.End));
            (int first, int last) = (FindColumn(left + 2 * SameEdge, separators), FindColumn(right - 2 * SameEdge, separators));
            if (under is null && first != last && !CoversSeveral(piece, first, last, separators)) first = last = FindColumn(piece.Line.Bounds.CenterX, separators);
            (first, last) = StopAtUprightLines(row, FindColumn(piece.Line.Bounds.CenterX, separators), first, last, separators);
            for (int index = first; index <= last; index++) header[index].Add(piece.Line);
        }
    }

    private (int First, int Last) StopAtUprightLines(Row row, int center, int first, int last, List<double> separators)
    {
        bool IsClosed(double separator) => _upright.Exists(rule =>
            Math.Abs(rule.Position - separator) < SameEdge && rule.Start < row.Baseline - row.Size / 3 && rule.End > row.Baseline - row.Size / 3);
        for (int index = center; index > first; index--)
        {
            if (IsClosed(separators[index - 1])) first = index;
        }
        for (int index = center; index < last; index++)
        {
            if (IsClosed(separators[index])) last = index;
        }
        return (first, last);
    }

    /// <summary>A long title of one narrow column also reaches into the next ones, but not up to the middle of their text.</summary>
    private bool CoversSeveral(Piece piece, int first, int last, List<double> separators)
    {
        int covered = 0;
        for (int index = first; index <= last; index++)
        {
            List<Box> texts = _rows.Where(row => !row.IsHeader).SelectMany(row => row.Pieces).Select(other => other.Line.Bounds)
                .Where(box => FindColumn(box.CenterX, separators) == index).ToList();
            if (texts.Count == 0) continue;
            double center = Box.Around(texts).CenterX;
            if (piece.Left < center && piece.Right > center) covered++;
        }
        return covered > 1;
    }

    private static int FindColumn(double x, List<double> separators)
    {
        int index = separators.FindIndex(separator => x < separator);
        return index < 0 ? separators.Count : index;
    }

    private void AddBody(List<double> separators, List<List<List<TextLine>>> cells)
    {
        List<double> lines = _level.Select(rule => rule.Position).Where(position => WidthAt(position) > 0.9 * _area.Width).ToList();
        Row? last = null;
        foreach (List<Row> group in GroupBetweenLines(lines))
        {
            // Lines between rows of text say what belongs together, unless they only separate parts of the table.
            bool isOneRow = group.Count > 1 && lines.Count > 3 && group.Count(row => row.Pieces.Count > (separators.Count + 1) / 2) <= 1;
            foreach (Row row in group)
            {
                List<List<TextLine>> texts = SplitRow(row, separators);
                bool isFirst = ReferenceEquals(row, group[0]);
                if (!isFirst && (isOneRow || ContinuesRow(last!, row, texts, cells[^1])))
                {
                    for (int i = 0; i < texts.Count; i++) cells[^1][i].AddRange(texts[i]);
                }
                else
                {
                    cells.Add(texts);
                }
                last = row;
            }
        }
    }

    private List<List<Row>> GroupBetweenLines(List<double> lines)
    {
        var groups = new List<List<Row>>();
        foreach (Row row in _rows.Where(row => !row.IsHeader))
        {
            if (groups.Count == 0 || lines.Exists(position => position > groups[^1][^1].Baseline && position < row.Baseline)) groups.Add([]);
            groups[^1].Add(row);
        }
        return groups;
    }

    private static List<List<TextLine>> SplitRow(Row row, List<double> separators)
    {
        List<List<TextLine>> texts = CreateRow(separators.Count + 1);
        foreach (Piece piece in row.Pieces)
        {
            bool isTitle = row.Pieces.Count == 1 && separators.Exists(separator => piece.Left < separator && piece.Right > separator);
            texts[isTitle ? 0 : FindColumn(piece.Line.Bounds.CenterX, separators)].Add(piece.Line);
        }
        return texts;
    }

    /// <summary>A long cell goes on in the next line, where the first cell then stays empty.</summary>
    private static bool ContinuesRow(Row above, Row row, List<List<TextLine>> texts, List<List<TextLine>> before)
    {
        if (texts[0].Count > 0 || row.Baseline - above.Baseline > 1.5 * row.Size) return false;
        for (int i = 1; i < texts.Count; i++)
        {
            if (texts[i].Count == 0) continue;
            if (before[i].Count == 0) return false;
            string end = before[i][^1].Text, start = texts[i][0].Text;
            bool goesOn = end[^1] is '-' or ',' or '，' or '、' or '/' || char.IsLower(start[0]) || WordSpacing.IsWide(start[0]) || start[0] == '(';
            if (!goesOn) return false;
        }
        return true;
    }

    private static void RemoveEmptyColumns(List<List<List<TextLine>>> cells)
    {
        for (int i = cells[0].Count - 1; i >= 0; i--)
        {
            int index = i;
            if (cells.TrueForAll(row => row[index].Count == 0)) cells.ForEach(row => row.RemoveAt(index));
        }
    }

    private static bool LooksLikeTable(List<List<List<TextLine>>> cells, double leastFilled)
    {
        List<List<TextLine>> all = cells.Skip(1).SelectMany(row => row).ToList();
        List<int> lengths = all.Where(cell => cell.Count > 0).Select(cell => cell.Sum(line => line.Text.Length)).ToList();
        if (lengths.Count < leastFilled * all.Count) return false;
        bool isRunningText = lengths.Average() > LongestCells && cells[0].Count == 2 && cells.Count < 4;
        return !isRunningText;
    }

    private static ColumnAlignment FindAlignment(List<List<List<TextLine>>> cells, int index)
    {
        List<Box> boxes = cells.Skip(1).SelectMany(row => row[index]).Select(line => line.Bounds).ToList();
        if (boxes.Count < 2) return ColumnAlignment.None;
        double left = Spread(boxes.ConvertAll(box => box.Left)), right = Spread(boxes.ConvertAll(box => box.Right)), center = Spread(boxes.ConvertAll(box => box.CenterX));
        if (left < SameEdge) return ColumnAlignment.Left;
        if (right < SameEdge) return ColumnAlignment.Right;
        return center < SameEdge ? ColumnAlignment.Center : ColumnAlignment.None;
    }

    private static double Spread(List<double> values) => values.Max() - values.Min();
}
