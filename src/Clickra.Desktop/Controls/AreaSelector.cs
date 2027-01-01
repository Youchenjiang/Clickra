using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Clickra.Core.Rendering;

namespace Clickra.Desktop.Controls;

/// <summary>
/// A picture with a frame around the part to keep. Drag an edge or a corner to resize the frame, inside it to move
/// it, anywhere else to draw a new one. Arrow keys move the frame, with Shift they resize it, with Ctrl (⌘ on a Mac)
/// in larger steps. It knows nothing about files, so a page of a PDF can be shown the same way.
/// </summary>
public sealed class AreaSelector : Control
{
    public static readonly StyledProperty<IImage?> PictureProperty =
        AvaloniaProperty.Register<AreaSelector, IImage?>(nameof(Picture));
    public static readonly StyledProperty<double> PictureWidthProperty =
        AvaloniaProperty.Register<AreaSelector, double>(nameof(PictureWidth));
    public static readonly StyledProperty<double> PictureHeightProperty =
        AvaloniaProperty.Register<AreaSelector, double>(nameof(PictureHeight));
    public static readonly StyledProperty<AreaFrame?> FrameProperty =
        AvaloniaProperty.Register<AreaSelector, AreaFrame?>(nameof(Frame), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> RatioProperty =
        AvaloniaProperty.Register<AreaSelector, double>(nameof(Ratio));
    public static readonly StyledProperty<IBrush?> AccentProperty =
        AvaloniaProperty.Register<AreaSelector, IBrush?>(nameof(Accent));

    /// <summary>Room around the picture, so a handle on its edge can be seen and held.</summary>
    private const double Margins = 10;
    private const double HandleSize = 11;
    private const double Reach = 12;
    private const double ShortestDrag = 5;
    private const double LargeStep = 20;

    private static readonly IBrush Shade = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)).ToImmutable();
    private static readonly IPen Outline = new Pen(Brushes.White, 2).ToImmutable();
    private static readonly IPen OutlineEdge = new Pen(new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), 4).ToImmutable();
    private static readonly IPen Thirds = new Pen(new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)), 1).ToImmutable();

    private static readonly AreaEdges[] Handles =
    [
        AreaEdges.Left | AreaEdges.Top, AreaEdges.Top, AreaEdges.Right | AreaEdges.Top, AreaEdges.Right,
        AreaEdges.Right | AreaEdges.Bottom, AreaEdges.Bottom, AreaEdges.Left | AreaEdges.Bottom, AreaEdges.Left,
    ];

    private enum Dragging { Nothing, Edges, Frame, NewFrame }

    private Dragging _dragging;
    private AreaEdges _edges;
    private Point _start;
    private AreaFrame? _before;
    private StandardCursorType? _cursor;

    static AreaSelector()
    {
        FocusableProperty.OverrideDefaultValue<AreaSelector>(true);
        AffectsRender<AreaSelector>(
            PictureProperty, PictureWidthProperty, PictureHeightProperty, FrameProperty, AccentProperty, IsFocusedProperty);
    }

    public IImage? Picture { get => GetValue(PictureProperty); set => SetValue(PictureProperty, value); }
    public double PictureWidth { get => GetValue(PictureWidthProperty); set => SetValue(PictureWidthProperty, value); }
    public double PictureHeight { get => GetValue(PictureHeightProperty); set => SetValue(PictureHeightProperty, value); }

    /// <summary>In units of the picture; null while everything is kept.</summary>
    public AreaFrame? Frame { get => GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    /// <summary>Width ÷ height the frame keeps, or 0 for any shape.</summary>
    public double Ratio { get => GetValue(RatioProperty); set => SetValue(RatioProperty, value); }
    public IBrush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    private double? Shape => Ratio > 0 ? Ratio : null;
    private bool HasPicture => Picture is not null && PictureWidth > 0 && PictureHeight > 0;
    private AreaFrame Shown => Frame ?? AreaFrame.Whole(PictureWidth, PictureHeight);

    // ----- between the screen and the picture -----
    /// <summary>Where the picture is drawn: as large as fits, in the middle.</summary>
    public Rect PictureBounds
    {
        get
        {
            double width = Math.Max(1, Bounds.Width - 2 * Margins), height = Math.Max(1, Bounds.Height - 2 * Margins);
            double scale = Math.Min(width / PictureWidth, height / PictureHeight);
            var size = new Size(PictureWidth * scale, PictureHeight * scale);
            return new Rect(new Point((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2), size);
        }
    }

    private Point ToPicture(Point point)
    {
        Rect bounds = PictureBounds;
        return new Point(
            (point.X - bounds.X) * PictureWidth / bounds.Width,
            (point.Y - bounds.Y) * PictureHeight / bounds.Height);
    }

    private Rect ToScreen(AreaFrame frame)
    {
        Rect bounds = PictureBounds;
        double scale = bounds.Width / PictureWidth;
        return new Rect(
            new Point(bounds.X + frame.Left * scale, bounds.Y + frame.Top * scale),
            new Point(bounds.X + frame.Right * scale, bounds.Y + frame.Bottom * scale));
    }

    // ----- drawing -----
    public override void Render(DrawingContext context)
    {
        // A transparent surface, so the room around the picture takes the pointer as well.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (!HasPicture || Picture is not { } picture) return;

        Rect bounds = PictureBounds;
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality }))
            context.DrawImage(picture, bounds);

        Rect frame = ToScreen(Shown);
        if (Frame is not null) DrawShade(context, bounds, frame);
        context.DrawRectangle(OutlineEdge, frame);
        context.DrawRectangle(Outline, frame);
        if (Frame is not null) DrawThirds(context, frame);
        IBrush accent = Accent ?? Brushes.DodgerBlue;
        var border = new Pen(accent, IsFocused ? 3 : 1.5);
        foreach (AreaEdges handle in Handles)
        {
            Point center = PlaceOf(handle, frame);
            context.DrawRectangle(Brushes.White, border, new Rect(
                center.X - HandleSize / 2, center.Y - HandleSize / 2, HandleSize, HandleSize), 2, 2);
        }
    }

    private static void DrawShade(DrawingContext context, Rect all, Rect keep)
    {
        context.FillRectangle(Shade, new Rect(all.TopLeft, new Point(all.Right, keep.Top)));
        context.FillRectangle(Shade, new Rect(new Point(all.Left, keep.Bottom), all.BottomRight));
        context.FillRectangle(Shade, new Rect(new Point(all.Left, keep.Top), keep.BottomLeft));
        context.FillRectangle(Shade, new Rect(keep.TopRight, new Point(all.Right, keep.Bottom)));
    }

    private static void DrawThirds(DrawingContext context, Rect frame)
    {
        for (int part = 1; part < 3; part++)
        {
            double x = frame.X + frame.Width * part / 3, y = frame.Y + frame.Height * part / 3;
            context.DrawLine(Thirds, new Point(x, frame.Top), new Point(x, frame.Bottom));
            context.DrawLine(Thirds, new Point(frame.Left, y), new Point(frame.Right, y));
        }
    }

    private static Point PlaceOf(AreaEdges edges, Rect frame)
    {
        double x = frame.Center.X, y = frame.Center.Y;
        if (edges.HasFlag(AreaEdges.Left)) x = frame.Left;
        if (edges.HasFlag(AreaEdges.Right)) x = frame.Right;
        if (edges.HasFlag(AreaEdges.Top)) y = frame.Top;
        if (edges.HasFlag(AreaEdges.Bottom)) y = frame.Bottom;
        return new Point(x, y);
    }

    // ----- pointer -----
    /// <summary>The edges close enough to hold. A small frame keeps room in its middle to be moved.</summary>
    private AreaEdges FindEdges(Point point)
    {
        Rect frame = ToScreen(Shown);
        if (!frame.Inflate(Reach).Contains(point)) return AreaEdges.None;

        double acrossReach = Math.Min(Reach, frame.Width / 4), downReach = Math.Min(Reach, frame.Height / 4);
        AreaEdges edges = AreaEdges.None;
        if (point.X <= frame.Left + acrossReach) edges |= AreaEdges.Left;
        else if (point.X >= frame.Right - acrossReach) edges |= AreaEdges.Right;
        if (point.Y <= frame.Top + downReach) edges |= AreaEdges.Top;
        else if (point.Y >= frame.Bottom - downReach) edges |= AreaEdges.Bottom;
        return edges;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!HasPicture || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        Focus();
        _start = e.GetPosition(this);
        _before = Frame;
        _edges = FindEdges(_start);
        if (_edges != AreaEdges.None) _dragging = Dragging.Edges;
        else _dragging = Frame is { } frame && ToScreen(frame).Contains(_start) ? Dragging.Frame : Dragging.NewFrame;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!HasPicture) return;
        Point at = e.GetPosition(this);
        if (_dragging == Dragging.Nothing)
        {
            ShowCursor(at);
            return;
        }

        Point from = ToPicture(_start), to = ToPicture(at);
        AreaFrame before = _before ?? AreaFrame.Whole(PictureWidth, PictureHeight);
        bool isClick = Math.Abs(at.X - _start.X) < ShortestDrag && Math.Abs(at.Y - _start.Y) < ShortestDrag;
        SetCurrentValue(FrameProperty, _dragging switch
        {
            Dragging.Edges => before.Resize(_edges, to.X, to.Y, Shape, PictureWidth, PictureHeight),
            Dragging.Frame => before.Move(to.X - from.X, to.Y - from.Y, PictureWidth, PictureHeight),
            _ when isClick => _before,
            _ => AreaFrame.Draw(from.X, from.Y, to.X, to.Y, Shape, PictureWidth, PictureHeight),
        });
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = Dragging.Nothing;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragging = Dragging.Nothing;
    }

    private void ShowCursor(Point at)
    {
        StandardCursorType type = FindEdges(at) switch
        {
            AreaEdges.Left or AreaEdges.Right => StandardCursorType.SizeWestEast,
            AreaEdges.Top or AreaEdges.Bottom => StandardCursorType.SizeNorthSouth,
            AreaEdges.Left | AreaEdges.Top => StandardCursorType.TopLeftCorner,
            AreaEdges.Right | AreaEdges.Top => StandardCursorType.TopRightCorner,
            AreaEdges.Left | AreaEdges.Bottom => StandardCursorType.BottomLeftCorner,
            AreaEdges.Right | AreaEdges.Bottom => StandardCursorType.BottomRightCorner,
            _ when Frame is { } frame && ToScreen(frame).Contains(at) => StandardCursorType.SizeAll,
            _ => StandardCursorType.Cross,
        };
        if (type == _cursor) return;
        _cursor = type;
        Cursor = new Cursor(type);
    }

    // ----- keyboard -----
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        (int x, int y) = e.Key switch
        {
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            _ => (0, 0),
        };
        if (!HasPicture || (x == 0 && y == 0)) return;

        double step = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0 ? LargeStep : 1;
        AreaFrame frame = Shown;
        AreaEdges side = x != 0 ? AreaEdges.Right : AreaEdges.Bottom;
        AreaFrame changed = e.KeyModifiers.HasFlag(KeyModifiers.Shift)
            ? frame.Resize(side, frame.Right + x * step, frame.Bottom + y * step, Shape, PictureWidth, PictureHeight)
            : frame.Move(x * step, y * step, PictureWidth, PictureHeight);
        SetCurrentValue(FrameProperty, changed);
        e.Handled = true;
    }
}
