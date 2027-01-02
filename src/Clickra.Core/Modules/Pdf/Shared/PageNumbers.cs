namespace Clickra.Core.Modules.Pdf.Shared;

/// <summary>Writes page numbers for messages.</summary>
internal static class PageNumbers
{
    /// <summary>Writes them the way the page range options take them, such as "1-3, 5".</summary>
    public static string Format(IEnumerable<int> pages)
    {
        var ranges = new List<(int First, int Last)>();
        foreach (int page in pages.Order())
        {
            if (ranges.Count > 0 && ranges[^1].Last == page - 1)
                ranges[^1] = (ranges[^1].First, page);
            else
                ranges.Add((page, page));
        }
        return string.Join(", ", ranges.ConvertAll(range => range.First == range.Last ? $"{range.First}" : $"{range.First}-{range.Last}"));
    }
}
