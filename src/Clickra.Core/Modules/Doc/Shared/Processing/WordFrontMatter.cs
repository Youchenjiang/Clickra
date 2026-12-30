using System.Xml.Linq;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>
/// The settings between two "---" lines at the start of a Markdown file. They are not part of the text, so a Word
/// document keeps them as a document property.
/// </summary>
internal static class WordFrontMatter
{
    public const string PartName = "docProps/custom.xml";
    public const string RelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties";
    private const string PropertyName = "Markdown front matter";
    private const string UserPropertySet = "{D5CDD505-2E9C-101B-9397-08002B2CF9AE}";
    private const int FirstUserProperty = 2;

    private static readonly XNamespace Properties = "http://schemas.openxmlformats.org/officeDocument/2006/custom-properties"; // skipcq: CS-P1003 — XNamespace cannot be const.
    private static readonly XNamespace Types = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes"; // skipcq: CS-P1003 — XNamespace cannot be const.
    private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types"; // skipcq: CS-P1003 — XNamespace cannot be const.
    private static readonly XNamespace Relationships = "http://schemas.openxmlformats.org/package/2006/relationships"; // skipcq: CS-P1003 — XNamespace cannot be const.

    public static string? Read(MarkdownDocument document)
    {
        string? text = document.OfType<YamlFrontMatterBlock>().FirstOrDefault()?.Lines.ToString();
        return string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings("\n").TrimEnd('\n');
    }

    /// <summary>Reads the settings back from the part with the properties of a document.</summary>
    public static string? Read(XElement? properties) => properties?.Elements()
        .FirstOrDefault(property => property.Attribute("name")?.Value == PropertyName)?.Value;

    public static XDocument CreatePart(string text) => new(
        new XDeclaration("1.0", "UTF-8", "yes"),
        new XElement(Properties + "Properties",
            new XAttribute(XNamespace.Xmlns + "vt", Types),
            new XElement(Properties + "property",
                new XAttribute("fmtid", UserPropertySet),
                new XAttribute("pid", FirstUserProperty),
                new XAttribute("name", PropertyName),
                new XElement(Types + "lpwstr", text))));

    public static XElement CreateContentType() => new(ContentTypes + "Override",
        new XAttribute("PartName", "/" + PartName),
        new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.custom-properties+xml"));

    public static XElement CreateRelationship() => new(Relationships + "Relationship",
        new XAttribute("Id", "rIdCustomProperties"),
        new XAttribute("Type", RelationshipType),
        new XAttribute("Target", PartName));
}
