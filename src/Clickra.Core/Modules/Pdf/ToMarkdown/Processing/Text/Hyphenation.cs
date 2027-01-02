using System.Text.RegularExpressions;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Text;

/// <summary>Decides whether a hyphen at the end of a line belongs to the word or only splits it. The rest of the document knows most words.</summary>
internal sealed class Hyphenation
{
    private static readonly Regex Word = new(@"\p{L}+(?:-\p{L}+)*", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>First parts of words that usually keep their hyphen.</summary>
    private static readonly HashSet<string> KeepingParts = new(
        "all anti cross double end ex fine five four full half high in inter large left light long low mid multi near non one open out peer per post pre quasi re real right second self semi short single six small state sub ten three top two ultra well zero"
            .Split(' ').Where(part => part is not ("in" or "re" or "inter" or "sub" or "per" or "ex" or "pre" or "out")),
        StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _words = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Learns the words of a line, except the ones at its ends, which may be parts.</summary>
    public void Learn(string line)
    {
        foreach (Match match in Word.Matches(line))
        {
            bool isWhole = match.Index > 0 && (match.Index + match.Length < line.Length || !line.EndsWith('-'));
            if (isWhole && match.Length > 2) _words.Add(match.Value);
        }
    }

    public bool KeepsHyphen(string first, string second)
    {
        string start = LastPart(first), end = FirstPart(second);
        if (start.Length == 0 || end.Length == 0) return true;
        if (_words.Contains($"{start}-{end}")) return true;
        if (_words.Contains(start[(start.LastIndexOf('-') + 1)..] + end)) return false;
        // "learning-" and "to-rank" have more than one hyphen.
        if (second.Length > end.Length && second[end.Length] == '-') return true;
        bool isName = char.IsUpper(end[0]) || char.IsUpper(start[^1]);
        bool areWords = start.Length > 3 && end.Length > 3 && _words.Contains(start) && _words.Contains(end);
        return isName || areWords || start.Contains('-', StringComparison.Ordinal) && _words.Contains(end) || KeepingParts.Contains(start);
    }

    private static string LastPart(string text)
    {
        int start = text.Length;
        while (start > 0 && (char.IsLetter(text[start - 1]) || text[start - 1] == '-' && start > 1 && char.IsLetter(text[start - 2]))) start--;
        return text[start..];
    }

    private static string FirstPart(string text) => string.Concat(text.TakeWhile(char.IsLetter));
}
