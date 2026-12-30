using System.Globalization;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Doc.Shared.Processing;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Bullets and numbers that were typed in front of the text instead of being drawn by Word.</summary>
internal static class WordTypedNumber
{
    private const string ListId = "typed";

    private static readonly Regex Sign = new(
        @"^\s*(?:(?<bullet>[•◦●○▪■‣·–-])|(?<number>[0-9]{1,3})[.)])\s+(?=\S)",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Takes the bullet or number off the text. Returns null when the text has none.</summary>
    public static WordNumber? Take(List<MarkdownInlinePiece> pieces, int indent)
    {
        if (pieces is not [MarkdownTextPiece { Format: MarkdownTextFormats.None } first, ..]) return null;
        // The sign and the text after it can have different formats.
        string next = pieces.Count > 1 && pieces[1] is not MarkdownBreakPiece ? "x" : "";
        Match match = Sign.Match(first.Text + next);
        if (!match.Success) return null;

        string rest = first.Text[Math.Min(match.Length, first.Text.Length)..];
        if (rest.Length > 0) pieces[0] = first with { Text = rest };
        else pieces.RemoveAt(0);
        bool isBullet = match.Groups["bullet"].Success;
        int value = isBullet ? 0 : int.Parse(match.Groups["number"].Value, CultureInfo.InvariantCulture);
        // Only the indent tells the level of a typed list.
        return new WordNumber(ListId + indent, 0, isBullet, first.Text[..^rest.Length].Trim(), value, FitsMarkdown: true);
    }
}
