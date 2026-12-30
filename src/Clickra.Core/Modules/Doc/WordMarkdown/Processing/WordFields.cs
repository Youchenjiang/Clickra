using System.Text;
using System.Xml.Linq;
using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>
/// Fields, which Word fills in: links, page numbers, tables of contents. A field is an instruction and its last
/// result, and it can go on over several paragraphs.
/// </summary>
internal sealed class WordFields
{
    private sealed class Field
    {
        public StringBuilder Instruction { get; } = new();
        public bool ShowsResult { get; set; }
        public MarkdownLink? Link { get; set; }
    }

    private readonly List<Field> _open = [];

    /// <summary>Whether text at this place is part of the document, and not an instruction or a table of contents.</summary>
    public bool ShowsText => _open.TrueForAll(field => field.ShowsResult);

    /// <summary>The instruction of the innermost field.</summary>
    public string Instruction => _open is [.., var field] ? field.Instruction.ToString() : "";

    public MarkdownLink? Link => _open.FindLast(field => field.Link is not null)?.Link;

    public void ReadMark(XElement mark)
    {
        switch (mark.Attr("fldCharType"))
        {
            case "begin":
                _open.Add(new Field());
                break;
            case "separate" when _open.Count > 0:
                string instruction = _open[^1].Instruction.ToString();
                _open[^1].ShowsResult = !IsContents(instruction);
                _open[^1].Link = ReadLink(instruction);
                break;
            case "end" when _open.Count > 0:
                _open.RemoveAt(_open.Count - 1);
                break;
            default:
                // Not a mark that Word writes.
                break;
        }
    }

    /// <summary>Leaves out the result of the innermost field, because something else stands for it.</summary>
    public void HideResult() => _open[^1].ShowsResult = false;

    public void AddInstruction(string text)
    {
        if (_open.Count > 0) _open[^1].Instruction.Append(text);
    }

    /// <summary>Whether the result only lists places in the document, with page numbers that Markdown does not have.</summary>
    public static bool IsContents(string instruction) => NameOf(instruction) is "TOC" or "INDEX" or "TOA";

    /// <summary>The bookmark at the mark of a note, in an instruction such as: NOTEREF _Ref1 \f \h.</summary>
    public static string? ReadNoteBookmark(string instruction) =>
        NameOf(instruction) == "NOTEREF" ? SplitWords(instruction).Skip(1).FirstOrDefault(word => !word.StartsWith('\\')) : null;

    /// <summary>Reads the address from an instruction such as: HYPERLINK "https://example.com" \o "Example".</summary>
    public static MarkdownLink? ReadLink(string instruction)
    {
        if (NameOf(instruction) != "HYPERLINK") return null;
        string address = "";
        string anchor = "";
        string title = "";
        List<string> words = SplitWords(instruction);
        for (int i = 1; i < words.Count; i++)
        {
            string next = i + 1 < words.Count ? words[i + 1] : "";
            switch (words[i])
            {
                case "\\l":
                    anchor = next;
                    i++;
                    break;
                case "\\o":
                    title = next;
                    i++;
                    break;
                case "\\t":
                    i++;
                    break;
                case ['\\', ..]:
                    break;
                default:
                    address = words[i];
                    break;
            }
        }
        string url = address + (anchor.Length > 0 ? "#" + anchor : "");
        return url.Length > 0 ? new MarkdownLink(url, title) : null;
    }

    private static string NameOf(string instruction) => instruction.Trim().Split(' ', 2)[0].ToUpperInvariant();

    private static List<string> SplitWords(string instruction)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        bool quoted = false;
        foreach (char ch in instruction.Trim() + " ")
        {
            if (ch == '"')
            {
                quoted = !quoted;
            }
            else if (ch != ' ' || quoted)
            {
                word.Append(ch);
            }
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }
        return words;
    }
}
