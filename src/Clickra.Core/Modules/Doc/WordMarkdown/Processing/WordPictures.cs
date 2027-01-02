using Clickra.Core.MarkdownText;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>
/// The pictures of a document. They go into a folder next to the Markdown file, except those that are already where
/// the document says they came from.
/// </summary>
internal sealed class WordPictures(WordPackage package, string markdownPath)
{
    private readonly Dictionary<string, string> _addresses = new(StringComparer.Ordinal);
    private readonly MarkdownPictureFolder _folder = new(markdownPath);

    /// <summary>Address of a picture for the Markdown file, or null when the document does not hold the picture.</summary>
    /// <param name="partName">Where the picture is in the document.</param>
    /// <param name="names">What the document calls the picture. Clickra writes its address in the Markdown file there.</param>
    public string? Add(string partName, params string?[] names)
    {
        string extension = Path.GetExtension(partName);
        string? name = names.Select(candidate => WithExtension(candidate, extension)).FirstOrDefault(candidate => IsFileName(candidate, extension));
        string key = $"{partName}|{name}";
        if (_addresses.TryGetValue(key, out string? known)) return known;
        if (package.ReadBytes(partName) is not { } content) return null;

        string address = name is not null && _folder.IsAlreadyThere(name, content)
            ? name.Replace('\\', '/')
            : _folder.Add(name ?? partName, content);
        _addresses[key] = address;
        return address;
    }

    /// <summary>Writes the pictures. Files that are there already with other content are kept.</summary>
    public void Save() => _folder.Save();

    /// <summary>Some programs leave the extension out. A name with a space, such as "Picture 1", is not a file name.</summary>
    private static string? WithExtension(string? name, string extension) =>
        string.IsNullOrEmpty(name) || Path.HasExtension(name) || name.Any(char.IsWhiteSpace) ? name : name + extension;

    /// <summary>
    /// Word names pictures "Picture 1", which is no file name. A name comes from the document, so only one that stays
    /// near the Markdown file is taken: no drive, no server and no address on the web.
    /// </summary>
    private static bool IsFileName(string? name, string extension) =>
        !string.IsNullOrWhiteSpace(name)
        && Path.GetExtension(name).Equals(extension, StringComparison.OrdinalIgnoreCase)
        && name[0] is not ('/' or '\\')
        && name.All(ch => !char.IsControl(ch) && ch is not (':' or '*' or '?' or '"' or '<' or '>' or '|'))
        && Path.GetFileNameWithoutExtension(name).Trim(' ', '.').Length > 0;
}
