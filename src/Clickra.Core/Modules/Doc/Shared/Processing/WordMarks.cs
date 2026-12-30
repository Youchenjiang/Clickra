namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>
/// Names that Clickra gives to parts of a Word document made from Markdown. They keep what the look of a document
/// does not show, such as the language of a code block, so the document can become the same Markdown again.
/// </summary>
internal static class WordMarks
{
    /// <summary>Style of a code block. The language follows the name: "Code Block python".</summary>
    public const string CodeStyle = "Code Block";
    public const string InlineCodeStyle = "Inline Code";
    public const string MathStyle = "Math";
    public const string MathBlockStyle = "Math Block";
    public const string AlertTitleStyle = "Alert Title";

    /// <summary>A link in place of a picture that is not on this computer.</summary>
    public const string PictureLinkStyle = "Picture Link";

    /// <summary>A caption that is also the alternative text of the picture above it.</summary>
    public const string PictureCaptionStyle = "Picture Caption";

    /// <summary>Bookmarks at a horizontal rule that is not drawn. Word hides names with an underscore in front.</summary>
    public const string RuleBefore = "_RuleBefore";
    public const string RuleAfter = "_RuleAfter";

    /// <summary>Bookmark at the first mark of a note that has more than one.</summary>
    public const string Note = "_Note";
}
