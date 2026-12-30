using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Clickra.Core;

/// <summary>The two ways of writing Chinese.</summary>
internal enum ChineseScript
{
    /// <summary>Traditional Chinese as written in Taiwan.</summary>
    Traditional,

    /// <summary>Simplified Chinese as written in mainland China.</summary>
    Simplified
}

/// <summary>
/// Converts between Simplified and Traditional Chinese by words, so that one character with several counterparts
/// gets the right one: 头发 becomes 頭髮 and 发现 becomes 發現. The words come from OpenCC and from Clickra's own list.
/// </summary>
internal sealed class ChineseTextConverter
{
    /// <summary>From this share of kana on, a line without anything that only Chinese has is taken as Japanese.</summary>
    private const double JapaneseKanaShare = 0.1;

    private static readonly Lazy<ChineseTextConverter> ToTraditional = new(() => new ChineseTextConverter(ChineseScript.Traditional, true));
    private static readonly Lazy<ChineseTextConverter> ToTraditionalCharacters = new(() => new ChineseTextConverter(ChineseScript.Traditional, false));
    private static readonly Lazy<ChineseTextConverter> ToSimplified = new(() => new ChineseTextConverter(ChineseScript.Simplified, true));
    private static readonly Lazy<ChineseTextConverter> ToSimplifiedCharacters = new(() => new ChineseTextConverter(ChineseScript.Simplified, false));

    /// <summary>Whole words with a result of their own, which no later step changes.</summary>
    private readonly ChineseWordList _ownWords;

    /// <summary>The words that keep a text apart: replacements only happen inside one of them, or between two.</summary>
    private readonly ChineseWordList _phrases;

    /// <summary>Each list is applied to the result of the one before.</summary>
    private readonly ChineseWordList[] _steps;

    /// <summary>Characters that are only used in the script to convert from.</summary>
    private readonly HashSet<char> _sourceCharacters;

    /// <summary>Those of them that modern Japanese does not use, so a line with one is Chinese.</summary>
    private readonly HashSet<char> _chineseCharacters;

    private ChineseTextConverter(ChineseScript target, bool withWording)
    {
        var openCc = new ChineseWordFile("opencc.txt");
        var clickra = new ChineseWordFile("clickra.txt");
        string name = target == ChineseScript.Traditional ? "traditional" : "simplified";

        var characters = new Dictionary<string, string>(StringComparer.Ordinal);
        var phrases = new Dictionary<string, string>(StringComparer.Ordinal);
        var regional = new Dictionary<string, string>(StringComparer.Ordinal);
        var ownWords = new Dictionary<string, string>(StringComparer.Ordinal);
        openCc.AddTo(characters, $"{name} characters");
        openCc.AddTo(phrases, $"{name} phrases", characters);
        clickra.AddTo(characters, $"{name} characters");
        openCc.AddTo(regional, $"{name} forms");
        clickra.AddTo(ownWords, name);
        if (withWording)
        {
            openCc.AddTo(regional, $"{name} wording");
            foreach (string word in clickra.ReadWords($"{name} everyday words"))
                regional.Remove(word);
            clickra.AddTo(ownWords, $"{name} wording");
        }
        clickra.AddTo(regional, $"{name} forms");

        _ownWords = new ChineseWordList(ownWords);
        _phrases = new ChineseWordList(phrases);
        _sourceCharacters = FindSourceCharacters(characters, phrases);
        _chineseCharacters = FindChineseCharacters(target, openCc);

        // The regional step works on Traditional text, so it comes after the characters or before them.
        foreach (KeyValuePair<string, string> phrase in phrases)
            characters[phrase.Key] = phrase.Value;
        var script = new ChineseWordList(characters);
        var region = new ChineseWordList(regional);
        _steps = target == ChineseScript.Traditional ? [script, region] : [region, script];
    }

    /// <summary>
    /// The converter for a script. With <paramref name="withWording"/>, words that differ between Taiwan and
    /// mainland China change too, such as 软件 to 軟體 instead of 軟件.
    /// </summary>
    public static ChineseTextConverter For(ChineseScript target, bool withWording) => (target, withWording) switch
    {
        (ChineseScript.Traditional, true) => ToTraditional.Value,
        (ChineseScript.Traditional, false) => ToTraditionalCharacters.Value,
        (_, true) => ToSimplified.Value,
        _ => ToSimplifiedCharacters.Value
    };

    /// <summary>Converts a text line by line.</summary>
    public string Convert(string text) => ConvertTogether([text])[0];

    /// <summary>
    /// Converts a line that is stored in pieces, such as the differently formatted parts of a paragraph. Words that
    /// run across two pieces are found as well, and every piece keeps its place.
    /// </summary>
    public string[] ConvertTogether(IReadOnlyList<string> pieces)
    {
        string text = pieces.Count == 1 ? pieces[0] : string.Concat(pieces);
        var pieceOf = new int[text.Length];
        for (int piece = 0, position = 0; piece < pieces.Count; position += pieces[piece++].Length)
            Array.Fill(pieceOf, piece, position, pieces[piece].Length);

        var results = new StringBuilder[pieces.Count];
        for (int i = 0; i < results.Length; i++)
            results[i] = new StringBuilder(pieces[i].Length);

        for (int start = 0; start < text.Length;)
        {
            int end = text.IndexOf('\n', start);
            end = end < 0 ? text.Length : end + 1;
            Append(ConvertLine(text.AsSpan(start, end - start)), start, pieceOf, results);
            start = end;
        }

        return Array.ConvertAll(results, result => result.ToString());
    }

    /// <summary>Whether a line still has characters that are only used in the script to convert from.</summary>
    public bool NeedsConversion(string line) => ContainsAny(line, _sourceCharacters) && !IsJapanese(line);

    private static void Append(MappedText converted, int start, int[] pieceOf, StringBuilder[] results)
    {
        for (int i = 0; i < converted.Text.Count; i++)
        {
            // Both halves of a surrogate pair have to stay in one piece.
            int origin = i > 0 && char.IsLowSurrogate(converted.Text[i]) ? converted.Origins[i - 1] : converted.Origins[i];
            results[pieceOf[start + origin]].Append(converted.Text[i]);
        }
    }

    private MappedText ConvertLine(ReadOnlySpan<char> line)
    {
        var result = new MappedText(line.Length);
        if (IsJapanese(line))
        {
            result.AppendUnchanged(line, 0);
            return result;
        }

        int unmatched = 0;
        int position = 0;
        while (position < line.Length)
        {
            ReadOnlySpan<char> rest = line[position..];
            bool isPhrase = _phrases.TryMatchWord(rest, out int phraseLength, out _);
            if (_ownWords.TryMatch(rest, out int ownLength, out string ownResult) &&
                ownLength >= phraseLength &&
                !CutsPhrase(rest, ownLength))
            {
                AppendSegment(result, line, unmatched, position);
                result.Append(ownResult, position, ownLength);
                position = unmatched = position + ownLength;
            }
            else if (isPhrase)
            {
                AppendSegment(result, line, unmatched, position);
                AppendSegment(result, line, position, position + phraseLength);
                position = unmatched = position + phraseLength;
            }
            else
            {
                position++;
            }
        }

        AppendSegment(result, line, unmatched, line.Length);
        return result;
    }

    /// <summary>
    /// Whether a word that starts here would end in the middle of a phrase, as 打开文件 does in 打开文件夹.
    /// </summary>
    private bool CutsPhrase(ReadOnlySpan<char> text, int length)
    {
        for (int start = 1; start < length; start++)
        {
            if (_phrases.TryMatchWord(text[start..], out int phraseLength, out _) && start + phraseLength > length)
                return true;
        }

        return false;
    }

    private void AppendSegment(MappedText result, ReadOnlySpan<char> line, int start, int end)
    {
        if (start == end) return;
        var segment = new MappedText(end - start);
        segment.AppendUnchanged(line[start..end], start);
        foreach (ChineseWordList step in _steps)
            segment = Replace(segment, step);
        result.Append(segment);
    }

    private static MappedText Replace(MappedText source, ChineseWordList words)
    {
        var result = new MappedText(source.Text.Count);
        ReadOnlySpan<char> text = CollectionsMarshal.AsSpan(source.Text);
        for (int position = 0; position < text.Length;)
        {
            if (words.TryMatch(text[position..], out int length, out string replacement))
            {
                for (int i = 0; i < replacement.Length; i++)
                    result.Append(replacement[i], source.Origins[position + Math.Min(i, length - 1)]);
                position += length;
            }
            else
            {
                result.Append(text[position], source.Origins[position]);
                position++;
            }
        }

        return result;
    }

    private static bool ContainsAny(ReadOnlySpan<char> line, HashSet<char> characters)
    {
        foreach (char character in line)
        {
            if (characters.Contains(character)) return true;
        }

        return false;
    }

    /// <summary>Japanese shares many characters with Chinese, and converting them would misspell it.</summary>
    private bool IsJapanese(ReadOnlySpan<char> line)
    {
        int kana = 0, others = 0;
        foreach (char character in line)
        {
            if (character is >= '\u3041' and <= '\u3096' or >= '\u30A1' and <= '\u30FA') kana++;
            else if (character is >= '\u3400' and <= '\u9FFF') others++;
        }

        return kana > 0 && kana >= (kana + others) * JapaneseKanaShare && !ContainsAny(line, _chineseCharacters);
    }

    private static HashSet<char> FindSourceCharacters(Dictionary<string, string> characters, Dictionary<string, string> phrases)
    {
        // 后, 里 and 台 are in both scripts: they also appear in converted text.
        var usedInTarget = new HashSet<char>();
        foreach (string converted in characters.Values)
            usedInTarget.UnionWith(converted);
        foreach (string converted in phrases.Values)
            usedInTarget.UnionWith(converted);

        var result = new HashSet<char>();
        foreach (string character in characters.Keys)
        {
            if (character.Length == 1 && !usedInTarget.Contains(character[0]))
                result.Add(character[0]);
        }

        return result;
    }

    /// <summary>
    /// Japanese has simplified some characters like Chinese, and kept the Traditional form of most others. What
    /// is left tells Chinese from Japanese.
    /// </summary>
    private HashSet<char> FindChineseCharacters(ChineseScript target, ChineseWordFile openCc)
    {
        var japanese = new Dictionary<string, string>(StringComparer.Ordinal);
        openCc.AddTo(japanese, "japanese characters");
        var newForms = new HashSet<char>();
        var oldForms = new HashSet<char>();
        foreach (KeyValuePair<string, string> character in japanese)
        {
            newForms.Add(character.Key[0]);
            oldForms.Add(character.Value[0]);
        }

        var result = new HashSet<char>(_sourceCharacters);
        if (target == ChineseScript.Traditional)
            result.ExceptWith(newForms);
        else
            result.IntersectWith(oldForms);
        return result;
    }

    /// <summary>Text that knows for each character where it came from.</summary>
    private sealed class MappedText(int capacity)
    {
        public List<char> Text { get; } = new(capacity);
        public List<int> Origins { get; } = new(capacity);

        public void Append(char character, int origin)
        {
            Text.Add(character);
            Origins.Add(origin);
        }

        public void Append(string replacement, int start, int length)
        {
            for (int i = 0; i < replacement.Length; i++)
                Append(replacement[i], start + Math.Min(i, length - 1));
        }

        public void Append(MappedText other)
        {
            Text.AddRange(other.Text);
            Origins.AddRange(other.Origins);
        }

        public void AppendUnchanged(ReadOnlySpan<char> text, int start)
        {
            for (int i = 0; i < text.Length; i++)
                Append(text[i], start + i);
        }
    }
}
