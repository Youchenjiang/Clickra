using UglyToad.PdfPig;
using UglyToad.PdfPig.Tokenization.Scanner;
using UglyToad.PdfPig.Tokens;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

/// <summary>Remembers which drawn items belong to which named layer (optional content) of the PDF.</summary>
internal sealed class LayerRanges(IPdfTokenScanner scanner)
{
    private readonly record struct LayerRange(string Name, int Start, int End);

    private readonly Stack<(string? Name, int Start)> _open = new();
    private readonly List<LayerRange> _ranges = [];

    public void Begin(NameToken tag, DictionaryToken? properties, int itemCount) =>
        _open.Push((tag.Equals(NameToken.Oc) && properties is not null ? ReadName(properties) : null, itemCount));

    /// <summary>Starts a form or picture that may itself belong to a layer.</summary>
    public void BeginObject(DictionaryToken dictionary, int itemCount) =>
        _open.Push((dictionary.TryGet(NameToken.Oc, scanner, out DictionaryToken? layer) ? ReadName(layer) : null, itemCount));

    public void End(int itemCount)
    {
        if (_open.TryPop(out var layer) && layer.Name is not null && itemCount > layer.Start)
            _ranges.Add(new LayerRange(layer.Name, layer.Start, itemCount));
    }

    public bool IsHidden(int index, IReadOnlySet<string> hiddenNames) =>
        hiddenNames.Count > 0 &&
        _ranges.Exists(range => index >= range.Start && index < range.End && hiddenNames.Contains(range.Name));

    private string? ReadName(DictionaryToken layer)
    {
        if (PdfText.Read(layer, NameToken.Name, scanner) is { } name)
            return name;
        // A membership dictionary points to its layers instead of having a name.
        if (layer.TryGet(NameToken.Ocgs, scanner, out DictionaryToken? single))
            return PdfText.Read(single, NameToken.Name, scanner);
        return layer.TryGet(NameToken.Ocgs, scanner, out ArrayToken? several) &&
               several.Data.OfType<IndirectReferenceToken>().FirstOrDefault() is { } first &&
               scanner.Get(first.Data)?.Data is DictionaryToken group
            ? PdfText.Read(group, NameToken.Name, scanner)
            : null;
    }

    /// <summary>The names of the layers that are off when the PDF is opened.</summary>
    public static IReadOnlySet<string> ReadHiddenNames(PdfDocument document)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (Follow(document, document.Structure.Catalog.CatalogDictionary, NameToken.Ocproperties) is not DictionaryToken properties ||
            Follow(document, properties, NameToken.D) is not DictionaryToken view ||
            Follow(document, view, NameToken.Off) is not ArrayToken off)
        {
            return names;
        }
        foreach (IndirectReferenceToken reference in off.Data.OfType<IndirectReferenceToken>())
        {
            if (document.Structure.GetObject(reference.Data).Data is DictionaryToken layer &&
                layer.TryGet(NameToken.Name, out IToken? name) && PdfText.Read(name) is { } text)
            {
                names.Add(text);
            }
        }
        return names;
    }

    private static IToken? Follow(PdfDocument document, DictionaryToken dictionary, NameToken key)
    {
        if (!dictionary.TryGet(key, out IToken? value))
            return null;
        return value is IndirectReferenceToken reference ? document.Structure.GetObject(reference.Data).Data : value;
    }
}

/// <summary>Reads text values of PDF dictionaries.</summary>
internal static class PdfText
{
    public static string? Read(DictionaryToken? dictionary, NameToken key, IPdfTokenScanner scanner)
    {
        if (dictionary is null || !dictionary.TryGet(key, out IToken? value))
            return null;
        if (value is IndirectReferenceToken reference)
            value = scanner.Get(reference.Data)?.Data;
        return Read(value);
    }

    public static string? Read(IToken? value) => value switch
    {
        StringToken text => text.Data,
        HexToken hex => DecodeHex(hex),
        _ => null,
    };

    private static string DecodeHex(HexToken hex)
    {
        ReadOnlySpan<byte> bytes = hex.Bytes;
        return bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF
            ? System.Text.Encoding.BigEndianUnicode.GetString(bytes[2..])
            : hex.Data;
    }
}
