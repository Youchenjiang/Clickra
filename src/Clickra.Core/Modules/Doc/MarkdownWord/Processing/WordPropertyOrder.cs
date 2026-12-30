using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.MarkdownWord.Processing;

/// <summary>
/// Puts paragraph, run, table and cell properties in the order that the Word file format prescribes.
/// Word may ignore a property that stands in the wrong place, or refuse the file.
/// </summary>
internal static class WordPropertyOrder
{
    private static readonly Dictionary<string, string[]> OrderByContainer = new(StringComparer.Ordinal)
    {
        ["pPr"] =
        [
            "pStyle", "keepNext", "keepLines", "pageBreakBefore", "widowControl", "numPr", "pBdr", "shd", "tabs",
            "spacing", "ind", "jc", "outlineLvl", "rPr", "sectPr"
        ],
        ["rPr"] = [
            "rStyle", "rFonts", "b", "bCs", "i", "iCs", "strike", "color", "sz", "szCs", "highlight", "u", "shd", "vertAlign"
        ],
        ["tblPr"] = ["tblStyle", "tblW", "jc", "tblInd", "tblBorders", "shd", "tblLayout", "tblCellMar"],
        ["tblBorders"] = ["top", "left", "bottom", "right", "insideH", "insideV"],
        ["tcPr"] = ["tcW", "tcBorders", "shd", "tcMar", "vAlign"]
    };

    /// <summary>Sorts the properties below the given element. Elements with the same name keep their order.</summary>
    public static void Apply(XElement root)
    {
        foreach (XElement container in root.Descendants().Where(element => OrderByContainer.ContainsKey(element.Name.LocalName)).ToList())
        {
            string[] order = OrderByContainer[container.Name.LocalName];
            List<XElement> sorted = container.Elements().OrderBy(element => IndexOf(order, element)).ToList();
            container.ReplaceNodes(sorted);
        }
    }

    /// <summary>A property that is not listed goes last, where a schema check reports it.</summary>
    private static int IndexOf(string[] order, XElement element)
    {
        int index = Array.IndexOf(order, element.Name.LocalName);
        return index < 0 ? order.Length : index;
    }
}
