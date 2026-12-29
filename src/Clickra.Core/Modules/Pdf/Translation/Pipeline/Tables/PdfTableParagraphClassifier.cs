using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.Translation.Model;
using UglyToad.PdfPig.Content;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

internal static class PdfTableParagraphClassifier
{
    private static readonly HashSet<string> WordsBeforeTableReference =
    [
        "in", "see", "shown", "of", "and", "or", "from", "on", "with", "below", "above", "shows",
        "depicts", "illustrates", "to", "for", "at", "using", "the"
    ];

    /// <summary>Whether "Table" or "表" opens a caption rather than sitting inside a sentence.</summary>
    public static bool IsTableCaptionWord(Word w, List<Word> words)
    {
        bool isChinese = w.Text.Equals("表", StringComparison.OrdinalIgnoreCase);
        if (!isChinese && !w.Text.Equals("Table", StringComparison.OrdinalIgnoreCase)) return false;

        double centerY = w.BoundingBox.Centroid.Y;
        double lineTolerance = w.BoundingBox.Height * 0.5;
        bool hasWordToTheLeft = words.Any(other =>
            other != w &&
            Math.Abs(other.BoundingBox.Centroid.Y - centerY) < lineTolerance &&
            other.BoundingBox.Right < w.BoundingBox.Left);
        if (hasWordToTheLeft) return false;

        return isChinese || !FollowsReferenceWord(words, words.IndexOf(w), centerY, lineTolerance);
    }

    /// <summary>Checks the preceding words in reading order, such as "shown in Table 2" across a line break.</summary>
    private static bool FollowsReferenceWord(List<Word> words, int index, double centerY, double lineTolerance)
    {
        if (index <= 0) return false;
        if (Math.Abs(words[index - 1].BoundingBox.Centroid.Y - centerY) >= lineTolerance * 3.0) return false;

        return IsReferenceWord(words[index - 1]) || (index > 1 && IsReferenceWord(words[index - 2]));
    }

    private static bool IsReferenceWord(Word word) =>
        WordsBeforeTableReference.Contains(word.Text.Trim().ToLowerInvariant());

    public static bool IsTableParagraph(PdfParagraph para)
    {
        string txt = para.TextWithPlaceholders.Trim();
        if (string.IsNullOrWhiteSpace(txt)) return true;

        // Section number fragments (e.g. "2", "2.1") are not table data.
        if (Regex.IsMatch(txt, @"^\d{1,2}(?:\.\d{1,2})?$", RegexOptions.None, TimeSpan.FromSeconds(1)))
            return false;

        int letterCount = txt.Count(char.IsLetter);
        if (letterCount == 0) return true;

        return false;
    }
}
