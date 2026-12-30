using System.Text;
using System.Text.RegularExpressions;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.ChineseText.Processing;

/// <summary>
/// Converts plain text, Markdown and subtitles. What a program reads stays as it is: code and link targets in
/// Markdown, and tags, styles and fonts in subtitles.
/// </summary>
internal static partial class TextFileConverter
{
    private const int DefaultSubtitleFieldCount = 10;

    /// <summary>Writes the converted copy as UTF-8. Returns whether anything in the text changed.</summary>
    public static bool Convert(ChineseConversionRequest request, CancellationToken cancellationToken)
    {
        DecodedText source = TextFileEncoding.Decode(System.IO.File.ReadAllBytes(request.InputPath))
            ?? throw new InvalidOperationException(ExecutionLocalizationOptions.Text(request.Language, "core_chinese_unknown_encoding"));
        cancellationToken.ThrowIfCancellationRequested();
        string converted = Convert(source.Text, Path.GetExtension(request.InputPath), request.Converter);
        cancellationToken.ThrowIfCancellationRequested();
        request.WriteOutput(path => System.IO.File.WriteAllText(path, converted, new UTF8Encoding(source.NeedsMark)));
        return converted != source.Text;
    }

    /// <summary>Converts the text of a file with the given extension.</summary>
    internal static string Convert(string text, string extension, ChineseTextConverter converter) => extension.ToLowerInvariant() switch
    {
        ".md" or ".markdown" => ConvertMarkdown(text, converter),
        ".srt" or ".vtt" => ConvertAround(text, SubtitleTag(), converter),
        ".ass" or ".ssa" => ConvertStyledSubtitles(text, converter),
        _ => converter.Convert(text)
    };

    private static string ConvertMarkdown(string text, ChineseTextConverter converter)
    {
        var result = new StringBuilder(text.Length);
        string? fence = null;
        foreach (string line in SplitLines(text))
        {
            Match mark = CodeFence().Match(line);
            if (fence is null && mark.Success)
            {
                fence = mark.Groups["mark"].Value;
                result.Append(line);
            }
            else if (fence is not null)
            {
                // Code ends at a line with the same mark, at least as long, and nothing after it.
                if (mark.Success && mark.Groups["mark"].Value.StartsWith(fence, StringComparison.Ordinal) && mark.Groups["rest"].Length == 0)
                    fence = null;
                result.Append(line);
            }
            else
            {
                result.Append(ConvertAround(line, MarkdownCode(), converter));
            }
        }

        return result.ToString();
    }

    /// <summary>Only the last field of a dialogue line is text. The others name styles, which have to match.</summary>
    private static string ConvertStyledSubtitles(string text, ChineseTextConverter converter)
    {
        var result = new StringBuilder(text.Length);
        int fieldCount = DefaultSubtitleFieldCount;
        foreach (string line in SplitLines(text))
        {
            if (line.StartsWith("Format:", StringComparison.OrdinalIgnoreCase))
                fieldCount = line.AsSpan().Count(',') + 1;

            int start = line.StartsWith("Dialogue:", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Comment:", StringComparison.OrdinalIgnoreCase)
                ? FindLastField(line, fieldCount)
                : line.Length;
            result.Append(line, 0, start);
            result.Append(ConvertAround(line[start..], SubtitleTag(), converter));
        }

        return result.ToString();
    }

    private static int FindLastField(string line, int fieldCount)
    {
        int position = 0;
        for (int field = 1; field < fieldCount; field++)
        {
            int comma = line.IndexOf(',', position);
            if (comma < 0) return line.Length;
            position = comma + 1;
        }

        return position;
    }

    /// <summary>Converts everything except what the pattern finds. A word is found even when a tag splits it.</summary>
    private static string ConvertAround(string text, Regex keep, ChineseTextConverter converter)
    {
        var pieces = new List<string>();
        var kept = new List<string>();
        int position = 0;
        foreach (Match match in keep.Matches(text))
        {
            pieces.Add(text[position..match.Index]);
            kept.Add(match.Value);
            position = match.Index + match.Length;
        }
        if (kept.Count == 0) return converter.Convert(text);

        pieces.Add(text[position..]);
        string[] converted = converter.ConvertTogether(pieces);
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < converted.Length; i++)
        {
            result.Append(converted[i]);
            if (i < kept.Count) result.Append(kept[i]);
        }

        return result.ToString();
    }

    /// <summary>The lines with their line breaks.</summary>
    private static IEnumerable<string> SplitLines(string text)
    {
        for (int start = 0; start < text.Length;)
        {
            int end = text.IndexOf('\n', start);
            end = end < 0 ? text.Length : end + 1;
            yield return text[start..end];
            start = end;
        }
    }

    [GeneratedRegex(@"^[ \t>]*(?<mark>`{3,}|~{3,})[ \t]*(?<rest>[^\r\n]*)", RegexOptions.CultureInvariant)]
    private static partial Regex CodeFence();

    /// <summary>Inline code, the target of a link or picture, of a [[note]] and of a link definition, HTML tags, and the marks of bold text.</summary>
    [GeneratedRegex(
        @"(?<!`)(?<tick>`+)(?!`).+?(?<!`)\k<tick>(?!`)" +
        @"|(?<=\])\((?:<[^>\r\n]*>|(?:[^()\s]|\([^()\s]*\))*)" +
        @"|\[\[[^\]|\r\n]*" +
        @"|(?<=^[ ]{0,3}\[[^\]\r\n]+\]:)[ \t]*\S+" +
        @"|</?[A-Za-z][^>\r\n]*>" +
        @"|\*+",
        RegexOptions.CultureInvariant)]
    private static partial Regex MarkdownCode();

    /// <summary>HTML-like tags, and the overrides in braces that also set fonts.</summary>
    [GeneratedRegex(@"</?[A-Za-z][^>\r\n]*>|\{\\[^}\r\n]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex SubtitleTag();
}
