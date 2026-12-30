namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>Formats that a piece of text can have at the same time.</summary>
[Flags]
internal enum MarkdownTextFormat
{
    None = 0,
    Bold = 1,
    Italic = 1 << 1,
    Strikethrough = 1 << 2,
    Underline = 1 << 3,
    Highlight = 1 << 4,
    Superscript = 1 << 5,
    Subscript = 1 << 6,
    Code = 1 << 7
}

/// <summary>Address of a link and the text shown when the pointer is on it.</summary>
internal sealed record MarkdownLink(string Url, string Title = "");

/// <summary>
/// A part of a paragraph with its complete format. Markdown nests formats and Word gives each stretch of text its
/// own; both are read into these pieces, so the two can be compared and written.
/// </summary>
internal abstract record MarkdownInlinePiece(MarkdownTextFormat Format, MarkdownLink? Link);

/// <summary>Text without line breaks.</summary>
internal sealed record MarkdownTextPiece(string Text, MarkdownTextFormat Format = MarkdownTextFormat.None, MarkdownLink? Link = null)
    : MarkdownInlinePiece(Format, Link)
{
    public bool IsCode => Format.HasFlag(MarkdownTextFormat.Code);
}

/// <summary>A new line: a hard one is meant by the author, a soft one only wraps the Markdown source.</summary>
internal sealed record MarkdownBreakPiece(bool IsHard, MarkdownTextFormat Format = MarkdownTextFormat.None, MarkdownLink? Link = null)
    : MarkdownInlinePiece(Format, Link);

internal sealed record MarkdownPicturePiece(
    string Url,
    string AlternativeText,
    string Title = "",
    MarkdownTextFormat Format = MarkdownTextFormat.None,
    MarkdownLink? Link = null)
    : MarkdownInlinePiece(Format, Link);

/// <summary>A formula in LaTeX.</summary>
internal sealed record MarkdownMathPiece(string Latex, MarkdownTextFormat Format = MarkdownTextFormat.None, MarkdownLink? Link = null)
    : MarkdownInlinePiece(Format, Link);

/// <summary>The mark of a footnote in the text. Notes are numbered in the order of their first mark.</summary>
internal sealed record MarkdownNotePiece(int Number, MarkdownTextFormat Format = MarkdownTextFormat.None)
    : MarkdownInlinePiece(Format, null);

/// <summary>The box in front of a task.</summary>
internal sealed record MarkdownCheckBoxPiece(bool IsChecked) : MarkdownInlinePiece(MarkdownTextFormat.None, null);
