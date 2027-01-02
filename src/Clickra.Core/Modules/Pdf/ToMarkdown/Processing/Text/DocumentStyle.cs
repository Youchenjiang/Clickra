using System.Globalization;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.Shared.Layout;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>What the text of a document usually looks like, which tells its headings from the rest.</summary>
internal sealed class DocumentStyle
{
    private const double Larger = 1.07;
    private const int FewestEntries = 4;
    private const double UsualStep = 1.2;
    private const int LongestHeading = 180;
    private const int LongestSentence = 60;
    private const int MostHeadingLines = 4;
    private const int DeepestLevel = 6;

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);
    private static readonly Regex Decimal = new(@"^(?<number>\d{1,2}(?:\.\d{1,2})*)\.?\s*(?=[\p{Lu}\p{Lo}“""])", RegexOptions.CultureInvariant, Patience);
    private static readonly Regex Roman = new(@"^[IVX]{1,5}\.\s*(?=\p{Lu})", RegexOptions.CultureInvariant, Patience);
    private static readonly Regex Letter = new(@"^(?<letter>[A-Z])(?:\.\d+)*\.?\s+(?=\p{Lu})", RegexOptions.CultureInvariant, Patience);
    private static readonly Regex Chapter = new(@"^第\s*[一二三四五六七八九十百\d]+\s*(?<kind>[章節节])", RegexOptions.CultureInvariant, Patience);
    private static readonly Regex ChineseNumber = new(@"^[一二三四五六七八九十]+\s*、", RegexOptions.CultureInvariant, Patience);

    private static readonly Regex PageAtEnd = new(@"\s\d{1,3}$", RegexOptions.CultureInvariant, Patience);
    private static readonly Regex KnownName = new(
        @"^(?:abstract|summary|introduction|background|related works?|methods?|results?|discussions?|conclusions?|references|bibliography|acknowledge?ments?|appendix(?:\s+[A-Z\d])?|keywords|摘要|中文摘要|英文摘要|緒論|前言|引言|結論|结论|參考文獻|参考文献|致謝|谢辞|附錄|附录|目錄|目录)\s*[.:：]?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Patience);

    private readonly Dictionary<int, double> _steps = [];
    private readonly Dictionary<Paragraph, int> _levels = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _levelsByLook = new(StringComparer.Ordinal);
    private bool _hasRoman;

    public DocumentStyle(IReadOnlyList<List<TextLine>> runs)
    {
        var sizes = new Dictionary<int, int>();
        var steps = new Dictionary<int, List<double>>();
        foreach (List<TextLine> run in runs) AddLines(run, sizes, steps);
        BodySize = sizes.Count == 0 ? 10 : sizes.MaxBy(pair => pair.Value).Key / 4.0;
        foreach ((int size, List<double> all) in steps) _steps[size] = FindCommonStep(all);
        IndentsParagraphs = HasIndents(runs);
    }

    private static void AddLines(List<TextLine> run, Dictionary<int, int> sizes, Dictionary<int, List<double>> steps)
    {
        for (int i = 0; i < run.Count; i++)
        {
            TextLine line = run[i];
            sizes[Key(line.Size)] = sizes.GetValueOrDefault(Key(line.Size)) + line.Text.Length;
            if (i == 0 || Key(run[i - 1].Size) != Key(line.Size)) continue;
            double step = line.Baseline - run[i - 1].Baseline;
            if (step > 0.8 * line.Size && step < 2.5 * line.Size) Add(steps, Key(line.Size), step);
        }
    }

    private static bool HasIndents(IReadOnlyList<List<TextLine>> runs)
    {
        int indented = 0, starts = 0;
        foreach (List<TextLine> run in runs)
        {
            for (int i = 1; i + 1 < run.Count; i++)
            {
                (TextLine above, TextLine line, TextLine below) = (run[i - 1], run[i], run[i + 1]);
                if (Key(above.Size) != Key(line.Size) || !IsSentenceEnd(above)) continue;
                starts++;
                if (line.Bounds.Left > below.Bounds.Left + 0.6 * line.Size && Math.Abs(above.Bounds.Left - below.Bounds.Left) < 1) indented++;
            }
        }
        return indented > 2 && indented > 0.15 * starts;
    }

    /// <summary>Size of the running text.</summary>
    public double BodySize { get; }

    /// <summary>Whether paragraphs begin with an indent.</summary>
    public bool IndentsParagraphs { get; }

    private static int Key(double size) => (int)Math.Round(size * 4);

    private static void Add(Dictionary<int, List<double>> steps, int size, double step)
    {
        if (!steps.TryGetValue(size, out List<double>? all)) steps[size] = all = [];
        all.Add(step);
    }

    private static bool IsSentenceEnd(TextLine line) => line.Text[^1] is '.' or '。' or ':' or '：' or '!' or '?';

    private static double FindCommonStep(List<double> steps) => steps.GroupBy(step => (int)Math.Round(step * 2)).MaxBy(group => group.Count())!.Average();

    /// <summary>The distance between two lines of a paragraph.</summary>
    public double LineStep(double size) => _steps.TryGetValue(Key(size), out double step) ? step : UsualStep * size;

    /// <summary>A line that begins with the number of a section, in letters that stand out from the rest.</summary>
    public static bool StartsNumberedPart(TextLine line)
    {
        bool standsOut = line.IsBold || line.Glyphs.Take(3).All(glyph => glyph.IsBold || glyph.IsItalic);
        return standsOut && Decimal.Match(line.Text) is { Success: true } match && (line.IsBold || match.Value.Contains('.', StringComparison.Ordinal));
    }

    /// <summary>In lists of sources without numbers all lines but the first of an entry are indented.</summary>
    public bool HasHangingLines(TextLine line, TextLine next, TextLine first) =>
        IsInReferences || next.Bounds.Left > first.Bounds.Left && line.Size < 0.95 * BodySize;

    /// <summary>Set while the sources at the end are read.</summary>
    public bool IsInReferences { get; set; }

    /// <summary>The headings of a table of contents follow each other and end with the number of a page.</summary>
    private List<Paragraph> FindHeadings(IEnumerable<Paragraph> paragraphs)
    {
        List<Paragraph> headings = [], row = [];
        foreach (Paragraph? paragraph in paragraphs.Append(null))
        {
            if (paragraph is not null && LooksLikeHeading(paragraph))
            {
                row.Add(paragraph);
                continue;
            }
            int first = row.FindIndex(EndsWithPage), last = row.FindLastIndex(EndsWithPage);
            if (last - first + 1 >= FewestEntries && row.Count(EndsWithPage) >= (last - first + 1) / 2.0) row.RemoveRange(first, last - first + 1);
            headings.AddRange(row);
            row.Clear();
        }
        return headings;
    }

    private static bool EndsWithPage(Paragraph paragraph) => PageAtEnd.IsMatch(paragraph.Text);

    /// <summary>Gives each heading its level. Numbers say it best; others take the level of numbered ones that look the same.</summary>
    public void FindLevels(IEnumerable<Paragraph> paragraphs)
    {
        List<Paragraph> headings = FindHeadings(paragraphs);
        _hasRoman = headings.Exists(heading => Roman.IsMatch(heading.Text) && !Letter.IsMatch(heading.Text) || heading.Text.StartsWith("II.", StringComparison.Ordinal));
        List<Paragraph> without = [];
        foreach (Paragraph heading in headings)
        {
            if (ReadNumberedLevel(heading.Text) is not { } level)
            {
                without.Add(heading);
                continue;
            }
            _levels[heading] = level;
            _levelsByLook.TryAdd(Look(heading), level);
        }
        foreach (Paragraph heading in without.OrderByDescending(heading => heading.First.Size))
        {
            string look = Look(heading);
            if (!_levelsByLook.TryGetValue(look, out int level)) _levelsByLook[look] = level = KnownName.IsMatch(heading.Text) ? 2 : RankByLook(heading);
            _levels[heading] = level;
        }
    }

    public bool IsHeading(Paragraph paragraph) => _levels.ContainsKey(paragraph) || _levels.Count == 0 && LooksLikeHeading(paragraph);

    public int? GetLevel(Paragraph paragraph) => _levels.TryGetValue(paragraph, out int level) ? Math.Clamp(level, 2, DeepestLevel) : null;

    private static string Look(Paragraph paragraph)
    {
        TextLine line = paragraph.First;
        return $"{Key(line.Size)}{(line.IsBold ? "b" : "")}{(line.IsItalic ? "i" : "")}{(IsCapitals(paragraph.Text) ? "c" : "")}";
    }

    /// <summary>One level below the smallest one that is larger, or beside the next one that is not.</summary>
    private int RankByLook(Paragraph heading)
    {
        int level = 2;
        foreach ((string look, int other) in _levelsByLook)
        {
            bool hasSize = int.TryParse(look.TrimEnd('b', 'i', 'c'), NumberStyles.None, CultureInfo.InvariantCulture, out int size);
            if (hasSize && size > Key(heading.First.Size) + 1) level = Math.Max(level, other + 1);
        }
        return level;
    }

    private int? ReadNumberedLevel(string text)
    {
        if (Decimal.Match(text) is { Success: true } number) return number.Groups["number"].Value.Count(letter => letter == '.') + 2;
        if (Chapter.Match(text) is { Success: true } chapter) return chapter.Groups["kind"].Value == "章" ? 2 : 3;
        if (ChineseNumber.IsMatch(text)) return 2;
        if (_hasRoman && Roman.IsMatch(text) && text[0] is not ('C' or 'D')) return 2;
        if (Letter.Match(text) is not { Success: true } letter) return null;
        if (_hasRoman) return 3;
        int dots = letter.Value.Count(sign => sign == '.');
        return letter.Value.TrimEnd().EndsWith('.') ? dots + 1 : dots + 2;
    }

    private bool LooksLikeHeading(Paragraph paragraph)
    {
        string text = paragraph.Text;
        TextLine line = paragraph.First;
        if (!CanBeHeading(paragraph, text)) return false;
        if (KnownName.IsMatch(text) || ReferenceSectionDetector.IsHeadingText(text)) return line.Size > 0.75 * BodySize;
        bool isNumbered = BeginsWithNumber(text);
        bool isBold = paragraph.Lines.TrueForAll(other => other.IsBold), isLarge = line.Size > Larger * BodySize, isCapitals = IsCapitals(text);
        if (EndsLikeText(text, isLarge || isNumbered)) return false;
        if (isNumbered) return isBold || isLarge || isCapitals || line.IsItalic && line.Size > 0.9 * BodySize;
        bool isReadable = line.Size > 0.95 * BodySize && char.IsLetterOrDigit(text[0]) && line.FormulaShare < 0.5;
        return isReadable && (isBold || isLarge || isCapitals && text.Length > 5) && paragraph.Mark is null;
    }

    private static bool CanBeHeading(Paragraph paragraph, string text)
    {
        bool hasLength = paragraph.Lines.Count <= MostHeadingLines && text.Length is >= 2 and <= LongestHeading;
        return hasLength && text.Any(char.IsLetter) && !ParagraphBuilder.EndOfEntry.IsMatch(text);
    }

    private static bool BeginsWithNumber(string text) =>
        Decimal.IsMatch(text) || Roman.IsMatch(text) || Letter.IsMatch(text) || Chapter.IsMatch(text) || ChineseNumber.IsMatch(text);

    /// <summary>Only a short heading that stands out ends with a full stop, and none ends with a comma.</summary>
    private static bool EndsLikeText(string text, bool standsOut) =>
        text[^1] is ',' or ';' or '，' or '；' or '、' || text[^1] is '.' or '。' && (!standsOut || text.Length > LongestSentence);

    private static bool IsCapitals(string text)
    {
        int upper = text.Count(char.IsUpper), lower = text.Count(char.IsLower);
        return upper > 3 && lower <= upper / 10;
    }
}
