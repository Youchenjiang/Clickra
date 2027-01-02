using System.Globalization;
using System.Text;

namespace Clickra.Core.Tests;

/// <summary>Writes small PDF files by hand, so the tests know exactly which objects a page holds.</summary>
internal sealed class PdfSketch(double width, double height)
{
    private const string OtherFonts =
        "/F2 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >> " +
        "/F3 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Oblique /Encoding /WinAnsiEncoding >> " +
        "/F4 << /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >> " +
        "/F5 << /Type /Font /Subtype /Type1 /BaseFont /Symbol >>";

    private readonly List<(string Content, (int Width, int Height, byte[] Rgb)? Picture, int Rotation)> _pages = [];

    /// <summary>
    /// Adds a page. F1 is Helvetica, F2 the bold and F3 the slanted one, F4 is Courier and F5 is Symbol.
    /// The picture, if any, is called P1.
    /// </summary>
    public PdfSketch Page(string content, (int Width, int Height, byte[] Rgb)? picture = null, int rotation = 0)
    {
        _pages.Add((content, picture, rotation));
        return this;
    }

    /// <summary>A page that is nothing but one picture, like a scan.</summary>
    public PdfSketch ScannedPage(int pictureWidth, int pictureHeight, byte[] rgb, string content = "") => Page(
        string.Create(CultureInfo.InvariantCulture, $"q {width} 0 0 {height} 0 0 cm /P1 Do Q {content}"), (pictureWidth, pictureHeight, rgb));

    public string Save(string path)
    {
        System.IO.File.WriteAllBytes(path, Build());
        return path;
    }

    private byte[] Build()
    {
        var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        long WriteObject(int number, PdfObject item)
        {
            long offset = output.Length;
            Write($"{number} 0 obj\n");
            if (item.Stream is null)
            {
                Write($"<< {item.Dictionary} >>\nendobj\n");
                return offset;
            }
            Write($"<< {item.Dictionary} /Length {item.Stream.Length} >>\nstream\n");
            output.Write(item.Stream);
            Write("\nendstream\nendobj\n");
            return offset;
        }

        Write("%PDF-1.7\n");
        long[] offsets = ListObjects().Select((item, index) => WriteObject(index + 1, item)).ToArray();
        long table = output.Length;
        Write($"xref\n0 {offsets.Length + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets)
            Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return output.ToArray();
    }

    /// <summary>Objects 1 to 3 are shared; every page takes three more: page, content and picture.</summary>
    private IEnumerable<PdfObject> ListObjects()
    {
        yield return new("/Type /Catalog /Pages 2 0 R");
        yield return new($"/Type /Pages /Count {_pages.Count} /Kids [{string.Join(' ', Enumerable.Range(0, _pages.Count).Select(i => $"{4 + 3 * i} 0 R"))}]");
        yield return new("/Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding");
        int number = 4;
        foreach (var page in _pages)
        {
            string size = string.Create(CultureInfo.InvariantCulture, $"{width} {height}");
            yield return new(
                $"/Type /Page /Parent 2 0 R /MediaBox [0 0 {size}] /Rotate {page.Rotation} /Contents {number + 1} 0 R " +
                $"/Resources << /Font << /F1 3 0 R {OtherFonts} >> /XObject << /P1 {number + 2} 0 R >> >>");
            yield return new("", Encoding.Latin1.GetBytes(page.Content));
            (int pictureWidth, int pictureHeight, byte[] rgb) = page.Picture ?? (1, 1, new byte[3]);
            yield return new(
                $"/Type /XObject /Subtype /Image /Width {pictureWidth} /Height {pictureHeight} " +
                "/ColorSpace /DeviceRGB /BitsPerComponent 8", rgb);
            number += 3;
        }
    }

    private sealed record PdfObject(string Dictionary, byte[]? Stream = null);
}
