using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.ChineseText.Processing;

/// <summary>
/// Converts the text inside a .docx file and leaves everything else as it is: styles, fonts, pictures and layout.
/// A .docx is a ZIP file with XML parts, so neither Word nor LibreOffice is needed.
/// </summary>
internal sealed class WordDocumentText
{
    private const string MainPart = "[Content_Types].xml";
    private const string LineBreak = "\n";

    /// <summary>Parts with text, by the name of their first element.</summary>
    private static readonly HashSet<string> PartsWithParagraphs = new(StringComparer.Ordinal)
    {
        "document", "hdr", "ftr", "footnotes", "endnotes", "comments", "numbering",
        // SmartArt, and charts with the text boxes drawn on them.
        "dataModel", "drawing", "chartSpace", "userShapes"
    };

    /// <summary>
    /// Title, subject and similar. A cover page shows them, and Word fills it in from here again when it opens the
    /// file. People and dates in the same parts stay.
    /// </summary>
    private static readonly HashSet<string> PropertyNames = new(StringComparer.Ordinal)
    {
        "title", "subject", "description", "keywords", "category", "Abstract"
    };

    private static readonly HashSet<string> PropertyParts = new(StringComparer.Ordinal) { "coreProperties", "CoverPageProperties" };

    private readonly ChineseScript _target;
    private readonly ChineseTextConverter _converter;
    private readonly bool _onlyMissed;
    private bool _changed;

    private WordDocumentText(ChineseScript target, ChineseTextConverter converter, bool onlyMissed)
    {
        _target = target;
        _converter = converter;
        _onlyMissed = onlyMissed;
    }

    /// <summary>Converts a .docx file in place. Returns whether anything changed.</summary>
    /// <param name="onlyMissed">
    /// Leaves out paragraphs without a character of the other script. Word has converted those already, with its own
    /// choice of words.
    /// </param>
    /// <exception cref="InvalidDataException">The file is not a .docx, or it is damaged or has a password.</exception>
    public static bool Convert(
        string path,
        ChineseScript target,
        ChineseTextConverter converter,
        bool onlyMissed,
        CancellationToken cancellationToken)
    {
        var document = new WordDocumentText(target, converter, onlyMissed);
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Update);
        if (archive.GetEntry(MainPart) is null)
            throw new InvalidDataException("The file is not an Office document.");

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && entry.FullName != MainPart)
                document.ConvertPart(entry);
        }

        return document._changed;
    }

    private void ConvertPart(ZipArchiveEntry entry)
    {
        XDocument? part = ReadPart(entry);
        if (part is null) return;

        bool changedBefore = _changed;
        _changed = false;
        if (PropertyParts.Contains(part.Root!.Name.LocalName))
        {
            ConvertProperties(part.Root);
        }
        else
        {
            ConvertParagraphs(part.Root);
            ConvertAttributes(part.Root);
        }

        if (_changed) WritePart(entry, part);
        _changed |= changedBefore;
    }

    /// <summary>Reads a part that can hold text, and only the first element of any other.</summary>
    private static XDocument? ReadPart(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        try
        {
            reader.MoveToContent();
            return PartsWithParagraphs.Contains(reader.LocalName) || PropertyParts.Contains(reader.LocalName)
                ? XDocument.Load(reader, LoadOptions.PreserveWhitespace)
                : null;
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"The part '{entry.FullName}' is damaged.", ex);
        }
    }

    private static void WritePart(ZipArchiveEntry entry, XDocument part)
    {
        part.Declaration = new XDeclaration("1.0", "UTF-8", "yes");
        using Stream stream = entry.Open();
        stream.SetLength(0);
        using XmlWriter writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            NewLineHandling = NewLineHandling.Entitize
        });
        part.Save(writer);
    }

    private void ConvertProperties(XElement root)
    {
        foreach (XElement property in root.Elements())
        {
            if (!PropertyNames.Contains(property.Name.LocalName) || property.HasElements) continue;
            string converted = ConvertText(property.Value);
            if (converted != property.Value) property.Value = converted;
        }
    }

    private void ConvertParagraphs(XElement root)
    {
        foreach (XElement element in root.DescendantsAndSelf())
        {
            switch (element.Name.LocalName)
            {
                case "p":
                    ConvertParagraph(element);
                    break;
                case "rt":
                    // The reading above a word is not part of the sentence around it.
                    ConvertParagraph(element);
                    break;
                case "v" when element.Parent?.Parent?.Name.LocalName == "strCache":
                    // A name in a chart, as last read from its data sheet.
                    ConvertTexts([element]);
                    break;
            }
        }
    }

    /// <summary>Word splits a sentence wherever the format changes, so its pieces are converted together.</summary>
    private void ConvertParagraph(XElement paragraph)
    {
        var texts = new List<XElement?>();
        CollectTexts(paragraph, texts);
        if (texts.Count > 0) ConvertTexts(texts);
    }

    /// <summary>Collects the text of a paragraph in reading order, with null for a line break or tab.</summary>
    private static void CollectTexts(XElement parent, List<XElement?> texts)
    {
        foreach (XElement element in parent.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "t" or "delText":
                    texts.Add(element);
                    break;
                case "br" or "cr" or "tab" or "ptab":
                    texts.Add(null);
                    break;
                case "p" or "rt":
                    // The paragraphs of a text box, and the readings above words, are converted by themselves.
                    break;
                default:
                    CollectTexts(element, texts);
                    break;
            }
        }
    }

    private void ConvertTexts(List<XElement?> texts)
    {
        var pieces = new string[texts.Count];
        for (int i = 0; i < pieces.Length; i++)
            pieces[i] = texts[i]?.Value ?? LineBreak;
        if (_onlyMissed && !_converter.NeedsConversion(string.Concat(pieces))) return;

        string[] converted = _converter.ConvertTogether(pieces);
        for (int i = 0; i < pieces.Length; i++)
        {
            if (texts[i] is not { } text || converted[i] == pieces[i]) continue;
            text.Value = converted[i];
            _changed = true;
        }
    }

    private void ConvertAttributes(XElement root)
    {
        foreach (XElement element in root.DescendantsAndSelf())
        {
            foreach (XAttribute attribute in element.Attributes())
            {
                string converted = IsText(element.Name.LocalName, attribute.Name.LocalName)
                    ? ConvertText(attribute.Value)
                    : ConvertNumberFormat(element.Name.LocalName, attribute.Value);
                if (converted != attribute.Value) attribute.Value = converted;
            }
        }
    }

    /// <summary>Text in attributes: list numbers such as 第%1章, watermarks, choices in a form and picture descriptions.</summary>
    private static bool IsText(string element, string attribute) => (element, attribute) switch
    {
        ("lvlText", "val") or ("textpath", "string") or ("listItem", "displayText") => true,
        ("docPr", "descr" or "title") => true,
        _ => false
    };

    private string ConvertText(string text)
    {
        if (_onlyMissed && !_converter.NeedsConversion(text)) return text;
        string converted = _converter.Convert(text);
        _changed |= converted != text;
        return converted;
    }

    /// <summary>Numbers written as 壹貳參 or 壹贰叁 are drawn by Word, so their format changes instead of a text.</summary>
    private string ConvertNumberFormat(string element, string format)
    {
        if (element is not ("numFmt" or "pgNumType")) return format;
        string converted = (_target, format) switch
        {
            (ChineseScript.Traditional, "chineseLegalSimplified") => "ideographLegalTraditional",
            (ChineseScript.Simplified, "ideographLegalTraditional") => "chineseLegalSimplified",
            _ => format
        };
        _changed |= converted != format;
        return converted;
    }
}
