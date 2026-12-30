namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Slides;

/// <summary>The fixed parts every presentation needs: an empty master, one blank layout and a plain theme.</summary>
internal static class PresentationTemplate
{
    private const string Header = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";

    private const string Namespaces =
        "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" " +
        "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" " +
        "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";

    private const string EmptyTree =
        """<p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree>""";

    private const string DefaultText =
        """<a:lvl1pPr><a:defRPr sz="1800"><a:solidFill><a:schemeClr val="tx1"/></a:solidFill><a:latin typeface="+mn-lt"/><a:ea typeface="+mn-ea"/><a:cs typeface="+mn-cs"/></a:defRPr></a:lvl1pPr>""";

    public const string Master = Header +
        "<p:sldMaster " + Namespaces + ">" +
        """<p:cSld><p:bg><p:bgPr><a:solidFill><a:schemeClr val="bg1"/></a:solidFill><a:effectLst/></p:bgPr></p:bg>""" + EmptyTree + "</p:cSld>" +
        """<p:clrMap bg1="lt1" tx1="dk1" bg2="lt2" tx2="dk2" accent1="accent1" accent2="accent2" accent3="accent3" accent4="accent4" accent5="accent5" accent6="accent6" hlink="hlink" folHlink="folHlink"/>""" +
        """<p:sldLayoutIdLst><p:sldLayoutId id="2147483649" r:id="rId1"/></p:sldLayoutIdLst>""" +
        "<p:txStyles><p:titleStyle>" + DefaultText + "</p:titleStyle><p:bodyStyle>" + DefaultText +
        "</p:bodyStyle><p:otherStyle>" + DefaultText + "</p:otherStyle></p:txStyles></p:sldMaster>";

    public const string BlankLayout = Header +
        "<p:sldLayout " + Namespaces + """ type="blank" preserve="1"><p:cSld name="Blank">""" + EmptyTree +
        "</p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>";

    private const string FlatFill = """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>""";
    private const string FlatLine = """<a:ln w="9525">""" + FlatFill + "</a:ln>";
    private const string NoEffect = "<a:effectStyle><a:effectLst/></a:effectStyle>";

    public const string Theme = Header +
        """<a:theme xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" name="Clickra"><a:themeElements>""" +
        """<a:clrScheme name="Clickra"><a:dk1><a:sysClr val="windowText" lastClr="000000"/></a:dk1><a:lt1><a:sysClr val="window" lastClr="FFFFFF"/></a:lt1>""" +
        """<a:dk2><a:srgbClr val="44546A"/></a:dk2><a:lt2><a:srgbClr val="E7E6E6"/></a:lt2><a:accent1><a:srgbClr val="4472C4"/></a:accent1>""" +
        """<a:accent2><a:srgbClr val="ED7D31"/></a:accent2><a:accent3><a:srgbClr val="A5A5A5"/></a:accent3><a:accent4><a:srgbClr val="FFC000"/></a:accent4>""" +
        """<a:accent5><a:srgbClr val="5B9BD5"/></a:accent5><a:accent6><a:srgbClr val="70AD47"/></a:accent6><a:hlink><a:srgbClr val="0563C1"/></a:hlink>""" +
        """<a:folHlink><a:srgbClr val="954F72"/></a:folHlink></a:clrScheme>""" +
        """<a:fontScheme name="Clickra"><a:majorFont><a:latin typeface="Arial"/><a:ea typeface=""/><a:cs typeface=""/></a:majorFont>""" +
        """<a:minorFont><a:latin typeface="Arial"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont></a:fontScheme>""" +
        """<a:fmtScheme name="Clickra"><a:fillStyleLst>""" + FlatFill + FlatFill + FlatFill + "</a:fillStyleLst><a:lnStyleLst>" +
        FlatLine + FlatLine + FlatLine + "</a:lnStyleLst><a:effectStyleLst>" + NoEffect + NoEffect + NoEffect +
        "</a:effectStyleLst><a:bgFillStyleLst>" + FlatFill + FlatFill + FlatFill +
        "</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>";
}
