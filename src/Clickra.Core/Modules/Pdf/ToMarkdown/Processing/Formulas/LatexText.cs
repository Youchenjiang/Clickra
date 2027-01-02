using System.Text;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;

/// <summary>Puts pieces of LaTeX together with a space where one is needed to keep them apart.</summary>
internal sealed class LatexText
{
    private static readonly HashSet<string> TextWords = new("if otherwise else for and or where when with then such that all is in to of as".Split(' '), StringComparer.Ordinal);

    private readonly StringBuilder _text = new();
    private bool _endsWithCommand;
    private bool _endsWithScript;

    public void Add(string latex)
    {
        bool needsRoom = (_endsWithCommand || _endsWithScript) && char.IsLetterOrDigit(latex[0]) || NeedsRoom(latex) || _text.Length > 0 && NeedsRoomAfter();
        if (_text.Length > 0 && _text[^1] is not ('(' or '[' or '{' or '|') && needsRoom) _text.Append(' ');
        _endsWithScript = false;
        _text.Append(latex);
        int slash = latex.LastIndexOf('\\');
        _endsWithCommand = slash >= 0 && slash < latex.Length - 1 && latex.Skip(slash + 1).All(char.IsLetter);
    }

    /// <summary>A wide gap, such as the one between a formula and its condition.</summary>
    public void AddGap()
    {
        if (_text.Length > 0) Add("\\quad");
    }

    /// <summary>A name of several letters, such as that of a function, or words of text inside a formula.</summary>
    public void AddWord(string word, bool isSlanted)
    {
        if (LatexSigns.IsFunction(word)) Add(LatexSigns.WriteFunction(word));
        else if (!isSlanted && (word.Contains(' ', StringComparison.Ordinal) || TextWords.Contains(word))) Add($"\\text{{ {word} }}");
        else if (word.Length == 1 && !char.IsLetter(word[0])) Add(word);
        else if (!isSlanted) Add($"\\mathrm{{{word}}}");
        else Add(word.Length == 1 ? word : $"\\mathit{{{word}}}");
    }

    public void AddScript(char sign, string latex)
    {
        _text.Append(sign).Append(latex.Length == 1 ? latex : $"{{{latex}}}");
        (_endsWithCommand, _endsWithScript) = (false, true);
    }

    public void AddPrimes(int count)
    {
        _text.Append('\'', count);
        _endsWithCommand = false;
    }

    public override string ToString() => _text.ToString();

    private static bool NeedsRoom(string latex) => latex is "=" or "+" or "-" or "<" or ">" || latex.StartsWith('\\') && latex.Length > 2 && char.IsLetter(latex[1]);

    private bool NeedsRoomAfter() => _text[^1] is '=' or '+' or '<' or '>' or ',' || _text[^1] == '-' && _text.Length > 2 && _text[^2] == ' ';
}
