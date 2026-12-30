using System;
using System.Collections.Generic;

namespace Clickra.Core;

/// <summary>Words and characters with their replacement. Finds the longest one that starts at a position.</summary>
internal sealed class ChineseWordList
{
    private static readonly Comparison<Entry> LongestFirst = (left, right) => right.Word.Length.CompareTo(left.Word.Length);

    private readonly Dictionary<int, string> _characters = new();

    /// <summary>Longer words by their first two UTF-16 units, longest first. Characters outside the BMP are here too.</summary>
    private readonly Dictionary<int, List<Entry>> _words = new();

    public ChineseWordList(Dictionary<string, string> entries)
    {
        foreach (KeyValuePair<string, string> entry in entries)
        {
            if (entry.Key.Length == 1)
            {
                _characters[entry.Key[0]] = entry.Value;
                continue;
            }

            int start = GetStart(entry.Key);
            if (!_words.TryGetValue(start, out List<Entry>? words))
                _words[start] = words = new List<Entry>(1);
            words.Add(new Entry(entry.Key, entry.Value));
        }

        foreach (List<Entry> words in _words.Values)
            words.Sort(LongestFirst);
    }

    /// <summary>Finds a word of two or more units that starts here.</summary>
    public bool TryMatchWord(ReadOnlySpan<char> text, out int length, out string replacement)
    {
        if (text.Length > 1 && _words.TryGetValue(GetStart(text), out List<Entry>? words))
        {
            foreach (Entry entry in words)
            {
                if (!text.StartsWith(entry.Word, StringComparison.Ordinal)) continue;
                length = entry.Word.Length;
                replacement = entry.Replacement;
                return true;
            }
        }

        length = 0;
        replacement = "";
        return false;
    }

    /// <summary>Finds a word, or else a single character, that starts here.</summary>
    public bool TryMatch(ReadOnlySpan<char> text, out int length, out string replacement)
    {
        if (TryMatchWord(text, out length, out replacement)) return true;
        if (!_characters.TryGetValue(text[0], out string? character)) return false;
        length = 1;
        replacement = character;
        return true;
    }

    private static int GetStart(ReadOnlySpan<char> text) => (text[0] << 16) | text[1];

    private sealed record Entry(string Word, string Replacement);
}
