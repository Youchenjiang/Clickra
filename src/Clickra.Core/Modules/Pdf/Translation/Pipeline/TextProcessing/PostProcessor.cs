using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline.TextProcessing;

public static class PostProcessor
{
    private static readonly Regex ReferencesSectionNumberedHeadingRegex =
        new(@"^(\d{1,2})\.\s*(?:REFERENCES?|BIBLIOGRAPHY|參考文獻)\s*\.?\s*$",
            RegexOptions.Compiled,
            TimeSpan.FromSeconds(1));
    private static readonly Regex EmailRegex =
        new(@"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex TranslatedEmailRegex =
        new(@"[a-zA-Z0-9._%+-]+\s*@\s*[a-zA-Z0-9.-]+(?:\s*\.\s*[a-zA-Z]{2,})+",
            RegexOptions.Compiled,
            TimeSpan.FromSeconds(1));
    private static readonly Regex FullFormulaArtifactRegex =
        new(@"^(.+?)\)\s*:\s*\(.+\)\s*$", RegexOptions.Singleline | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex TrailingFormulaArtifactRegex =
        new(@"\)\s*:\s*\(.+\)\s*$", RegexOptions.Singleline | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex LeadingFormulaArtifactRegex =
        new(@"^\)\s*:\s*", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex TestGenerationSourceRegex =
        new(@"\b(?:unit\s+)?tests?(?:\s+case)?\s+generation\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex LlmGenerationContinuationRegex =
        new(@"^\s*generation\s+(?:with|using)\s+(?:an?\s+)?llms?\s*[.!?]?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex CjkInternalWhitespaceRegex =
        new(@"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex CjkBeforePunctuationWhitespaceRegex =
        new(@"(?<=[\u3400-\u9fff])\s+(?=[，。！？；：、）】》])", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex CjkAfterOpeningPunctuationWhitespaceRegex =
        new(@"(?<=[（【《])\s+(?=[\u3400-\u9fff])", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Regex AbstractDashRegex =
        new(@"^\s*(?:摘要|抽象)\s*[-–—:：]\s*", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static string Process(string originalText, string translatedText, string targetLang)
    {
        if (string.IsNullOrEmpty(translatedText)) return translatedText;

        translatedText = RestoreEmails(originalText, translatedText);

        if (targetLang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            bool isTraditional = !targetLang.Equals("zh-CN", StringComparison.OrdinalIgnoreCase);
            translatedText = ApplyTerminologyReplacements(originalText, translatedText, isTraditional);
        }

        translatedText = RemoveFormulaArtifacts(translatedText);

        if (targetLang.StartsWith("zh", StringComparison.OrdinalIgnoreCase) &&
            !targetLang.Equals("zh-CN", StringComparison.OrdinalIgnoreCase))
        {
            translatedText = ChineseTextConverter.For(ChineseScript.Traditional, withWording: false).Convert(translatedText);
        }

        if (targetLang.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            translatedText = NormalizeChineseTypography(translatedText);
        }

        return translatedText;
    }

    private static string NormalizeChineseTypography(string translatedText)
    {
        translatedText = AbstractDashRegex.Replace(translatedText, "摘要—");
        translatedText = CjkInternalWhitespaceRegex.Replace(translatedText, "");
        translatedText = CjkBeforePunctuationWhitespaceRegex.Replace(translatedText, "");
        translatedText = CjkAfterOpeningPunctuationWhitespaceRegex.Replace(translatedText, "");
        return translatedText;
    }

    private static string RestoreEmails(string originalText, string translatedText)
    {
        try
        {
            var originalEmails = EmailRegex.Matches(originalText).Cast<Match>().Select(m => m.Value).ToList();
            if (originalEmails.Count > 0)
            {
                var transMatches = TranslatedEmailRegex.Matches(translatedText).Cast<Match>().ToList();
                for (int i = 0; i < Math.Min(originalEmails.Count, transMatches.Count); i++)
                {
                    int index = translatedText.IndexOf(transMatches[i].Value);
                    if (index >= 0)
                    {
                        translatedText = translatedText.Remove(index, transMatches[i].Value.Length).Insert(index, originalEmails[i]);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            PdfTranslationFallbackLog.Skipped("Keeping e-mail addresses as the service returned them", ex);
        }
        return translatedText;
    }

    /// <summary>A word translation services get wrong, used only when the source text has the term.</summary>
    private sealed record TermCorrection(
        string SourceTerm, string[] Mistranslations, string Traditional, string Simplified, string? ExceptSourceTerm = null);

    private static readonly TermCorrection[] TermCorrections =
    [
        new("title", ["標題", "标题"], "作品", "作品", ExceptSourceTerm: "entitle"),
        new("feature", ["功能", "特性"], "特徵", "特征"),
        new("character", ["字元", "字符"], "角色", "角色"),
        new("LLM", ["法學碩士", "法学硕士"], "大型語言模型", "大型语言模型"),
        new("sink", ["水槽"], "接收端", "接收器")
    ];

    private static string ApplyTerminologyReplacements(string originalText, string translatedText, bool isTraditional)
    {
        translatedText = TranslateKnownHeading(originalText.Trim(), isTraditional) ??
            translatedText.Replace("抽象", "摘要");

        bool Mentions(string term) => originalText.Contains(term, StringComparison.OrdinalIgnoreCase);
        foreach (var correction in TermCorrections.Where(term =>
            Mentions(term.SourceTerm) && (term.ExceptSourceTerm == null || !Mentions(term.ExceptSourceTerm))))
        {
            string replacement = isTraditional ? correction.Traditional : correction.Simplified;
            foreach (string mistranslation in correction.Mistranslations)
                translatedText = translatedText.Replace(mistranslation, replacement);
        }

        return NormalizeTestGenerationTerminology(originalText, translatedText, isTraditional);
    }

    private static string? TranslateKnownHeading(string heading, bool isTraditional)
    {
        if (heading.Equals("ABSTRACT", StringComparison.OrdinalIgnoreCase)) return "摘要";
        if (!IsReferencesSectionHeading(heading)) return null;

        var match = ReferencesSectionNumberedHeadingRegex.Match(heading);
        string prefix = match.Success ? $"{match.Groups[1].Value}. " : "";
        return prefix + (isTraditional ? "參考文獻" : "参考文献");
    }

    private static string NormalizeTestGenerationTerminology(
        string originalText,
        string translatedText,
        bool isTraditional)
    {
        if (LlmGenerationContinuationRegex.IsMatch(originalText))
        {
            return isTraditional
                ? "使用大型語言模型生成"
                : "使用大型语言模型生成";
        }

        if (!TestGenerationSourceRegex.IsMatch(originalText))
            return translatedText;

        return translatedText
            .Replace("測試一代", "測試生成")
            .Replace("测试一代", "测试生成");
    }

    private static string RemoveFormulaArtifacts(string translatedText)
    {
        try
        {
            var fullMatch = FullFormulaArtifactRegex.Match(translatedText.Trim());
            translatedText = fullMatch.Success
                ? fullMatch.Groups[1].Value.Trim()
                : TrailingFormulaArtifactRegex.Replace(translatedText, "").Trim();

            translatedText = LeadingFormulaArtifactRegex.Replace(translatedText, "").Trim();
        }
        catch (Exception ex)
        {
            PdfTranslationFallbackLog.Skipped("Keeping formula marks as the service returned them", ex);
        }
        return translatedText;
    }

    private static bool IsReferencesSectionHeading(string txt)
    {
        if (string.IsNullOrWhiteSpace(txt)) return false;
        return ReferencesSectionNumberedHeadingRegex.IsMatch(txt) ||
               txt.Equals("REFERENCES", StringComparison.OrdinalIgnoreCase) ||
               txt.Equals("REFERENCE", StringComparison.OrdinalIgnoreCase) ||
               txt.Equals("BIBLIOGRAPHY", StringComparison.OrdinalIgnoreCase) ||
               txt.Equals("參考文獻", StringComparison.Ordinal);
    }
}
