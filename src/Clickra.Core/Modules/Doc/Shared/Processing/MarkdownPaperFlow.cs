using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>What a paper-flow item is, so each renderer picks the matching style.</summary>
internal enum MarkdownFlowKind
{
    Title,
    Block,
    Table,
    Figure
}

/// <summary>Size of a picture in points when it is not scaled.</summary>
internal readonly record struct MarkdownPictureSize(double WidthPoints, double HeightPoints)
{
    /// <summary>Converts pixels to points; pictures without a usable resolution count as 96 dpi.</summary>
    public static MarkdownPictureSize FromPixels(double width, double height, double horizontalDpi, double verticalDpi) =>
        new(width * 72d / Math.Max(horizontalDpi, 96), height * 72d / Math.Max(verticalDpi, 96));

    /// <summary>Shrinks the picture to the given space. Small pictures keep their size.</summary>
    public MarkdownPictureSize FitInto(double maxWidth, double maxHeight)
    {
        double scale = Math.Min(1, Math.Min(maxWidth / Math.Max(WidthPoints, 0.01), maxHeight / Math.Max(HeightPoints, 0.01)));
        return new(WidthPoints * scale, HeightPoints * scale);
    }
}

/// <summary>One top-level item of a paper and whether it goes across the page or stays in a column.</summary>
internal sealed record MarkdownFlowItem(MarkdownFlowKind Kind, Block Block, bool AcrossPage)
{
    /// <summary>Caption of a table (shown above it) or a figure (shown below it).</summary>
    public ContainerInline? Caption { get; init; }

    /// <summary>Address of the picture when <see cref="Kind"/> is a figure.</summary>
    public string? PictureUrl { get; init; }
}

/// <summary>
/// Decides where each part of a Markdown document goes in a paper with columns. PDF and Word output both
/// follow this plan, so the same document breaks across the page at the same places.
/// </summary>
internal static class MarkdownPaperFlow
{
    /// <summary>Cell text longer than this no longer widens its table column.</summary>
    public const double MaxTableCellUnits = 34;

    /// <summary>Body lines left free below a picture as tall as the page, so its caption fits on the same page.</summary>
    public const int CaptionRoomLines = 6;

    /// <summary>Tables with at least this many columns use smaller text.</summary>
    public const int DenseTableColumns = 7;

    private const double DenseTableTextScale = 7.5 / 8.5;
    private const int MaxRowsKeptTogether = 10;
    private const int MaxCaptionLength = 160;

    private static readonly Regex CaptionStart = new(
        @"^(?:表|圖|图|table|fig(?:ure|\.)?)\s*[0-9]+(?:[.\-][0-9]+)*(?<mark>\s*[.:：．、—–-])?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex PlaceholderPictureText = new(
        @"^(?:image|img|picture|photo|screenshot|圖片|图片|截圖|截图)?[\s_-]*[0-9_-]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Text scale of a table with the given number of columns.</summary>
    public static double TableTextScale(int columnCount) =>
        columnCount >= DenseTableColumns ? DenseTableTextScale : 1;

    /// <summary>Plans the top-level items of a document.</summary>
    /// <param name="document">Parsed Markdown.</param>
    /// <param name="columns">Column settings of the template.</param>
    /// <param name="columnWidth">Width of one column in points.</param>
    /// <param name="measurePicture">Returns the size of a local picture, or null when it cannot be shown.</param>
    public static IReadOnlyList<MarkdownFlowItem> Plan(
        MarkdownDocument document,
        MarkdownColumnLayout columns,
        double columnWidth,
        Func<string, MarkdownPictureSize?> measurePicture)
    {
        List<Block> blocks = document.Where(block => block is not ThematicBreakBlock).ToList();
        var items = new List<MarkdownFlowItem>(blocks.Count);
        bool titleFound = false;
        int next = 0;
        while (next < blocks.Count)
        {
            Block block = blocks[next++];
            if (!titleFound && block is HeadingBlock { Level: 1 })
            {
                titleFound = true;
                items.Add(new MarkdownFlowItem(MarkdownFlowKind.Title, block, AcrossPage: true));
            }
            else if (block is Table table)
            {
                items.Add(PlanTable(table, columns, items));
            }
            else if (block is ParagraphBlock paragraph && FindOnlyPicture(paragraph) is { Url: not null } picture
                && measurePicture(picture.Url) is { } size)
            {
                ContainerInline? caption = FindFigureCaption(picture, blocks.ElementAtOrDefault(next), out bool usesNext);
                if (usesNext) next++;
                bool across = size.WidthPoints > columnWidth
                    && size.WidthPoints / Math.Max(size.HeightPoints, 0.01) > columns.WidePictureRatio;
                items.Add(new MarkdownFlowItem(MarkdownFlowKind.Figure, block, across) { Caption = caption, PictureUrl = picture.Url });
            }
            else
            {
                items.Add(new MarkdownFlowItem(MarkdownFlowKind.Block, block, AcrossPage: false));
            }
        }
        KeepHeadingsWithWideItems(items);
        return items;
    }

    /// <summary>A short table moves to the next column or page as a whole; a long one breaks between rows.</summary>
    public static bool StaysTogether(Table table) => table.Count <= MaxRowsKeptTogether;

    /// <summary>Largest number of cells in one row of a table.</summary>
    public static int CountColumns(Table table) =>
        table.OfType<TableRow>().Select(row => row.Count).DefaultIfEmpty(0).Max();

    private static MarkdownFlowItem PlanTable(Table table, MarkdownColumnLayout columns, List<MarkdownFlowItem> items)
    {
        ContainerInline? caption = null;
        if (items.Count > 0 && items[^1] is { Kind: MarkdownFlowKind.Block, Block: ParagraphBlock previous } && IsCaption(previous))
        {
            caption = previous.Inline;
            items.RemoveAt(items.Count - 1);
        }
        return new MarkdownFlowItem(MarkdownFlowKind.Table, table, CountColumns(table) >= columns.WideTableColumns) { Caption = caption };
    }

    /// <summary>A heading right above a wide item goes across the page with it instead of staying alone in a column.</summary>
    private static void KeepHeadingsWithWideItems(List<MarkdownFlowItem> items)
    {
        for (int i = items.Count - 2; i >= 0; i--)
        {
            if (items[i] is { AcrossPage: false, Block: HeadingBlock } && items[i + 1].AcrossPage)
                items[i] = items[i] with { AcrossPage = true };
        }
    }

    /// <summary>Returns the picture when a paragraph holds one picture and nothing else.</summary>
    private static LinkInline? FindOnlyPicture(ParagraphBlock paragraph)
    {
        LinkInline? picture = null;
        foreach (Inline inline in paragraph.Inline ?? Enumerable.Empty<Inline>())
        {
            if (inline is LinkInline { IsImage: true } link && picture is null) picture = link;
            else if (!IsBlank(inline)) return null;
        }
        return picture;
    }

    private static bool IsBlank(Inline inline) =>
        inline is LineBreakInline
        || (inline is LiteralInline literal && string.IsNullOrWhiteSpace(literal.Content.ToString()));

    /// <summary>A written "Figure 1 ..." paragraph below the picture wins over the text inside the brackets.</summary>
    private static ContainerInline? FindFigureCaption(LinkInline picture, Block? next, out bool usesNext)
    {
        usesNext = next is ParagraphBlock paragraph && IsCaption(paragraph);
        if (usesNext) return ((ParagraphBlock)next!).Inline;

        string text = ReadText(picture).Trim();
        string fileName = Uri.UnescapeDataString(picture.Url ?? "").Replace('\\', '/').Split('/')[^1];
        bool names = text.Equals(fileName, StringComparison.OrdinalIgnoreCase)
            || text.Equals(Path.GetFileNameWithoutExtension(fileName), StringComparison.OrdinalIgnoreCase)
            || PlaceholderPictureText.IsMatch(text);
        return names ? null : picture;
    }

    /// <summary>
    /// Tells a caption ("表 1　名稱", "Table 1. Name") from a sentence that only starts the same way
    /// ("表 1 列出各項數量。").
    /// </summary>
    private static bool IsCaption(ParagraphBlock paragraph)
    {
        string text = ReadText(paragraph.Inline).Trim();
        if (text.Length == 0 || text.Length > MaxCaptionLength) return false;
        Match match = CaptionStart.Match(text);
        if (!match.Success) return false;
        return match.Groups["mark"].Success || text[^1] is not ('。' or '.' or '：' or ':' or '；' or '，');
    }

    private static string ReadText(ContainerInline? container)
    {
        var builder = new StringBuilder();
        foreach (Inline inline in container ?? Enumerable.Empty<Inline>())
        {
            switch (inline)
            {
                case LiteralInline literal:
                    builder.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    builder.Append(code.Content);
                    break;
                case LineBreakInline:
                    builder.Append(' ');
                    break;
                case ContainerInline nested:
                    builder.Append(ReadText(nested));
                    break;
                default:
                    // Other inline nodes hold no caption text.
                    break;
            }
        }
        return builder.ToString();
    }
}
