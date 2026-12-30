using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>A part of a Word document, with the addresses of the pictures and links that it uses.</summary>
internal sealed class WordPart(string name, XElement root, IReadOnlyDictionary<string, WordTarget> targets)
{
    public string Name { get; } = name;
    public XElement Root { get; } = root;
    public WordTarget? FindTarget(string? id) => id is null ? null : targets.GetValueOrDefault(id);
}

/// <summary>What a part refers to: another part, or an address outside the document.</summary>
internal sealed record WordTarget(string Kind, string Address, bool IsExternal);

/// <summary>A .docx file, which is a ZIP file with XML parts. Reading it needs neither Word nor LibreOffice.</summary>
internal sealed class WordPackage : IDisposable
{
    private const string PackageRelationships = "_rels/.rels";
    private const string DefaultMainPart = "word/document.xml";

    private readonly FileStream _file;
    private readonly ZipArchive _archive;
    private readonly Dictionary<string, WordTarget> _rootTargets;

    private WordPackage(FileStream file, ZipArchive archive)
    {
        _file = file;
        _archive = archive;
        _rootTargets = ReadTargets(PackageRelationships, "");
        string main = _rootTargets.Values.FirstOrDefault(target => target.Kind == "officeDocument")?.Address ?? DefaultMainPart;
        Main = ReadPart(main) ?? throw new InvalidDataException("The file has no Word document inside.");
        if (!Main.Root.Is("document")) throw new InvalidDataException("The file is not a Word document.");
    }

    public WordPart Main { get; }

    /// <exception cref="InvalidDataException">The file is not a .docx, or it is damaged or has a password.</exception>
    public static WordPackage Open(string path)
    {
        // Word keeps an open document for itself, but lets others read it.
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            return new WordPackage(file, new ZipArchive(file, ZipArchiveMode.Read));
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>The part that the main part refers to by its kind, such as "styles" or "footnotes".</summary>
    public WordPart? FindPart(string kind) =>
        ReadTargets(RelationshipsOf(Main.Name), Main.Name).Values.FirstOrDefault(target => target.Kind == kind && !target.IsExternal) is { } found
            ? ReadPart(found.Address)
            : null;

    public string? ReadFrontMatter() =>
        _rootTargets.Values.FirstOrDefault(target => target.Kind == "custom-properties") is { } properties
            ? WordFrontMatter.Read(ReadPart(properties.Address)?.Root)
            : null;

    public byte[]? ReadBytes(string partName)
    {
        if (FindEntry(partName) is not { } entry) return null;
        using Stream stream = entry.Open();
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }

    public void Dispose()
    {
        _archive.Dispose();
        _file.Dispose();
    }

    private WordPart? ReadPart(string name) =>
        ReadXml(name) is { } root ? new WordPart(name, root, ReadTargets(RelationshipsOf(name), name)) : null;

    private Dictionary<string, WordTarget> ReadTargets(string relationshipsName, string partName)
    {
        var targets = new Dictionary<string, WordTarget>(StringComparer.Ordinal);
        foreach (XElement relationship in ReadXml(relationshipsName).Children("Relationship"))
        {
            if (relationship.Attr("Id") is not { } id || relationship.Attr("Target") is not { } address) continue;
            bool isExternal = relationship.Attr("TargetMode") == "External";
            string kind = (relationship.Attr("Type") ?? "").Split('/')[^1];
            targets[id] = new WordTarget(kind, isExternal ? address : ResolveName(partName, address), isExternal);
        }
        return targets;
    }

    private XElement? ReadXml(string name)
    {
        if (FindEntry(name) is not { } entry) return null;
        using Stream stream = entry.Open();
        using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        try
        {
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root;
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"The part '{name}' is damaged.", ex);
        }
    }

    private ZipArchiveEntry? FindEntry(string name) => _archive.GetEntry(name) ??
        _archive.Entries.FirstOrDefault(entry => entry.FullName.Replace('\\', '/').Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string RelationshipsOf(string partName)
    {
        int folderEnd = partName.LastIndexOf('/') + 1;
        return $"{partName[..folderEnd]}_rels/{partName[folderEnd..]}.rels";
    }

    private static string ResolveName(string partName, string address)
    {
        if (address.StartsWith('/')) return address[1..];
        var folders = new List<string>(partName.Split('/')[..^1]);
        foreach (string step in address.Split('/'))
        {
            if (step != "..") folders.Add(step);
            else if (folders.Count > 0) folders.RemoveAt(folders.Count - 1);
        }
        return string.Join('/', folders.Where(folder => folder is not ("" or ".")));
    }
}
