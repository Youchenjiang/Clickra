using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Tokenization.Scanner;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>Takes JPEG pictures out of the PDF without decoding them.</summary>
internal static class JpegData
{
    /// <summary>The JPEG file inside the picture, or null when it is stored in another way.</summary>
    public static byte[]? Read(IPdfImage? image, ILookupFilterProvider filters, IPdfTokenScanner scanner)
    {
        if (image is null)
            return null;
        IReadOnlyList<IFilter> steps = filters.GetFilters(image.ImageDictionary, scanner);
        if (steps.Count == 0 || steps[^1] is not DctDecodeFilter)
            return null;

        // Some files wrap the JPEG once more, for example as text or in a zip stream.
        Memory<byte> data = image.RawMemory;
        for (int i = 0; i < steps.Count - 1; i++)
        {
            if (!steps[i].IsSupported)
                return null;
            data = steps[i].Decode(data, image.ImageDictionary, filters, i);
        }
        byte[] jpeg = data.ToArray();
        return jpeg is [0xFF, 0xD8, ..] ? jpeg : null;
    }
}
