using Clickra.Core.Modules.Doc.Shared.Application;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>Renderer-neutral presentation contract shared by Markdown PDF and DOCX backends.</summary>
public sealed record MarkdownDocumentTemplate(
    string Id,
    MarkdownTypography Typography,
    MarkdownLayout Layout,
    MarkdownPalette Palette);

/// <summary>Font families, body text metrics, and heading sizes for Markdown output.</summary>
public sealed record MarkdownTypography(
    string LatinFont,
    string CjkFont,
    string MonospaceFont,
    double BodySizePoints,
    double LineHeightPoints,
    MarkdownHeadingScale Headings);

/// <summary>Heading font sizes in points for Markdown levels one through six.</summary>
public sealed record MarkdownHeadingScale(
    double H1,
    double H2,
    double H3,
    double H4,
    double H5,
    double H6);

/// <summary>Page margins, paragraph spacing, and visual layout switches.</summary>
public sealed record MarkdownLayout(
    double MarginPoints,
    double BlockGapPoints,
    double FirstLineIndentPoints,
    bool CenterH1,
    bool JustifyBody,
    bool AccentH2,
    bool DrawH2Bar,
    bool FillTableHeader,
    double QuoteBarWidthPoints,
    double? MarginTopPoints = null,
    double? MarginRightPoints = null,
    double? MarginBottomPoints = null,
    double? MarginLeftPoints = null,
    MarkdownColumnLayout? Columns = null,
    MarkdownBlockMetrics? Blocks = null,
    bool RuledTables = false,
    bool PageNumbers = false)
{
    /// <summary>Top margin, falling back to the uniform margin.</summary>
    public double EffectiveMarginTopPoints => MarginTopPoints ?? MarginPoints;
    /// <summary>Right margin, falling back to the uniform margin.</summary>
    public double EffectiveMarginRightPoints => MarginRightPoints ?? MarginPoints;
    /// <summary>Bottom margin, falling back to the uniform margin.</summary>
    public double EffectiveMarginBottomPoints => MarginBottomPoints ?? MarginPoints;
    /// <summary>Left margin, falling back to the uniform margin.</summary>
    public double EffectiveMarginLeftPoints => MarginLeftPoints ?? MarginPoints;
}

/// <summary>
/// Paper-style page flow: body text runs in columns, while the title and items that do not fit one column
/// go across the page. A layout without it stays in one column.
/// </summary>
/// <param name="Count">Number of text columns.</param>
/// <param name="GapPoints">Space between two columns.</param>
/// <param name="WideTableColumns">Tables with at least this many columns go across the page.</param>
/// <param name="WidePictureRatio">Pictures wider than one column go across the page above this width-to-height ratio.</param>
public sealed record MarkdownColumnLayout(
    int Count,
    double GapPoints,
    int WideTableColumns,
    double WidePictureRatio)
{
    /// <summary>Width of one text column inside the given space between the page margins.</summary>
    public double ColumnWidthPoints(double contentWidthPoints) =>
        (contentWidthPoints - (GapPoints * (Count - 1))) / Count;
}

/// <summary>
/// Sizes in points of lists, quotes, code, tables, captions and headings for a template that sets its own.
/// A template without them uses the shared sizes in <see cref="MarkdownResolvedLayout"/>.
/// </summary>
public sealed record MarkdownBlockMetrics(
    double ListIndentPoints,
    double QuoteIndentPoints,
    double CodeFontSizePoints,
    double InlineCodeFontSizePoints,
    double CodeLineHeightPoints,
    double CodeHorizontalPaddingPoints,
    double CodeVerticalPaddingPoints,
    double TableFontSizePoints,
    double TableLineHeightPoints,
    double TableHorizontalPaddingPoints,
    double TableVerticalPaddingPoints,
    double HeadingBeforePoints,
    double HeadingAfterPoints,
    double TitleAfterPoints,
    double SurroundingGapPoints);

/// <summary>Semantic colors used by the Markdown PDF and DOCX renderers.</summary>
public sealed record MarkdownPalette(
    MarkdownThemeColor Body,
    MarkdownThemeColor Strong,
    MarkdownThemeColor Accent,
    MarkdownThemeColor SoftAccent,
    MarkdownThemeColor Border);

/// <summary>An RGB color shared by Markdown renderers.</summary>
public readonly record struct MarkdownThemeColor(byte R, byte G, byte B)
{
    /// <summary>Six-digit uppercase RGB color without a prefix.</summary>
    public string Hex => $"{R:X2}{G:X2}{B:X2}";
}

/// <summary>Derived neutral surfaces shared by the PDF and DOCX renderers.</summary>
public sealed record MarkdownResolvedPalette(
    MarkdownThemeColor TableHeader,
    MarkdownThemeColor Surface,
    MarkdownThemeColor QuoteBar)
{
    /// <summary>Derives surface and border colors from the selected template.</summary>
    public static MarkdownResolvedPalette Create(MarkdownDocumentTemplate template) =>
        template.Id == MarkdownPdfOptions.ThemeDefault
            ? new(template.Palette.SoftAccent, new(248, 250, 252), new(148, 163, 184))
            : new(template.Palette.SoftAccent, new(255, 255, 255), template.Palette.Border);
}

/// <summary>
/// Concrete print-layout metrics resolved once from a template and text scale.
/// Both PDF and DOCX backends consume this contract so they do not invent
/// separate spacing, indentation, table, and code-block geometry.
/// </summary>
public sealed record MarkdownResolvedLayout(
    double Scale,
    double BodySizePoints,
    double BodyLineHeightPoints,
    double BlockGapPoints,
    double ListIndentPoints,
    double ListAfterPoints,
    double QuoteIndentPoints,
    double QuoteVerticalPaddingPoints,
    double CodeFontSizePoints,
    double CodeLineHeightPoints,
    double CodeHorizontalPaddingPoints,
    double CodeVerticalPaddingPoints,
    double TableFontSizePoints,
    double TableLineHeightPoints,
    double TableHorizontalPaddingPoints,
    double TableVerticalPaddingPoints,
    double InlineCodeFontSizePoints,
    double SurroundingGapPoints)
{
    /// <summary>Resolves layout measurements in points at the given text scale.</summary>
    public static MarkdownResolvedLayout Create(MarkdownDocumentTemplate template, double scale) =>
        template.Layout.Blocks is { } blocks
            ? CreateFromBlocks(template, blocks, scale)
            : CreateShared(template, scale);

    private static MarkdownResolvedLayout CreateFromBlocks(
        MarkdownDocumentTemplate template, MarkdownBlockMetrics blocks, double scale) => new(
        scale,
        template.Typography.BodySizePoints * scale,
        template.Typography.LineHeightPoints * scale,
        template.Layout.BlockGapPoints * scale,
        blocks.ListIndentPoints * scale,
        ListAfterPoints: 0,
        blocks.QuoteIndentPoints * scale,
        QuoteVerticalPaddingPoints: 0,
        blocks.CodeFontSizePoints * scale,
        blocks.CodeLineHeightPoints * scale,
        blocks.CodeHorizontalPaddingPoints * scale,
        blocks.CodeVerticalPaddingPoints * scale,
        blocks.TableFontSizePoints * scale,
        blocks.TableLineHeightPoints * scale,
        blocks.TableHorizontalPaddingPoints * scale,
        blocks.TableVerticalPaddingPoints * scale,
        blocks.InlineCodeFontSizePoints * scale,
        blocks.SurroundingGapPoints * scale);

    private static MarkdownResolvedLayout CreateShared(MarkdownDocumentTemplate template, double scale) => new(
        scale,
        template.Typography.BodySizePoints * scale,
        template.Typography.LineHeightPoints * scale,
        template.Layout.BlockGapPoints * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 15 : 20) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 15 : 0) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 13.5 : 16) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 8 : 0) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 10.875 : 9.5) * scale,
        18 * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 11.25 : 10) * scale,
        5 * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 11.25 : 9.5) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 18 : 13) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 9 : 8) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 6.375 : 4) * scale,
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 10.875 : 9.5) * scale,
        SurroundingGapPoints: 0);

    /// <summary>Returns the font size in points for a Markdown heading level.</summary>
    public double HeadingSizePoints(MarkdownDocumentTemplate template, int level) => level switch
    {
        1 => template.Typography.Headings.H1 * Scale,
        2 => template.Typography.Headings.H2 * Scale,
        3 => template.Typography.Headings.H3 * Scale,
        4 => template.Typography.Headings.H4 * Scale,
        5 => template.Typography.Headings.H5 * Scale,
        _ => template.Typography.Headings.H6 * Scale
    };

    /// <summary>Returns the heading line height for the given level.</summary>
    public double HeadingLineHeightPoints(MarkdownDocumentTemplate template, int level) =>
        HeadingSizePoints(template, level) * 1.35;

    /// <summary>Returns spacing before a heading in points.</summary>
    public double HeadingBeforePoints(MarkdownDocumentTemplate template, int level)
    {
        if (template.Layout.Blocks is { } blocks) return blocks.HeadingBeforePoints * Scale;
        return (template.Id == MarkdownPdfOptions.ThemeDefault && level == 1 ? 2 : 0) * Scale;
    }

    /// <summary>Returns spacing after a heading in points.</summary>
    public double HeadingAfterPoints(MarkdownDocumentTemplate template, int level)
    {
        if (template.Layout.Blocks is { } blocks) return blocks.HeadingAfterPoints * Scale;
        if (template.Id == MarkdownPdfOptions.ThemeDefault && level == 1) return 14 * Scale;
        if (template.Id == MarkdownPdfOptions.ThemeDefault && level == 2) return 7.5 * Scale;
        return (level <= 2 ? 12 : 7) * Scale;
    }

    /// <summary>Returns spacing after a fenced code block in points.</summary>
    public double CodeAfterPoints(MarkdownDocumentTemplate template)
    {
        if (template.Layout.Blocks is not null) return SurroundingGapPoints;
        return (template.Id == MarkdownPdfOptions.ThemeDefault ? 13.5 : template.Layout.BlockGapPoints) * Scale;
    }

    /// <summary>Returns the allocated height for a horizontal rule.</summary>
    public double RuleBlockHeightPoints(MarkdownDocumentTemplate template) =>
        (template.Id == MarkdownPdfOptions.ThemeDefault ? 28 : 18) * Scale;
}

/// <summary>Built-in document templates. Values intentionally differ in layout, not only color.</summary>
public static class MarkdownTemplateCatalog
{
    /// <summary>Resolves a built-in theme or loads the explicitly selected custom template.</summary>
    public static MarkdownDocumentTemplate Resolve(string id, string? customTemplatePath = null) =>
        !string.IsNullOrWhiteSpace(customTemplatePath)
            ? MarkdownTemplateSource.Load(customTemplatePath)
            : ResolveBuiltIn(id);

    /// <summary>Resolves a built-in theme identifier, defaulting to the Clickra theme.</summary>
    internal static MarkdownDocumentTemplate ResolveBuiltIn(string id) => id switch
    {
        MarkdownPdfOptions.ThemeMinimal => Minimal,
        MarkdownPdfOptions.ThemeAcademic => Academic,
        _ => Default
    };

    /// <summary>Clickra's standard branded document template.</summary>
    public static MarkdownDocumentTemplate Default { get; } = new(
        MarkdownPdfOptions.ThemeDefault,
        new MarkdownTypography(
            "Segoe UI", "Microsoft JhengHei", "Consolas", 12, 18,
            new MarkdownHeadingScale(21, 15, 12.375, 11.25, 11.25, 11.25)),
        new MarkdownLayout(51, 9, FirstLineIndentPoints: 0, CenterH1: false, JustifyBody: false, AccentH2: true, DrawH2Bar: true, FillTableHeader: true, QuoteBarWidthPoints: 3, MarginTopPoints: 51),
        new MarkdownPalette(
            new(51, 65, 85), new(30, 41, 59), new(2, 132, 199),
            new(241, 245, 249), new(203, 213, 225)));

    /// <summary>Compact, minimally decorated document template.</summary>
    public static MarkdownDocumentTemplate Minimal { get; } = new(
        MarkdownPdfOptions.ThemeMinimal,
        new MarkdownTypography(
            "Segoe UI", "Microsoft JhengHei", "Courier New", 10.8, 16,
            new MarkdownHeadingScale(22, 16, 13, 11.8, 11, 10.5)),
        new MarkdownLayout(42, 6, FirstLineIndentPoints: 0, CenterH1: false, JustifyBody: false, AccentH2: false, DrawH2Bar: false, FillTableHeader: false, QuoteBarWidthPoints: 2),
        new MarkdownPalette(
            new(55, 65, 81), new(31, 41, 55), new(75, 85, 99),
            new(249, 250, 251), new(229, 231, 235)));

    /// <summary>
    /// Two-column paper in the IEEE conference layout: title across the page, 9.5 pt body in two columns,
    /// three-line tables, and wide tables and pictures across both columns.
    /// </summary>
    public static MarkdownDocumentTemplate Academic { get; } = new(
        MarkdownPdfOptions.ThemeAcademic,
        new MarkdownTypography(
            "Times New Roman", "KaiU", "Courier New", 9.5, 12,
            new MarkdownHeadingScale(17, 11.5, 10.5, 9.5, 9.5, 9.5)),
        new MarkdownLayout(
            54, 0, FirstLineIndentPoints: 16, CenterH1: true, JustifyBody: true,
            AccentH2: false, DrawH2Bar: false, FillTableHeader: false, QuoteBarWidthPoints: 0.75,
            MarginTopPoints: 54, MarginRightPoints: 46.8, MarginBottomPoints: 54, MarginLeftPoints: 46.8,
            Columns: new MarkdownColumnLayout(Count: 2, GapPoints: 18, WideTableColumns: 4, WidePictureRatio: 1.35),
            Blocks: new MarkdownBlockMetrics(
                ListIndentPoints: 14, QuoteIndentPoints: 12,
                CodeFontSizePoints: 7.5, InlineCodeFontSizePoints: 8.5, CodeLineHeightPoints: 10,
                CodeHorizontalPaddingPoints: 6, CodeVerticalPaddingPoints: 4,
                TableFontSizePoints: 8.5, TableLineHeightPoints: 11,
                TableHorizontalPaddingPoints: 3, TableVerticalPaddingPoints: 1.75,
                HeadingBeforePoints: 8, HeadingAfterPoints: 2.5, TitleAfterPoints: 8,
                SurroundingGapPoints: 5),
            RuledTables: true, PageNumbers: true),
        new MarkdownPalette(
            new(0, 0, 0), new(0, 0, 0), new(0, 0, 0),
            new(255, 255, 255), new(115, 115, 115)));
}
