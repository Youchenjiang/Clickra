using System.Globalization;
using System.Text;
using Clickra.Core.MarkdownText;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>Addresses of the headings of a document, such as #results for "Results", numbered when they repeat.</summary>
internal sealed class MarkdownHeadingAnchors
{
    private readonly Dictionary<string, int> _used = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HeadingBlock> _headings = new(StringComparer.Ordinal);
    private readonly HashSet<HeadingBlock> _targets = [];

    /// <summary>Collects the headings of a document, by the address GitHub gives them and by an id of their own.</summary>
    public static MarkdownHeadingAnchors Create(MarkdownDocument document)
    {
        var anchors = new MarkdownHeadingAnchors();
        foreach (HeadingBlock heading in document.Descendants<HeadingBlock>())
        {
            anchors._headings.TryAdd(anchors.Next(MarkdownInlineReader.ReadText(heading.Inline)), heading);
            if (heading.TryGetAttributes()?.Id is { Length: > 0 } id) anchors._headings.TryAdd(id, heading);
        }
        foreach (LinkInline link in document.Descendants<LinkInline>())
        {
            if (anchors.Find(link.Url) is { } target) anchors._targets.Add(target);
        }
        return anchors;
    }

    /// <summary>The heading that an address such as "#results" leads to.</summary>
    public HeadingBlock? Find(string? url) =>
        url is ['#', ..] ? _headings.GetValueOrDefault(Uri.UnescapeDataString(url[1..])) : null;

    /// <summary>Whether a link in the document leads to the heading.</summary>
    public bool IsTarget(HeadingBlock heading) => _targets.Contains(heading);

    /// <summary>Address of the next heading with this text.</summary>
    public string Next(string headingText)
    {
        string anchor = Format(headingText);
        int count = _used.GetValueOrDefault(anchor);
        _used[anchor] = count + 1;
        return count == 0 ? anchor : $"{anchor}-{count}";
    }

    private static string Format(string text)
    {
        var anchor = new StringBuilder(text.Length);
        foreach (char ch in text.Trim())
        {
            if (ch == ' ') anchor.Append('-');
            else if (ch is '-' or '_' || char.IsLetterOrDigit(ch) || IsCombining(ch)) anchor.Append(char.ToLowerInvariant(ch));
        }
        return anchor.ToString();
    }

    private static bool IsCombining(char ch) =>
        char.GetUnicodeCategory(ch) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Surrogate;
}
