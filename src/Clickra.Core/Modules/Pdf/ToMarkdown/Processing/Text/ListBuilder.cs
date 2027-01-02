using Clickra.Core.MarkdownText;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>Collects the items of a list and the lists inside them, which are indented more.</summary>
internal sealed class ListBuilder
{
    private const double Deeper = 0.8;

    private sealed class Level(double left, int? start)
    {
        public double Left => left;
        public int? Start { get; } = start;
        public int? Last { get; set; } = start;
        public List<List<IDocumentBlock>> Items { get; } = [];
    }

    private readonly List<Level> _levels = [];
    private double _size;

    public bool IsOpen => _levels.Count > 0;

    /// <summary>Whether an item goes on with the list; otherwise the list has to be closed first.</summary>
    public bool Accepts(Paragraph paragraph, ListMark mark)
    {
        if (_levels.Count == 0) return true;
        double left = paragraph.First.Bounds.Left;
        // The next column has another left edge, so there only the number can say that the list goes on.
        bool isInSameColumn = Math.Abs(left - _levels[^1].Left) < 10 * _size;
        if (!isInSameColumn) return _levels.Count == 1 && Follows(_levels[0], mark);
        if (left > _levels[^1].Left + Deeper * _size) return true;
        Level? same = _levels.FindLast(level => left > level.Left - Deeper * _size);
        return same is not null && Follows(same, mark);
    }

    private static bool Follows(Level level, ListMark mark) => level.Start is null ? mark.Number is null : mark.Number == level.Last + 1;

    public void Add(Paragraph paragraph, ListMark mark, IDocumentBlock content)
    {
        double left = paragraph.First.Bounds.Left;
        if (_levels.Count == 0) _size = paragraph.First.Size;
        bool isInSameColumn = _levels.Count > 0 && Math.Abs(left - _levels[^1].Left) < 10 * _size;
        while (isInSameColumn && _levels.Count > 1 && left < _levels[^1].Left - Deeper * _size) CloseDeepest();
        bool isDeeper = _levels.Count == 0 || isInSameColumn && left > _levels[^1].Left + Deeper * _size;
        if (isDeeper) _levels.Add(new Level(left, mark.Number));
        _levels[^1].Last = mark.Number;
        _levels[^1].Items.Add([content]);
    }

    public ListPart? Close()
    {
        if (_levels.Count == 0) return null;
        while (_levels.Count > 1) CloseDeepest();
        var part = new ListPart(_levels[0].Start, _levels[0].Items);
        _levels.Clear();
        return part;
    }

    private void CloseDeepest()
    {
        Level deepest = _levels[^1];
        _levels.RemoveAt(_levels.Count - 1);
        _levels[^1].Items[^1].Add(new ListPart(deepest.Start, deepest.Items));
    }
}
