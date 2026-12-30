using System.Security.Cryptography;
using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>
/// The pictures of a document. They go into a folder next to the Markdown file, except those that are already where
/// the document says they came from.
/// </summary>
internal sealed class WordPictures(WordPackage package, string markdownPath)
{
    private const string FolderSuffix = "_images";
    private const int MaxNumberedName = 10_000;

    private readonly Dictionary<string, string> _addresses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _folderName = Path.GetFileNameWithoutExtension(markdownPath) + FolderSuffix;
    private readonly string _baseFolder = Path.GetDirectoryName(Path.GetFullPath(markdownPath))!;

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

        string address = name is not null && IsAlreadyThere(name, content)
            ? name.Replace('\\', '/')
            : $"{_folderName}/{AddFile(name is null ? partName : name, content)}";
        _addresses[key] = address;
        return address;
    }

    /// <summary>Writes the pictures. Files that are there already with other content are kept.</summary>
    public void Save()
    {
        if (_files.Count == 0) return;
        string folder = Path.Combine(_baseFolder, _folderName);
        Directory.CreateDirectory(folder);
        foreach ((string name, byte[] content) in _files) System.IO.File.WriteAllBytes(Path.Combine(folder, name), content);
    }

    private string AddFile(string name, byte[] content)
    {
        string fileName = name.Replace('\\', '/').Split('/')[^1];
        string stem = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        string free = Enumerable.Range(1, MaxNumberedName)
            .Select(number => number == 1 ? fileName : $"{stem}-{number}{extension}")
            .First(candidate => IsFree(candidate, content));
        _files[free] = content;
        return free;
    }

    private bool IsFree(string fileName, byte[] content)
    {
        if (_files.TryGetValue(fileName, out byte[]? added)) return added.AsSpan().SequenceEqual(content);
        string path = Path.Combine(_baseFolder, _folderName, fileName);
        return !System.IO.File.Exists(path) || HasContent(path, content);
    }

    private bool IsAlreadyThere(string address, byte[] content)
    {
        try
        {
            return HasContent(Path.GetFullPath(Path.Combine(_baseFolder, address)), content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private static bool HasContent(string path, byte[] content)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != content.Length) return false;
        using FileStream stream = file.OpenRead();
        return SHA256.HashData(stream).AsSpan().SequenceEqual(SHA256.HashData(content));
    }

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
        && !name.Any(ch => char.IsControl(ch) || ch is ':' or '*' or '?' or '"' or '<' or '>' or '|')
        && Path.GetFileNameWithoutExtension(name).Trim(' ', '.').Length > 0;
}
