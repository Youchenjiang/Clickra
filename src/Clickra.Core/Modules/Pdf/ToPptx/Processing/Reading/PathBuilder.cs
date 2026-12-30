using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>Collects the outlines of the path that is being drawn.</summary>
internal sealed class PathBuilder
{
    private readonly List<OutlinePath> _outlines = [];
    private OutlinePath? _current;
    private PointD? _start;

    public PointD? CurrentPoint => _current?.End ?? _start;

    public void MoveTo(PointD point)
    {
        Break();
        _start = point;
    }

    public void LineTo(PointD point) => Current()?.Steps.Add(new OutlineStep(point));

    public void CurveTo(PointD control1, PointD control2, PointD point) =>
        Current()?.Steps.Add(new OutlineStep(point, control1, control2));

    /// <summary>Ends the current outline without closing it.</summary>
    public void Break()
    {
        _current = null;
        _start = null;
    }

    /// <summary>Closes the current outline. Drawing may go on from its start.</summary>
    public void Close()
    {
        if (_current is null)
            return;
        _current.IsClosed = true;
        _start = _current.Start;
        _current = null;
    }

    /// <summary>Hands out the finished outlines and starts over.</summary>
    public IReadOnlyList<OutlinePath> TakeAll()
    {
        OutlinePath[] all = [.. _outlines];
        _outlines.Clear();
        Break();
        return all;
    }

    private OutlinePath? Current()
    {
        if (_current is null && _start is { } start)
        {
            _current = new OutlinePath(start);
            _outlines.Add(_current);
        }
        return _current;
    }
}
