using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Pictures;

/// <summary>Draws pages and cuts figures, formulas and the like out of them. A drawing made of lines has no other form that Markdown could show.</summary>
internal sealed class PagePictureCutter(string path, MarkdownPictureFolder folder) : IDisposable
{
    private const int DrawingDots = 200;
    private const int MostDots = 300;
    private const int LongestSide = 7000;
    private const int PointsPerInch = 72;
    private const int PhotoQuality = 90;
    private const int ColorsOfDrawing = 256;

    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);
    private readonly SortedSet<int> _missing = [];
    private IBitmapImage? _drawn;
    private (int Page, int Dots) _drawnPage;

    /// <summary>Pages that could not be drawn.</summary>
    public IReadOnlyCollection<int> MissingPages => _missing;

    /// <summary>Returns the address of the picture, or null when the page can't be drawn.</summary>
    public string? Save(int page, PictureBlock picture)
    {
        int dots = (int)Math.Clamp(Math.Round(picture.DotsPerInch), DrawingDots, MostDots);
        double longest = Math.Max(picture.PageArea.Width, picture.PageArea.Height);
        dots = (int)Math.Min(dots, LongestSide * PointsPerInch / Math.Max(longest, 1));
        if (Draw(page, dots) is not { } drawn)
        {
            _missing.Add(page);
            return null;
        }
        using IBitmapImage cut = BitmapServiceProvider.Current.Crop(drawn, FindPixels(picture, drawn));
        bool isPhoto = picture.IsPhoto && BitmapServiceProvider.Current.CountDistinctColors(cut, ColorsOfDrawing + 1) > ColorsOfDrawing;
        string kind = ReadKind(picture);
        int number = _numbers.GetValueOrDefault(kind) + 1;
        _numbers[kind] = number;
        using var content = new MemoryStream();
        BitmapServiceProvider.Current.SaveToStream(cut, content, isPhoto ? ClickraImageFormat.Jpeg : ClickraImageFormat.Png, PhotoQuality);
        return folder.Add($"{kind}-{number}{(isPhoto ? ".jpg" : ".png")}", content.ToArray());
    }

    public void Dispose() => _drawn?.Dispose();

    /// <summary>A page often holds several figures, so the last drawing is kept.</summary>
    private IBitmapImage? Draw(int page, int dots)
    {
        if (_drawn is not null && _drawnPage == (page, dots)) return _drawn;
        _drawn?.Dispose();
        _drawn = PdfPageRendererProvider.Current.RenderPageAtDpi(path, page, dots);
        _drawnPage = (page, dots);
        return _drawn;
    }

    private static PixelArea FindPixels(PictureBlock picture, IBitmapImage drawn)
    {
        Box area = picture.Area;
        double across = drawn.Width / picture.PageArea.Width, down = drawn.Height / picture.PageArea.Height;
        int left = Math.Clamp((int)Math.Floor(area.Left * across), 0, drawn.Width - 1), top = Math.Clamp((int)Math.Floor(area.Top * down), 0, drawn.Height - 1);
        int right = Math.Clamp((int)Math.Ceiling(area.Right * across), left + 1, drawn.Width), bottom = Math.Clamp((int)Math.Ceiling(area.Bottom * down), top + 1, drawn.Height);
        return new PixelArea(left, top, right - left, bottom - top);
    }

    private static string ReadKind(PictureBlock picture) => picture.Kind switch
    {
        PictureKind.Table => "table",
        PictureKind.Formula => "formula",
        PictureKind.Page => "page",
        PictureKind.Figure => "figure",
        _ => "picture"
    };
}
