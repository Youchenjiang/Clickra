using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Clickra.Core;

/// <summary>One of the embedded word files, which are divided into named sections.</summary>
internal sealed class ChineseWordFile
{
    private readonly Dictionary<string, Dictionary<string, string?>> _sections = new(StringComparer.Ordinal);

    /// <param name="name">File name in Resources/Chinese.</param>
    public ChineseWordFile(string name)
    {
        using Stream stream = typeof(ChineseWordFile).Assembly.GetManifestResourceStream($"Clickra.Core.Resources.Chinese.{name}")
            ?? throw new InvalidOperationException($"The word file '{name}' is missing.");
        using var reader = new StreamReader(stream);

        var section = new Dictionary<string, string?>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '[')
            {
                section = new Dictionary<string, string?>(StringComparer.Ordinal);
                _sections[line.Trim('[', ']')] = section;
                continue;
            }

            int tab = line.IndexOf('\t');
            section[tab < 0 ? line : line[..tab]] = tab < 0 ? null : line[(tab + 1)..];
        }
    }

    /// <summary>The words of a section, or none when the file does not have it.</summary>
    public IReadOnlyCollection<string> ReadWords(string section) =>
        _sections.TryGetValue(section, out Dictionary<string, string?>? words) ? words.Keys : [];

    /// <summary>
    /// Adds the words of a section with their replacements, over those already there. A word without one is
    /// replaced character by character.
    /// </summary>
    public void AddTo(Dictionary<string, string> target, string section, Dictionary<string, string>? characters = null)
    {
        if (!_sections.TryGetValue(section, out Dictionary<string, string?>? words)) return;
        foreach (KeyValuePair<string, string?> word in words)
            target[word.Key] = word.Value ?? ReplaceCharacters(word.Key, characters);
    }

    private static string ReplaceCharacters(string word, Dictionary<string, string>? characters)
    {
        if (characters is null) return word;
        var result = new StringBuilder(word.Length);
        foreach (Rune character in word.EnumerateRunes())
        {
            string text = character.ToString();
            result.Append(characters.GetValueOrDefault(text, text));
        }

        return result.ToString();
    }
}
