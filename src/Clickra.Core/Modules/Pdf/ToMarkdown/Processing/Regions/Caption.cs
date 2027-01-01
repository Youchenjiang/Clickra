using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Regions;

/// <summary>What a caption belongs to.</summary>
internal enum CaptionKind
{
    Figure,
    Table,
    Algorithm,
    Listing
}

/// <summary>The text above or below a figure, table or algorithm.</summary>
internal sealed class Caption(CaptionKind kind, List<TextLine> lines)
{
    public CaptionKind Kind { get; } = kind;
    public List<TextLine> Lines { get; } = lines;
    public Box Bounds { get; } = Box.Around(lines.Select(line => line.Bounds));
    public int Column { get; } = lines.Exists(line => line.Column == TextLine.AllColumns) ? TextLine.AllColumns : lines[0].Column;
}

/// <summary>Finds captions by their first words and tells them from sentences that only speak of a figure.</summary>
internal static class CaptionFinder
{
    private const double ClosestLines = 0.75;
    private const double SameSize = 0.12;
    private const double SmallCapitals = 0.28;
    private const double SameLeft = 1.5;
    private const double SameCenter = 3;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    private static readonly Regex Start = new(
        @"^(?:(?<figure>fig(?:ure|\.)?|圖|图|図|그림)|(?<table>table|tab\.|表|표)|(?<algorithm>algorithm|演算法|算法|アルゴリズム|알고리즘)|(?<listing>listing|程式碼|代码|リスト))"
        + @"\s*(?<number>(?:[A-Z]\.?)?\d+(?:[.\-–]\d+)*[a-z]?|[IVXLC]+)(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Patience);

    /// <summary>What follows the number of a caption. A sentence goes on with a small letter: "Figure 1 shows".</summary>
    private static readonly Regex Title = new(@"^(?:\s*$|\s*[:.|：。．—–]|\s+[\p{Lu}\d(\[""“])", RegexOptions.CultureInvariant, Patience);

    /// <summary>A Chinese sentence about a figure goes on with one of these words.</summary>
    private static readonly Regex ChineseSentence = new(
        @"^\s*(?:[為为是列中的和與与及則则、，,顯显說说展呈比給给所可以也將将]|\()", RegexOptions.CultureInvariant, Patience);

    public static bool IsStart(string text) => Start.Match(text) is { Success: true } match && Title.IsMatch(match.Groups["rest"].Value);

    public static List<Caption> Find(List<TextLine> lines, List<Rule> rules)
    {
        var captions = new List<Caption>();
        var used = new HashSet<TextLine>(ReferenceEqualityComparer.Instance);
        foreach (TextLine line in lines)
        {
            if (used.Contains(line) || ReadKind(line, lines) is not { } kind) continue;
            List<TextLine> all = AddFollowingLines(line, lines, rules);
            used.UnionWith(all);
            captions.Add(new Caption(kind, all));
        }
        return captions;
    }

    private static CaptionKind? ReadKind(TextLine line, List<TextLine> lines)
    {
        Match match = Start.Match(line.Text);
        if (!match.Success) return null;
        string rest = match.Groups["rest"].Value;
        bool isCaption = Title.IsMatch(rest) || rest.Length > 0 && WordSpacing.IsWide(rest.TrimStart().FirstOrDefault('a')) && !ChineseSentence.IsMatch(rest);
        if (!isCaption || ContinuesText(line, rest, lines)) return null;
        if (match.Groups["figure"].Success) return CaptionKind.Figure;
        if (match.Groups["table"].Success) return CaptionKind.Table;
        return match.Groups["algorithm"].Success ? CaptionKind.Algorithm : CaptionKind.Listing;
    }

    /// <summary>"Table 3. We also" can be the start of any line of a paragraph. Then the line above ends close to it and is as large.</summary>
    private static bool ContinuesText(TextLine line, string rest, List<TextLine> lines)
    {
        if (rest.TrimStart() is [':' or '：', ..]) return false;
        foreach (TextLine other in lines)
        {
            double step = line.Baseline - other.Baseline;
            bool isRightAbove = step > 0.5 * line.Size && step < 1.35 * line.Size && other.Bounds.SharedWidth(line.Bounds) > 0;
            if (isRightAbove && Math.Abs(other.Size - line.Size) < 0.3 && Math.Abs(other.Bounds.Left - line.Bounds.Left) < SameLeft
                && other.Bounds.Width > 0.8 * line.Bounds.Width && other.IsBold == line.IsBold && !EndsSentence(other.Text))
                return true;
        }
        return false;
    }

    private static bool EndsSentence(string text) => text[^1] is '.' or '。' or ':' or '：' or '!' or '?';

    private static List<TextLine> AddFollowingLines(TextLine first, List<TextLine> lines, List<Rule> rules)
    {
        var caption = new List<TextLine> { first };
        TextLine last = first;
        double? step = null;
        while (FindNext(last, first, lines) is { } next)
        {
            if (rules.Exists(rule => IsBetween(rule, last, next))) break;
            double distance = next.Baseline - last.Baseline;
            if (step is { } usual && distance > usual + 0.25 * last.Size) break;
            bool isTitleBelowNumber = caption.Count == 1 && next.Size >= last.Size * (1 - SmallCapitals);
            if (!isTitleBelowNumber && Math.Abs(next.Size - last.Size) > SameSize * last.Size) break;
            caption.Add(next);
            if (caption.Count > 1 && !(caption.Count == 2 && first.Text.Length < 12)) step ??= distance;
            last = next;
        }
        return caption;
    }

    private static bool IsBetween(Rule rule, TextLine above, TextLine below) =>
        rule.IsHorizontal && rule.Position > above.Baseline && rule.Position < below.Baseline - below.Size / 2 && rule.Box.SharedWidth(below.Bounds) > 0;

    private static TextLine? FindNext(TextLine last, TextLine first, List<TextLine> lines)
    {
        TextLine? next = null;
        foreach (TextLine line in lines)
        {
            double gap = line.Bounds.Top - last.Bounds.Bottom;
            if (line.Baseline <= last.Baseline + 0.5 * last.Size || gap > ClosestLines * last.Size || line.Bounds.SharedWidth(last.Bounds) <= 0) continue;
            bool isAligned = Math.Abs(line.Bounds.Left - first.Bounds.Left) < SameLeft
                || Math.Abs(line.Bounds.Left - last.Bounds.Left) < SameLeft
                || Math.Abs(line.Bounds.CenterX - first.Bounds.CenterX) < SameCenter
                || line.Bounds.Left > first.Bounds.Left && line.Bounds.Right <= first.Bounds.Right + SameLeft && line.Bounds.Left < first.Bounds.Left + 8 * first.Size;
            if (isAligned && (next is null || line.Baseline < next.Baseline)) next = line;
        }
        return next is not null && IsStart(next.Text) ? null : next;
    }
}
