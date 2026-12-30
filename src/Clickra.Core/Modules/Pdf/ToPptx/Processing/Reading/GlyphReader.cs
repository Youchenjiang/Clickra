using Clickra.Core.Modules.Pdf.ToPptx.Processing.Geometry;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Text;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.PdfFonts;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>
/// Turns drawn glyphs into characters. Glyphs that the PDF gives no usable character for take it from the marked
/// text around them, and are otherwise kept as shapes so that nothing disappears.
/// </summary>
internal sealed class GlyphReader(List<PageItem> items, Func<PdfPoint, PointD> toPage)
{
    internal readonly record struct RawGlyph(
        IFont Font, int Code, double Width, TransformationMatrix ToPage, InkColor Color, bool Thickened, ClipArea? Clip);

    private readonly Dictionary<string, FontFace> _faces = new(StringComparer.Ordinal);
    private readonly Dictionary<int, RawGlyph> _unreadable = [];
    private readonly Stack<(string? Text, int Start)> _marked = new();

    public void Add(RawGlyph glyph)
    {
        PointD origin = toPage(glyph.ToPage.Transform(new PdfPoint(0, 0)));
        PointD along = toPage(glyph.ToPage.Transform(new PdfPoint(1, 0))) - origin;
        PointD up = toPage(glyph.ToPage.Transform(new PdfPoint(0, 1))) - origin;
        if (along.Length < 1e-6)
            return;
        PointD direction = along.Unit();
        double size = Math.Abs(direction.Cross(up));
        if (size < 0.5)
            return;

        double advance = along.Length * glyph.Width;
        if (glyph.Clip is { } clip && !clip.Visible.Bounds.Overlaps(Around(origin, direction, advance, size)))
            return;

        FontFace face = ReadFace(glyph.Font);
        bool slanted = Math.Abs(direction.Dot(up)) > 0.15 * size;
        face = face with { Bold = face.Bold || glyph.Thickened, Italic = face.Italic || slanted };
        string text = ReadText(glyph.Font, glyph.Code);
        if (text.Length == 0)
            _unreadable[items.Count] = glyph;
        items.Add(new GlyphItem(items.Count, text, face, origin, direction, advance, size, glyph.Color));
    }

    public void BeginMarkedText(string? actualText) => _marked.Push((actualText, items.Count));

    public void EndMarkedText()
    {
        if (!_marked.TryPop(out var span) || span.Text is null)
            return;
        int[] missing = Enumerable.Range(span.Start, items.Count - span.Start).Where(_unreadable.ContainsKey).ToArray();
        if (missing.Length == 0)
            return;

        string[] characters = span.Text.EnumerateRunes().Select(rune => rune.ToString()).ToArray();
        int count = items.Count - span.Start;
        if (characters.Length == count)
        {
            foreach (int index in missing)
                Replace(index, characters[index - span.Start]);
        }
        else if (missing.Length == count)
        {
            Replace(missing[0], span.Text);
            foreach (int index in missing.Skip(1))
                _unreadable.Remove(index);
        }
    }

    /// <summary>Draws the glyphs that still have no character as shapes.</summary>
    public void Finish()
    {
        foreach ((int index, RawGlyph glyph) in _unreadable)
        {
            if (glyph.Font.TryGetNormalisedPath(glyph.Code, out IReadOnlyList<PdfSubpath>? subpaths))
                items[index] = new PathItem(
                    index, ToOutlines(subpaths, glyph.ToPage), false, new FillPaint(glyph.Color), null, glyph.Clip);
        }
    }

    private void Replace(int index, string text)
    {
        items[index] = (GlyphItem)items[index] with { Text = CharacterFixer.Fix(text) };
        _unreadable.Remove(index);
    }

    private static string ReadText(IFont font, int code)
    {
        if (!font.TryGetUnicode(code, out string? text) || string.IsNullOrEmpty(text))
            return "";
        text = CharacterFixer.FixSymbol(text, font.Details?.Name ?? font.Name?.Data ?? "") ?? text;
        return text.Any(CharacterFixer.IsUnusable) ? "" : CharacterFixer.Fix(text);
    }

    private FontFace ReadFace(IFont font)
    {
        string name = font.Details?.Name ?? font.Name?.Data ?? "";
        if (!_faces.TryGetValue(name, out FontFace face))
        {
            face = FontNameParser.Parse(name);
            _faces[name] = face;
        }
        return face with { Bold = face.Bold || font.Details?.IsBold == true, Italic = face.Italic || font.Details?.IsItalic == true };
    }

    private static RectD Around(PointD origin, PointD direction, double advance, double size)
    {
        PointD end = origin + direction * advance;
        PointD top = new(direction.Y * size, -direction.X * size);
        return RectD.Around([origin, end, origin + top, end + top]);
    }

    private OutlinePath[] ToOutlines(IReadOnlyList<PdfSubpath> subpaths, TransformationMatrix matrix)
    {
        var builder = new PathBuilder();
        PointD Map(PdfPoint point) => toPage(matrix.Transform(point));
        foreach (PdfSubpath.IPathCommand command in subpaths.SelectMany(subpath => subpath.Commands))
        {
            switch (command)
            {
                case PdfSubpath.Move move:
                    builder.MoveTo(Map(move.Location));
                    break;
                case PdfSubpath.Line line:
                    builder.LineTo(Map(line.To));
                    break;
                case PdfSubpath.QuadraticBezierCurve curve:
                    PointD start = Map(curve.StartPoint), control = Map(curve.ControlPoint), end = Map(curve.EndPoint);
                    builder.CurveTo(start * (1 / 3.0) + control * (2 / 3.0), end * (1 / 3.0) + control * (2 / 3.0), end);
                    break;
                case PdfSubpath.CubicBezierCurve curve:
                    builder.CurveTo(Map(curve.FirstControlPoint), Map(curve.SecondControlPoint), Map(curve.EndPoint));
                    break;
                default:
                    // Only the command that closes the outline is left.
                    builder.Close();
                    break;
            }
        }
        return [.. builder.TakeAll()];
    }
}
