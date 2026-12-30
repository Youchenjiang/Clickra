using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>Writes a presentation file (.pptx) slide by slide.</summary>
internal sealed class PresentationPackage : IDisposable
{
    private const string PartTypes = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string RelationTypes = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types"; // skipcq: CS-P1003 — XNamespace cannot be const.
    private static readonly XNamespace Relations = "http://schemas.openxmlformats.org/package/2006/relationships"; // skipcq: CS-P1003 — XNamespace cannot be const.

    private readonly ZipArchive _archive;
    private int _slideCount;

    public PresentationPackage(Stream output, long width, long height)
    {
        _archive = new ZipArchive(output, ZipArchiveMode.Create);
        (Width, Height) = (width, height);
        Media = new MediaStore(CreateMedia);
    }

    public long Width { get; }
    public long Height { get; }
    public MediaStore Media { get; }

    public void AddSlide(SlideBuilder slide)
    {
        _slideCount++;
        Write($"ppt/slides/slide{_slideCount}.xml", slide.Build());
        WriteRelations(
            $"ppt/slides/_rels/slide{_slideCount}.xml.rels",
            slide.PictureRelationships
                .Select(picture => (picture.Id, "image", $"../media/{picture.File}"))
                .Prepend(("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml")));
    }

    /// <summary>Writes the parts that hold the slides together. Nothing can be added afterwards.</summary>
    public void Finish()
    {
        WriteContentTypes();
        WriteRelations("_rels/.rels", [("rId1", "officeDocument", "ppt/presentation.xml")]);
        WritePresentation();
        WriteText("ppt/slideMasters/slideMaster1.xml", PresentationTemplate.Master);
        WriteRelations(
            "ppt/slideMasters/_rels/slideMaster1.xml.rels",
            [("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml"), ("rId2", "theme", "../theme/theme1.xml")]);
        WriteText("ppt/slideLayouts/slideLayout1.xml", PresentationTemplate.BlankLayout);
        WriteRelations(
            "ppt/slideLayouts/_rels/slideLayout1.xml.rels", [("rId1", "slideMaster", "../slideMasters/slideMaster1.xml")]);
        WriteText("ppt/theme/theme1.xml", PresentationTemplate.Theme);
    }

    public void Dispose() => _archive.Dispose();

    private Stream CreateMedia(string name) =>
        _archive.CreateEntry($"ppt/media/{name}", CompressionLevel.NoCompression).Open();

    private void WriteContentTypes()
    {
        static XElement Default(string extension, string type) => new(
            ContentTypes + "Default", new XAttribute("Extension", extension), new XAttribute("ContentType", type));
        static XElement Part(string name, string type) => new(
            ContentTypes + "Override", new XAttribute("PartName", name), new XAttribute("ContentType", type));

        Write("[Content_Types].xml", new XDocument(new XElement(
            ContentTypes + "Types",
            Default("rels", "application/vnd.openxmlformats-package.relationships+xml"),
            Default("xml", "application/xml"),
            Default("png", "image/png"),
            Default("jpg", "image/jpeg"),
            Part("/ppt/presentation.xml", PartTypes + "presentation.main+xml"),
            Part("/ppt/slideMasters/slideMaster1.xml", PartTypes + "slideMaster+xml"),
            Part("/ppt/slideLayouts/slideLayout1.xml", PartTypes + "slideLayout+xml"),
            Part("/ppt/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml"),
            Enumerable.Range(1, _slideCount).Select(number => Part($"/ppt/slides/slide{number}.xml", PartTypes + "slide+xml")))));
    }

    private void WritePresentation()
    {
        XNamespace p = SlideXml.P;
        Write("ppt/presentation.xml", new XDocument(new XElement(
            p + "presentation",
            new XAttribute(XNamespace.Xmlns + "a", SlideXml.A),
            new XAttribute(XNamespace.Xmlns + "r", SlideXml.R),
            new XAttribute(XNamespace.Xmlns + "p", p),
            new XElement(
                p + "sldMasterIdLst",
                new XElement(p + "sldMasterId", new XAttribute("id", 2_147_483_648), new XAttribute(SlideXml.R + "id", "rId1"))),
            new XElement(
                p + "sldIdLst",
                Enumerable.Range(1, _slideCount).Select(number => new XElement(
                    p + "sldId", new XAttribute("id", 255 + number), new XAttribute(SlideXml.R + "id", $"rId{number + 2}")))),
            new XElement(p + "sldSz", new XAttribute("cx", Width), new XAttribute("cy", Height)),
            new XElement(p + "notesSz", new XAttribute("cx", 6858000), new XAttribute("cy", 9144000)))));
        WriteRelations(
            "ppt/_rels/presentation.xml.rels",
            Enumerable.Range(1, _slideCount)
                .Select(number => ($"rId{number + 2}", "slide", $"slides/slide{number}.xml"))
                .Prepend(("rId2", "theme", "theme/theme1.xml"))
                .Prepend(("rId1", "slideMaster", "slideMasters/slideMaster1.xml")));
    }

    private void WriteRelations(string path, IEnumerable<(string Id, string Kind, string Target)> relations) =>
        Write(path, new XDocument(new XElement(
            Relations + "Relationships",
            relations.Select(relation => new XElement(
                Relations + "Relationship",
                new XAttribute("Id", relation.Id),
                new XAttribute("Type", RelationTypes + relation.Kind),
                new XAttribute("Target", relation.Target))))));

    private void Write(string path, XDocument document)
    {
        using Stream stream = _archive.CreateEntry(path, CompressionLevel.Optimal).Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        document.Save(writer);
    }

    private void WriteText(string path, string content)
    {
        using var writer = new StreamWriter(_archive.CreateEntry(path, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
