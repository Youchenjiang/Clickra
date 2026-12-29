using Clickra.Core.Modules.Pdf.Translation.Model;
using System.Text.RegularExpressions;
using UglyToad.PdfPig.DocumentLayoutAnalysis;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfParagraphCodeClassifier
{
    public static bool IsMonospaceBlock(IReadOnlyList<TextLine> lines)
    {
        var letters = lines.SelectMany(line => line.Words).SelectMany(word => word.Letters).ToList();
        int monoCount = letters.Count(letter => letter.FontName != null && IsCodeFont(letter.FontName));
        return letters.Count > 0 && ((double)monoCount / letters.Count) > 0.6;
    }

    private static bool IsCodeFont(string fontName)
    {
        string cleanFontName = PdfParagraphMathClassifier.CleanFontName(fontName);
        return cleanFontName.Contains("Type3", StringComparison.OrdinalIgnoreCase) ||
               (PdfParagraph.MathFontRegex.IsMatch(cleanFontName) && FontUtilities.HasMonospaceName(cleanFontName));
    }

    public static bool IsCodeBlock(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;

        var lineNumRegex = new Regex(@"^[ \t]*\d+:", RegexOptions.Multiline, TimeSpan.FromSeconds(1));
        if (lineNumRegex.Matches(text).Count >= 2) return true;

        string textWithoutPlaceholders = Regex.Replace(text, @"\{v\d+\}", "", RegexOptions.None, TimeSpan.FromSeconds(1));
        if (IsAlgorithmPseudoCodeLine(textWithoutPlaceholders)) return true;

        bool containsBrace = textWithoutPlaceholders.Contains('{') || textWithoutPlaceholders.Contains('}');
        if (!containsBrace) return false;

        var codeKeywordsRegex = new Regex(
            @"\b(function|const|let|typeof|module|exports|import|require|return|public|private|class|void|int|string|boolean|var|for|if|while)\b",
            RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1)
        );
        int keywordMatches = codeKeywordsRegex.Matches(textWithoutPlaceholders).Count;

        var proseWordsRegex = new Regex(
            @"\b(the|this|that|with|from|these|those|which|where|when|because|although|however|therefore)\b",
            RegexOptions.IgnoreCase,
            TimeSpan.FromSeconds(1)
        );
        int proseMatches = proseWordsRegex.Matches(textWithoutPlaceholders).Count;

        return keywordMatches >= 3 && proseMatches <= 1;
    }

    internal static bool IsAlgorithmPseudoCodeLine(string text)
    {
        text = Regex.Replace(text, @"\{v\d+\}", " = ", RegexOptions.None, TimeSpan.FromSeconds(1));

        if (Regex.IsMatch(text, @"^\s*(?:Algorithm\s+\d+|Procedure\b|Input:|Output:|Step\s+\d+|/\*)", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
            return true;

        int wordCount = Regex.Matches(text, @"\b[A-Za-z][A-Za-z-]*\b", RegexOptions.None, TimeSpan.FromSeconds(1)).Count;
        if (wordCount >= 18 && text.Contains('.'))
            return false;

        int operatorCount = Regex.Matches(text, @"←|==|!=|<=|>=|:=|=|\[[^\]]*\]|\([^)]*\)|\.[A-Za-z_]\w*", RegexOptions.None, TimeSpan.FromSeconds(1)).Count;
        int keywordCount = Regex.Matches(text, @"\b(?:return|if|then|else|for|while|do|None|null|true|false|append|parse|get_child)\b", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)).Count;
        int identifierCount = Regex.Matches(text, @"\b(?:ast|macro|macro_op|macro_node|args_node|child|operator|params?|temp_var|temp_count|oracle|input_oracle)\b", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)).Count;
        return operatorCount >= 1 && (keywordCount >= 1 || identifierCount >= 2);
    }
}
