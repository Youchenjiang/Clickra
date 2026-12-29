using System.Xml.Linq;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Names shown in PowerPoint's selection pane, in the user's language.</summary>
internal sealed record ObjectNames(string Text, string Shape, string Line, string Picture);

/// <summary>Collects the objects of one slide from back to front.</summary>
internal sealed class SlideBuilder(SlideFrame frame, ObjectNames names, MediaStore media)
{
    private readonly List<XElement> _objects = [];
    private readonly List<string> _pictures = [];
    private InkColor? _background;

    public SlideFrame Frame { get; } = frame;
    public ObjectNames Names { get; } = names;

    public bool IsEmpty => _objects.Count == 0 && _background is null;

    /// <summary>True when the page fills the slide, so its background can become the slide's.</summary>
    public bool IsPageSized => Frame is { OffsetX: < 1, OffsetY: < 1 };

    public void SetBackground(InkColor color) => _background = color;

    /// <summary>The naming part every object starts with.</summary>
    public XElement NonVisual(string kind, string name, params object[] details) => new(
        SlideXml.P + $"nv{char.ToUpperInvariant(kind[0])}{kind[1..]}Pr",
        new XElement(
            SlideXml.P + "cNvPr",
            new XAttribute("id", _objects.Count + 2),
            new XAttribute("name", XmlSafe.Clean($"{name} {_objects.Count + 1}"))),
        new XElement(SlideXml.P + $"cNv{char.ToUpperInvariant(kind[0])}{kind[1..]}Pr", details),
        new XElement(SlideXml.P + "nvPr"));

    public void Add(XElement element) => _objects.Add(element);

    /// <summary>Stores the picture once per presentation and returns its relationship id on this slide.</summary>
    public string AddMedia(EncodedPicture picture)
    {
        string file = media.Add(picture);
        int index = _pictures.IndexOf(file);
        if (index < 0)
        {
            index = _pictures.Count;
            _pictures.Add(file);
        }
        return RelationshipId(index);
    }

    public IEnumerable<(string Id, string File)> PictureRelationships =>
        _pictures.Select((file, index) => (RelationshipId(index), file));

    public XDocument Build()
    {
        XNamespace a = SlideXml.A, p = SlideXml.P;
        var tree = new XElement(
            p + "spTree",
            new XElement(
                p + "nvGrpSpPr",
                new XElement(p + "cNvPr", new XAttribute("id", 1), new XAttribute("name", "")),
                new XElement(p + "cNvGrpSpPr"),
                new XElement(p + "nvPr")),
            new XElement(p + "grpSpPr"),
            _objects);
        XElement? background = _background is { } color
            ? new XElement(p + "bg", new XElement(p + "bgPr", SlideXml.SolidFill(color), new XElement(a + "effectLst")))
            : null;
        return new XDocument(new XElement(
            p + "sld",
            new XAttribute(XNamespace.Xmlns + "a", a),
            new XAttribute(XNamespace.Xmlns + "r", SlideXml.R),
            new XAttribute(XNamespace.Xmlns + "p", p),
            new XElement(p + "cSld", background, tree),
            new XElement(p + "clrMapOvr", new XElement(a + "masterClrMapping"))));
    }

    // rId1 is the slide layout.
    private static string RelationshipId(int index) => $"rId{index + 2}";
}

/// <summary>Keeps characters that XML does not allow out of the file.</summary>
internal static class XmlSafe
{
    public static string Clean(string text)
    {
        var kept = new System.Text.StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                kept.Append(text[i]).Append(text[++i]);
            else if (System.Xml.XmlConvert.IsXmlChar(text[i]))
                kept.Append(text[i]);
        }
        return kept.ToString();
    }
}
