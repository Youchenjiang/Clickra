using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing;

/// <summary>What the user should know about the finished presentation, by page number.</summary>
internal sealed class PresentationNotes
{
    /// <summary>Pages whose text was recognized from a picture and can hold mistakes.</summary>
    public List<int> Recognized { get; } = [];

    /// <summary>Scanned pages that stayed pictures.</summary>
    public List<int> KeptAsPicture { get; } = [];

    /// <summary>Pages with a picture in a format that cannot be read.</summary>
    public List<int> MissingPictures { get; } = [];

    /// <summary>Set when text recognition did not start.</summary>
    public RecognitionProblem? Problem { get; set; }

    /// <summary>Writes page numbers the way the page range option takes them, such as "1-3, 5".</summary>
    public static string FormatPages(IEnumerable<int> pages)
    {
        var ranges = new List<(int First, int Last)>();
        foreach (int page in pages.Order())
        {
            if (ranges.Count > 0 && ranges[^1].Last == page - 1)
                ranges[^1] = (ranges[^1].First, page);
            else
                ranges.Add((page, page));
        }
        return string.Join(", ", ranges.Select(range => range.First == range.Last ? $"{range.First}" : $"{range.First}-{range.Last}"));
    }
}
