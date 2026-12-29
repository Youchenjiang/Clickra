namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>Punctuation that must stay with the text before or after it when a line breaks.</summary>
internal static class MarkdownPunctuation
{
    /// <summary>Closing marks, which do not start a line.</summary>
    public const string NoLineStart = "，。、；：？！）」』】》〉〕…—～％,.;:!?)]}%";

    /// <summary>Opening marks, which do not end a line.</summary>
    public const string NoLineEnd = "（「『【《〈〔([{";
}
