using System.Security.Cryptography;

namespace Clickra.Core.MarkdownText;

/// <summary>The folder next to a Markdown file that holds the pictures taken out of a document.</summary>
internal sealed class MarkdownPictureFolder(string markdownPath)
{
    private const string FolderSuffix = "_images";
    private const int MaxNumberedName = 10_000;

    private readonly Dictionary<string, byte[]> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly string _name = Path.GetFileNameWithoutExtension(markdownPath) + FolderSuffix;
    private readonly string _baseFolder = Path.GetDirectoryName(Path.GetFullPath(markdownPath))!;

    /// <summary>Keeps a picture for <see cref="Save"/> and returns its address for the Markdown file.</summary>
    public string Add(string name, byte[] content)
    {
        string fileName = name.Replace('\\', '/').Split('/')[^1];
        string stem = Path.GetFileNameWithoutExtension(fileName);
        string extension = Path.GetExtension(fileName);
        string free = Enumerable.Range(1, MaxNumberedName)
            .Select(number => number == 1 ? fileName : $"{stem}-{number}{extension}")
            .First(candidate => IsFree(candidate, content));
        _files[free] = content;
        return $"{_name}/{free}";
    }

    /// <summary>Whether the file at an address, seen from the Markdown file, has this content already.</summary>
    public bool IsAlreadyThere(string address, byte[] content)
    {
        try
        {
            return HasContent(Path.GetFullPath(Path.Combine(_baseFolder, address)), content);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Writes the pictures. Files that are there already with other content are kept.</summary>
    public void Save()
    {
        if (_files.Count == 0) return;
        string folder = Path.Combine(_baseFolder, _name);
        Directory.CreateDirectory(folder);
        foreach ((string name, byte[] content) in _files) File.WriteAllBytes(Path.Combine(folder, name), content);
    }

    private bool IsFree(string fileName, byte[] content)
    {
        if (_files.TryGetValue(fileName, out byte[]? added)) return added.AsSpan().SequenceEqual(content);
        string path = Path.Combine(_baseFolder, _name, fileName);
        return !File.Exists(path) || HasContent(path, content);
    }

    private static bool HasContent(string path, byte[] content)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != content.Length) return false;
        using FileStream stream = file.OpenRead();
        return SHA256.HashData(stream).AsSpan().SequenceEqual(SHA256.HashData(content));
    }
}
