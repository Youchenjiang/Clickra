namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Maps page points to slide units (EMU, 12700 per point).</summary>
internal readonly record struct SlideFrame(double Scale, double OffsetX, double OffsetY)
{
    public const int UnitsPerPoint = 12700;

    /// <summary>The largest slide side PowerPoint accepts, 56 inches.</summary>
    public const long MaxSide = 51206400;

    /// <summary>The smallest slide side PowerPoint accepts, 1 inch.</summary>
    public const long MinSide = 914400;

    /// <summary>Font sizes and line heights shrink together with the page.</summary>
    public double PointScale => Scale / UnitsPerPoint;

    public long X(double value) => (long)Math.Round(OffsetX + value * Scale);

    public long Y(double value) => (long)Math.Round(OffsetY + value * Scale);

    public long Length(double value) => Math.Max((long)Math.Round(value * Scale), 1);

    /// <summary>The slide size for the first page of the document.</summary>
    public static (long Width, long Height) SlideSizeFor(double pageWidth, double pageHeight)
    {
        double longest = Math.Max(pageWidth, pageHeight) * UnitsPerPoint;
        double scale = longest > MaxSide ? MaxSide / longest : 1;
        long Side(double length) => Math.Clamp((long)Math.Round(length * UnitsPerPoint * scale), MinSide, MaxSide);
        return (Side(pageWidth), Side(pageHeight));
    }

    /// <summary>Fits a page into the slide, centred, without enlarging it.</summary>
    public static SlideFrame Fit(double pageWidth, double pageHeight, long slideWidth, long slideHeight)
    {
        double scale = Math.Min(UnitsPerPoint, Math.Min(slideWidth / pageWidth, slideHeight / pageHeight));
        return new SlideFrame(scale, (slideWidth - pageWidth * scale) / 2, (slideHeight - pageHeight * scale) / 2);
    }
}
