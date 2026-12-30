using System.Security.Cryptography;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>A picture as it is written into the presentation.</summary>
internal sealed record EncodedPicture(byte[] Bytes, bool IsJpeg);

/// <summary>The pictures of the presentation; the same picture is stored only once.</summary>
internal sealed class MediaStore
{
    private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly Func<string, Stream> _create;

    public MediaStore(Func<string, Stream> create) => _create = create;

    /// <summary>Writes the picture and returns its file name.</summary>
    public string Add(EncodedPicture picture)
    {
        string hash = Convert.ToHexString(SHA256.HashData(picture.Bytes));
        if (_names.TryGetValue(hash, out string? existing))
            return existing;
        string name = $"image{_names.Count + 1}.{(picture.IsJpeg ? "jpg" : "png")}";
        using (Stream stream = _create(name))
            stream.Write(picture.Bytes);
        _names[hash] = name;
        return name;
    }
}
