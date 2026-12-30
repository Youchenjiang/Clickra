using System.Globalization;
using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>
/// Reads elements by name alone. Word has two sets of namespaces for the same format, and other programs use both.
/// </summary>
internal static class WordXml
{
    public static bool Is(this XElement element, string name) => element.Name.LocalName == name;

    public static XElement? Child(this XElement? element, string name) =>
        element?.Elements().FirstOrDefault(child => child.Name.LocalName == name);

    public static IEnumerable<XElement> Children(this XElement? element, string name) =>
        element?.Elements().Where(child => child.Name.LocalName == name) ?? [];

    public static IEnumerable<XElement> Inside(this XElement element, string name) =>
        element.Descendants().Where(child => child.Name.LocalName == name);

    public static string? Attr(this XElement? element, string name) =>
        element?.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == name)?.Value;

    /// <summary>The value of a property such as &lt;w:jc w:val="center"/&gt;.</summary>
    public static string? Val(this XElement? element, string name) => element.Child(name).Attr("val");

    public static int? ToInt(this string? value) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <summary>A property that is on when it is there, unless its value says otherwise. Null when it is not there.</summary>
    public static bool? Switch(this XElement? properties, string name) =>
        properties.Child(name) is { } property ? property.Attr("val") is not ("0" or "false" or "off" or "none") : null;
}
