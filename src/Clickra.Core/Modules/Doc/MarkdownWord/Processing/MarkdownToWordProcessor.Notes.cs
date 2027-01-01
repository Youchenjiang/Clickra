using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Clickra.Core.MarkdownText;
using Clickra.Core.Modules.Doc.Shared.Processing;
using Markdig.Extensions.Footnotes;
using Markdig.Syntax;

namespace Clickra.Core.Modules.Doc.MarkdownWord.Processing;

public sealed partial class MarkdownToWordProcessor
{
    /// <summary>Footnotes, which Word keeps in a part of their own and shows at the foot of the page.</summary>
    private sealed partial class DocxWriter
    {
        private const string NotesFileName = "footnotes.xml";
        private const string NoteTextStyleName = "FootnoteText";
        private const string NoteReferenceStyleName = "FootnoteReference";
        private const double NoteTextScale = 0.85;

        private readonly List<Relationship> _noteRelationships = new();
        private bool _writesNotes;
        private bool _hasNotes;

        /// <summary>Notes with more than one mark in the text, and whether the first one is written.</summary>
        private readonly Dictionary<int, bool> _repeatedNotes = new();

        private void FindRepeatedNotes(MarkdownDocument document)
        {
            foreach (var marks in document.Descendants<FootnoteLink>().Where(mark => !mark.IsBackLink).GroupBy(mark => mark.Footnote.Order)
                .Where(marks => marks.Skip(1).Any()))
            {
                _repeatedNotes[marks.Key] = false;
            }
        }

        /// <summary>
        /// A note has one mark in Word. Where the text has it again, a field repeats the number, as Word does for a
        /// cross-reference to a footnote.
        /// </summary>
        private object[] CreateNoteReference(int number, XElement run)
        {
            if (!_repeatedNotes.TryGetValue(number, out bool isWritten)) return [run];
            string name = WordMarks.Note + number;
            if (isWritten)
            {
                run.Element(W + "footnoteReference")!.ReplaceWith(CreateText(number.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                return [new XElement(W + "fldSimple", new XAttribute(W + "instr", $" NOTEREF {name} \\f \\h "), run)];
            }
            _repeatedNotes[number] = true;
            object[] bookmark = CreateBookmark(name);
            return [bookmark[0], run, bookmark[1]];
        }

        private XElement? CreateNotes(MarkdownDocument document)
        {
            List<Footnote> notes = document.OfType<FootnoteGroup>().SelectMany(group => group.OfType<Footnote>())
                .Where(note => note.Order > 0).OrderBy(note => note.Order).ToList();
            _hasNotes = notes.Count > 0;
            if (!_hasNotes) return null;

            _writesNotes = true;
            var root = new XElement(W + "footnotes",
                new XAttribute(XNamespace.Xmlns + "w", W),
                new XAttribute(XNamespace.Xmlns + "r", R),
                CreateNoteSeparator(-1, "separator"),
                CreateNoteSeparator(0, "continuationSeparator"),
                notes.Select(CreateNote));
            _writesNotes = false;
            WordPropertyOrder.Apply(root);
            return root;
        }

        private XElement CreateNote(Footnote note)
        {
            var element = new XElement(W + "footnote", new XAttribute(W + "id", note.Order));
            foreach (Block block in note)
            {
                if (block is ParagraphBlock paragraph) element.Add(CreateInlineParagraph(paragraph.Inline, NoteTextStyleName));
                else RenderBlock(block, element, 0);
            }
            if (element.Elements().FirstOrDefault()?.Name != W + "p") element.AddFirst(CreateTextParagraph("", NoteTextStyleName));

            element.Elements().First().Element(W + "pPr")!.AddAfterSelf(
                new XElement(W + "r", new XElement(W + "rPr", RunStyle(NoteReferenceStyleName)), new XElement(W + "footnoteRef")),
                CreateRun(" ", MarkdownTextFormats.None));
            return element;
        }

        private static XElement CreateNoteSeparator(int id, string kind) => new(W + "footnote",
            new XAttribute(W + "type", kind),
            new XAttribute(W + "id", id),
            new XElement(W + "p", new XElement(W + "r", new XElement(W + kind))));

        private void WriteNotes(ZipArchive archive, XElement notes)
        {
            WriteXml(archive, "word/" + NotesFileName, new XDocument(new XDeclaration("1.0", XmlEncodingName, "yes"), notes));
            if (_noteRelationships.Count == 0) return;
            XNamespace rel = "http://schemas.openxmlformats.org/package/2006/relationships";
            WriteXml(archive, $"word/_rels/{NotesFileName}.rels", new XDocument(
                new XDeclaration("1.0", XmlEncodingName, "yes"),
                new XElement(rel + "Relationships", _noteRelationships.Select(CreateRelationship))));
        }
    }
}
