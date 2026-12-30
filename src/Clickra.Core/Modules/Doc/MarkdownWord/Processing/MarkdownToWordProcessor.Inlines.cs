using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Clickra.Core.Modules.Doc.Shared.Processing;
using Markdig.Extensions.Alerts;
using Markdig.Extensions.Mathematics;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Clickra.Core.Modules.Doc.MarkdownWord.Processing;

public sealed partial class MarkdownToWordProcessor
{
    /// <summary>The text of paragraphs: formats, links, pictures and what else stands in a line.</summary>
    private sealed partial class DocxWriter
    {
        private const string CodeStyleName = "CodeBlock";
        private const string InlineCodeStyleName = "InlineCode";
        private const string MathStyleName = "Math";
        private const string MathBlockStyleName = "MathBlock";
        private const string AlertTitleStyleName = "AlertTitle";
        private const string PictureLinkStyleName = "PictureLink";
        private const string MathFont = "Cambria Math";
        private const string SymbolFont = "Segoe UI Symbol";
        private const int MaxPictureNameLength = 240;

        private static readonly Regex CodeLanguage = new(
            @"^[A-Za-z0-9][A-Za-z0-9+#._-]{0,39}$",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));

        private readonly Dictionary<string, string> _codeStyles = new(StringComparer.Ordinal);
        private readonly Dictionary<HeadingBlock, string> _headingBookmarks = new();
        private MarkdownHeadingAnchors _anchors = new();
        private string? _frontMatter;
        private int _nextBookmarkId = 1;

        private XElement CreateHeading(HeadingBlock heading, string style, int indentTwips = 0)
        {
            XElement paragraph = CreateInlineParagraph(heading.Inline, style, indentTwips: indentTwips);
            if (_anchors.IsTarget(heading))
                paragraph.Element(W + "pPr")!.AddAfterSelf(CreateBookmark(HeadingBookmark(heading)));
            return paragraph;
        }

        /// <summary>A link can stand before the heading that it leads to, so either of them gives the name.</summary>
        private string HeadingBookmark(HeadingBlock heading)
        {
            if (!_headingBookmarks.TryGetValue(heading, out string? name))
                _headingBookmarks[heading] = name = $"_Heading{_headingBookmarks.Count + 1}";
            return name;
        }

        private object[] CreateBookmark(string name)
        {
            int id = _nextBookmarkId++;
            return
            [
                new XElement(W + "bookmarkStart", new XAttribute(W + "id", id), new XAttribute(W + "name", name)),
                new XElement(W + "bookmarkEnd", new XAttribute(W + "id", id))
            ];
        }

        private XElement CreateAlertTitle(AlertBlock alert, int indentTwips)
        {
            string kind = alert.Kind.ToString();
            return CreateTextParagraph(kind[..1].ToUpperInvariant() + kind[1..].ToLowerInvariant(), AlertTitleStyleName, indentTwips);
        }

        private void AppendCode(CodeBlock code, XElement parent, int indentTwips)
        {
            string style = code switch
            {
                MathBlock => MathBlockStyleName,
                FencedCodeBlock { Info: { Length: > 0 } language } => CodeStyleOf(language),
                _ => CodeStyleName
            };
            parent.Add(CreateCodeParagraph(code.Lines.ToString(), style, indentTwips));
        }

        /// <summary>Every language has a style of its own, which looks the same as any other code.</summary>
        private string CodeStyleOf(string language)
        {
            if (!CodeLanguage.IsMatch(language)) return CodeStyleName;
            if (!_codeStyles.TryGetValue(language, out string? style))
                _codeStyles[language] = style = CodeStyleName + (_codeStyles.Count + 1);
            return style;
        }

        private void AppendInlines(XElement paragraph, ContainerInline? inline)
        {
            XElement? hyperlink = null;
            MarkdownLink? link = null;
            foreach (MarkdownInlinePiece piece in MarkdownInlineReader.Read(inline))
            {
                XElement? run = CreatePieceRun(piece, out MarkdownLink? target);
                if (run is null) continue;
                if (target != link || hyperlink is null)
                {
                    hyperlink = target is null ? null : CreateHyperlink(target);
                    if (hyperlink is not null) paragraph.Add(hyperlink);
                    link = target;
                }
                (hyperlink ?? paragraph).Add(piece is MarkdownNotePiece note ? CreateNoteReference(note.Number, run) : run);
            }
        }

        private XElement? CreatePieceRun(MarkdownInlinePiece piece, out MarkdownLink? link)
        {
            link = CanLink(piece.Link) ? piece.Link : null;
            string? color = link is null ? null : _template.Palette.Accent.Hex;
            switch (piece)
            {
                case MarkdownTextPiece text:
                    return CreateRun(text.Text, text.Format, color);
                case MarkdownBreakPiece lineBreak:
                    // Both look the same in Word. Naming the kind of break, which is the usual one, marks a soft one.
                    return CreateRun(
                        new XElement(W + "br", lineBreak.IsHard ? null : new XAttribute(W + "type", "textWrapping")),
                        lineBreak.Format, color);
                case MarkdownPicturePiece picture:
                    return CreatePictureRun(picture) ?? CreatePictureText(picture, ref link);
                case MarkdownMathPiece math:
                    return CreateRun(CreateText(math.Latex), math.Format, color, MathStyleName);
                case MarkdownNotePiece note:
                    return new XElement(W + "r",
                        new XElement(W + "rPr", RunStyle(NoteReferenceStyleName)),
                        new XElement(W + "footnoteReference", new XAttribute(W + "id", note.Number)));
                case MarkdownCheckBoxPiece box:
                    return CreateCheckBox(box.IsChecked);
                default:
                    return null;
            }
        }

        private bool CanLink(MarkdownLink? link) => link is not null && (IsWebUrl(link.Url) || IsMailUrl(link.Url)
            || IsRelativeUrl(link.Url) || _anchors.Find(link.Url) is not null);

        private static bool IsMailUrl(string url) => url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);

        /// <summary>An address next to the document. Word opens it from the folder of the document.</summary>
        private static bool IsRelativeUrl(string url) =>
            url.Length > 0 && url[0] is not ('#' or '/' or '\\') && Uri.TryCreate(url, UriKind.Relative, out _)
            && !url.Contains(':', StringComparison.Ordinal);

        private XElement CreateHyperlink(MarkdownLink link)
        {
            var hyperlink = new XElement(W + "hyperlink");
            if (_anchors.Find(link.Url) is { } heading)
            {
                hyperlink.Add(new XAttribute(W + "anchor", HeadingBookmark(heading)));
            }
            else
            {
                string id = AddRelationship(
                    "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink",
                    link.Url.Replace(" ", "%20", StringComparison.Ordinal),
                    external: true);
                hyperlink.Add(new XAttribute(R + "id", id));
            }
            hyperlink.Add(new XAttribute(W + "history", "1"));
            if (link.Title.Length > 0) hyperlink.Add(new XAttribute(W + "tooltip", link.Title));
            return hyperlink;
        }

        private XElement CreateRun(string text, MarkdownTextFormats format, string? colorHex = null) =>
            CreateRun(CreateText(text), format, colorHex);

        private XElement CreateRun(XElement content, MarkdownTextFormats format, string? colorHex, string? style = null)
        {
            bool code = format.HasFlag(MarkdownTextFormats.Code);
            var rPr = new XElement(W + "rPr");
            if (style is not null || code) rPr.Add(RunStyle(style ?? InlineCodeStyleName));
            // A style brings its own font.
            if (style is null) rPr.Add(CreateRunFonts(code ? _template.Typography.MonospaceFont : _template.Typography.LatinFont));
            if (code)
            {
                AddRunSize(rPr, _inlineCodeSizePoints);
                rPr.Add(new XElement(W + "shd", new XAttribute(W + "val", ClearShadingValue), new XAttribute(W + "fill", "F1F5F9")));
            }
            if (format.HasFlag(MarkdownTextFormats.Bold)) rPr.Add(new XElement(W + "b"));
            if (format.HasFlag(MarkdownTextFormats.Italic)) rPr.Add(new XElement(W + "i"));
            if (format.HasFlag(MarkdownTextFormats.Strikethrough)) rPr.Add(new XElement(W + "strike"));
            if (format.HasFlag(MarkdownTextFormats.Underline)) rPr.Add(new XElement(W + "u", new XAttribute(W + "val", SingleBorderValue)));
            if (format.HasFlag(MarkdownTextFormats.Highlight)) rPr.Add(new XElement(W + "highlight", new XAttribute(W + "val", "yellow")));
            if (VerticalAlignmentOf(format) is { } alignment) rPr.Add(new XElement(W + "vertAlign", new XAttribute(W + "val", alignment)));
            if (!string.IsNullOrEmpty(colorHex)) rPr.Add(new XElement(W + ColorAttributeName, new XAttribute(W + "val", colorHex)));
            return new XElement(W + "r", rPr, content);
        }

        private static string? VerticalAlignmentOf(MarkdownTextFormats format)
        {
            if (format.HasFlag(MarkdownTextFormats.Superscript)) return "superscript";
            return format.HasFlag(MarkdownTextFormats.Subscript) ? "subscript" : null;
        }

        /// <summary>One line of a code block, whose shading belongs to the paragraph.</summary>
        private XElement CreateCodeLine(string text, string colorHex)
        {
            var rPr = new XElement(W + "rPr", CreateRunFonts(_template.Typography.MonospaceFont));
            AddRunSize(rPr, _layout.CodeFontSizePoints);
            rPr.Add(new XElement(W + ColorAttributeName, new XAttribute(W + "val", colorHex)));
            return new XElement(W + "r", rPr, CreateText(text));
        }

        private XElement CreateCheckBox(bool isChecked) => new(W + "r",
            new XElement(W + "rPr", CreateRunFonts(SymbolFont, SymbolFont)),
            CreateText(isChecked ? "\u2611" : "\u2610"));

        private XElement CreateRunFonts(string latin, string? eastAsia = null) => new(W + "rFonts",
            new XAttribute(W + "ascii", latin),
            new XAttribute(W + "hAnsi", latin),
            new XAttribute(W + "eastAsia", eastAsia ?? WordFontName(_template.Typography.CjkFont)));

        private static void AddRunSize(XElement runProperties, double points) => runProperties.Add(
            new XElement(W + "sz", new XAttribute(W + "val", HalfPoints(points))),
            new XElement(W + "szCs", new XAttribute(W + "val", HalfPoints(points))));

        private static XElement CreateText(string text) =>
            new(W + "t", new XAttribute(XNamespace.Xml + SpaceAttributeName, "preserve"), text);

        private static XElement RunStyle(string style) => new(W + "rStyle", new XAttribute(W + "val", style));

        /// <summary>
        /// Shows the text of a picture that is not on this computer, as a link to the picture. Nothing is downloaded.
        /// </summary>
        private XElement CreatePictureText(MarkdownPicturePiece picture, ref MarkdownLink? link)
        {
            string text = new[] { picture.AlternativeText, picture.Title, picture.Url, "image" }.First(value => value.Length > 0);
            var target = new MarkdownLink(picture.Url, picture.Title);
            if (link is not null || !CanLink(target)) return CreateRun(text, picture.Format, link is null ? null : _template.Palette.Accent.Hex);
            link = target;
            return CreateRun(CreateText(text), picture.Format, _template.Palette.Accent.Hex, PictureLinkStyleName);
        }

        private XElement? CreatePictureRun(MarkdownPicturePiece source)
        {
            if (!TryResolveLocalImagePath(source.Url, out string path)) return null;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            string contentType = GetImageContentType(path);
            if (contentType.Length == 0) return null;

            string fileName = $"image{_images.Count + 1}{extension}";
            string id = AddRelationship(
                "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image",
                "media/" + fileName,
                external: false);
            _images.Add(new ImagePart(path, fileName, contentType));

            (long cx, long cy) = GetImageExtent(path);
            var picture = new XElement(PIC + "pic",
                new XElement(PIC + "nvPicPr",
                    new XElement(PIC + "cNvPr", new XAttribute("id", 0), new XAttribute("name", fileName)),
                    new XElement(PIC + "cNvPicPr")),
                new XElement(PIC + "blipFill",
                    new XElement(A + "blip", new XAttribute(R + "embed", id)),
                    new XElement(A + "stretch", new XElement(A + "fillRect"))),
                new XElement(PIC + "spPr",
                    new XElement(A + "xfrm",
                        new XElement(A + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                        new XElement(A + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                    new XElement(A + "prstGeom", new XAttribute("prst", "rect"), new XElement(A + "avLst"))));
            return new XElement(W + "r", new XElement(W + "drawing",
                new XElement(WP + "inline",
                    new XElement(WP + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                    new XElement(WP + "docPr",
                        new XAttribute("id", _images.Count),
                        new XAttribute("name", PictureName(source.Url, path)),
                        source.AlternativeText.Length > 0 ? new XAttribute("descr", source.AlternativeText) : null,
                        source.Title.Length > 0 ? new XAttribute("title", source.Title) : null),
                    new XElement(A + "graphic",
                        new XElement(A + "graphicData",
                            new XAttribute("uri", "http://schemas.openxmlformats.org/drawingml/2006/picture"),
                            picture)))));
        }

        /// <summary>
        /// The address in the Markdown file, which Word shows as the name of the picture. Of a complete path only the
        /// file name stays, so that the folders of this computer do not go into the document.
        /// </summary>
        private static string PictureName(string url, string path)
        {
            string name = Uri.UnescapeDataString(url);
            return Path.IsPathRooted(name) || name.Contains(':', StringComparison.Ordinal) || name.Length > MaxPictureNameLength
                ? Path.GetFileName(path)
                : name;
        }

        /// <summary>
        /// Word draws two tables, or two shaded paragraphs, as one when nothing stands between them. Quotes are tables too.
        /// </summary>
        private void KeepNeighborsApart(XElement root)
        {
            List<XElement> crowded = root.Descendants()
                .Where(element => IsBoxed(element) && element.NextNode is XElement next && IsBoxed(next) && next.Name == element.Name)
                .ToList();
            foreach (XElement element in crowded)
                element.AddAfterSelf(CreateGapParagraph(Math.Max(MinNeighborGapPoints, _layout.SurroundingGapPoints)));
        }

        private const double MinNeighborGapPoints = 2;

        private static bool IsBoxed(XElement element) =>
            element.Name == W + "tbl" || (element.Name == W + "p" && element.Element(W + "pPr")?.Element(W + "pBdr")?.Element(W + "top") is not null);

        private void AddTextStyles(XElement styles)
        {
            styles.Add(
                CreateCharacterStyle(InlineCodeStyleName, WordMarks.InlineCodeStyle, CreateRunFonts(_template.Typography.MonospaceFont)),
                CreateCharacterStyle(MathStyleName, WordMarks.MathStyle, CreateRunFonts(MathFont)),
                CreateCharacterStyle(PictureLinkStyleName, WordMarks.PictureLinkStyle, CreateRunFonts(_template.Typography.LatinFont)),
                CreateCharacterStyle(NoteReferenceStyleName, "footnote reference",
                    new XElement(W + "vertAlign", new XAttribute(W + "val", "superscript"))),
                CreateParagraphStyle(NoteTextStyleName, "footnote text", _layout.BodySizePoints * NoteTextScale, _template.Palette.Body.Hex, false,
                    lineHeightPoints: _layout.BodyLineHeightPoints * NoteTextScale, afterPoints: 0),
                CreateParagraphStyle(AlertTitleStyleName, WordMarks.AlertTitleStyle, _layout.BodySizePoints, _template.Palette.Strong.Hex, true,
                    keepNext: true),
                CreateDerivedStyle(MathBlockStyleName, WordMarks.MathBlockStyle, CodeStyleName));
            foreach ((string language, string style) in _codeStyles)
                styles.Add(CreateDerivedStyle(style, $"{WordMarks.CodeStyle} {language}", CodeStyleName));
        }

        private static XElement CreateCharacterStyle(string id, string name, XElement property) => new(W + "style",
            new XAttribute(W + "type", "character"),
            new XAttribute(W + "styleId", id),
            new XElement(W + "name", new XAttribute(W + "val", name)),
            new XElement(W + "rPr", property));

        /// <summary>A paragraph style that looks like another one and has a name of its own.</summary>
        private static XElement CreateDerivedStyle(string id, string name, string basedOn) => new(W + "style",
            new XAttribute(W + "type", "paragraph"),
            new XAttribute(W + "styleId", id),
            new XElement(W + "name", new XAttribute(W + "val", name)),
            new XElement(W + "basedOn", new XAttribute(W + "val", basedOn)));
    }
}
