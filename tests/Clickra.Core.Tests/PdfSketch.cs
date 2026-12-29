using System.Globalization;
using System.Text;

namespace Clickra.Core.Tests;

/// <summary>Writes small PDF files by hand, so the tests know exactly which objects a page holds.</summary>
internal sealed class PdfSketch(double width, double height)
{
    private readonly List<(string Content, (int Width, int Height, byte[] Rgb)? Picture, int Rotation)> _pages = [];

    /// <summary>Adds a page. The font F1 is Helvetica and the picture, if any, is called P1.</summary>
    public PdfSketch Page(string content, (int Width, int Height, byte[] Rgb)? picture = null, int rotation = 0)
    {
        _pages.Add((content, picture, rotation));
        return this;
    }

    /// <summary>A page that is nothing but one picture, like a scan.</summary>
    public PdfSketch ScannedPage(int pictureWidth, int pictureHeight, byte[] rgb, string content = "") => Page(
        FormattableString.Invariant($"q {width} 0 0 {height} 0 0 cm /P1 Do Q {content}"), (pictureWidth, pictureHeight, rgb));

    public string Save(string path)
    {
        System.IO.File.WriteAllBytes(path, Build());
        return path;
    }

    private byte[] Build()
    {
        var output = new MemoryStream();
        var offsets = new List<long>();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        void Object(string dictionary, byte[]? stream = null)
        {
            offsets.Add(output.Length);
            Write($"{offsets.Count} 0 obj\n");
            if (stream is null)
            {
                Write($"<< {dictionary} >>\nendobj\n");
                return;
            }
            Write($"<< {dictionary} /Length {stream.Length} >>\nstream\n");
            output.Write(stream);
            Write("\nendstream\nendobj\n");
        }

        // Objects 1 to 3 are shared; every page takes three more: page, content and picture.
        Write("%PDF-1.7\n");
        Object("/Type /Catalog /Pages 2 0 R");
        Object($"/Type /Pages /Count {_pages.Count} /Kids [{string.Join(' ', Enumerable.Range(0, _pages.Count).Select(i => $"{4 + 3 * i} 0 R"))}]");
        Object("/Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding");
        foreach (var page in _pages)
        {
            int self = offsets.Count + 1;
            string size = string.Create(CultureInfo.InvariantCulture, $"{width} {height}");
            Object($"/Type /Page /Parent 2 0 R /MediaBox [0 0 {size}] /Rotate {page.Rotation} /Contents {self + 1} 0 R " +
                   $"/Resources << /Font << /F1 3 0 R >> /XObject << /P1 {self + 2} 0 R >> >>");
            Object("", Encoding.Latin1.GetBytes(page.Content));
            (int pictureWidth, int pictureHeight, byte[] rgb) = page.Picture ?? (1, 1, new byte[3]);
            Object($"/Type /XObject /Subtype /Image /Width {pictureWidth} /Height {pictureHeight} " +
                   "/ColorSpace /DeviceRGB /BitsPerComponent 8", rgb);
        }

        long table = output.Length;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets)
            Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return output.ToArray();
    }
}
