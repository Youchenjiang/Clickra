using System.Text;
using System.Xml.Linq;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Processing;

/// <summary>Writes the formulas of Word as LaTeX, which formulas in Markdown use.</summary>
internal static class WordMath
{
    private static readonly HashSet<string> Functions = new(StringComparer.Ordinal)
    {
        "sin", "cos", "tan", "cot", "sec", "csc", "arcsin", "arccos", "arctan", "sinh", "cosh", "tanh",
        "log", "ln", "lg", "exp", "min", "max", "lim", "sup", "inf", "det", "dim", "gcd", "arg", "deg", "Pr"
    };

    private static readonly Dictionary<char, string> Symbols = new()
    {
        ['α'] = "alpha", ['β'] = "beta", ['γ'] = "gamma", ['δ'] = "delta", ['ε'] = "varepsilon", ['ϵ'] = "epsilon", ['ζ'] = "zeta",
        ['η'] = "eta", ['θ'] = "theta", ['ι'] = "iota", ['κ'] = "kappa", ['λ'] = "lambda", ['μ'] = "mu", ['ν'] = "nu", ['ξ'] = "xi",
        ['π'] = "pi", ['ρ'] = "rho", ['σ'] = "sigma", ['τ'] = "tau", ['υ'] = "upsilon", ['φ'] = "varphi", ['ϕ'] = "phi",
        ['χ'] = "chi", ['ψ'] = "psi", ['ω'] = "omega", ['Γ'] = "Gamma", ['Δ'] = "Delta", ['Θ'] = "Theta", ['Λ'] = "Lambda",
        ['Ξ'] = "Xi", ['Π'] = "Pi", ['Σ'] = "Sigma", ['Φ'] = "Phi", ['Ψ'] = "Psi", ['Ω'] = "Omega",
        ['×'] = "times", ['÷'] = "div", ['±'] = "pm", ['∓'] = "mp", ['⋅'] = "cdot", ['·'] = "cdot", ['∗'] = "ast", ['∘'] = "circ",
        ['≤'] = "le", ['≥'] = "ge", ['≠'] = "ne", ['≈'] = "approx", ['≡'] = "equiv", ['∼'] = "sim", ['∝'] = "propto", ['≪'] = "ll", ['≫'] = "gg",
        ['∈'] = "in", ['∉'] = "notin", ['∋'] = "ni", ['⊂'] = "subset", ['⊆'] = "subseteq", ['⊃'] = "supset", ['⊇'] = "supseteq",
        ['∪'] = "cup", ['∩'] = "cap", ['∅'] = "emptyset", ['∀'] = "forall", ['∃'] = "exists", ['¬'] = "neg", ['∧'] = "land", ['∨'] = "lor",
        ['→'] = "to", ['←'] = "leftarrow", ['↔'] = "leftrightarrow", ['⇒'] = "Rightarrow", ['⇐'] = "Leftarrow", ['⇔'] = "Leftrightarrow", ['↦'] = "mapsto",
        ['∞'] = "infty", ['∂'] = "partial", ['∇'] = "nabla", ['∑'] = "sum", ['∏'] = "prod", ['∫'] = "int", ['∬'] = "iint", ['∭'] = "iiint", ['∮'] = "oint",
        ['…'] = "ldots", ['⋯'] = "cdots", ['⋮'] = "vdots", ['⋱'] = "ddots", ['⊕'] = "oplus", ['⊗'] = "otimes", ['⊥'] = "perp", ['∥'] = "parallel",
        ['ℝ'] = "mathbb{R}", ['ℕ'] = "mathbb{N}", ['ℤ'] = "mathbb{Z}", ['ℚ'] = "mathbb{Q}", ['ℂ'] = "mathbb{C}", ['ℓ'] = "ell", ['′'] = "prime",
        ['⟨'] = "langle", ['⟩'] = "rangle", ['⌊'] = "lfloor", ['⌋'] = "rfloor", ['⌈'] = "lceil", ['⌉'] = "rceil", ['‖'] = "|"
    };

    private static readonly Dictionary<string, string> Accents = new(StringComparer.Ordinal)
    {
        ["\u0302"] = "hat", ["\u0303"] = "tilde", ["\u0304"] = "bar", ["\u0305"] = "bar", ["\u0307"] = "dot", ["\u0308"] = "ddot",
        ["\u20D7"] = "vec", ["\u030C"] = "check", ["\u0306"] = "breve", ["¯"] = "bar", ["^"] = "hat", ["~"] = "tilde"
    };

    /// <summary>Reads a formula, or each line of a group of formulas.</summary>
    public static string Read(XElement formula)
    {
        List<XElement> lines = formula.Children("oMath").ToList();
        if (lines.Count <= 1) return ReadChildren(lines.FirstOrDefault() ?? formula).Trim();
        return $"\\begin{{aligned}}\n{string.Join(" \\\\\n", lines.Select(line => ReadChildren(line).Trim()))}\n\\end{{aligned}}";
    }

    private static string ReadChildren(XElement? parent)
    {
        var latex = new StringBuilder();
        foreach (XElement child in parent?.Elements() ?? [])
        {
            string part = ReadElement(child);
            // "\alpha" and "x" have to stay apart, but "\alpha" and "+" need no space.
            if (part.Length > 0 && char.IsAsciiLetter(part[0]) && EndsWithCommand(latex)) latex.Append(' ');
            latex.Append(part);
        }
        return latex.ToString();
    }

    private static bool EndsWithCommand(StringBuilder latex)
    {
        int i = latex.Length - 1;
        while (i >= 0 && char.IsAsciiLetter(latex[i])) i--;
        return i >= 0 && i < latex.Length - 1 && latex[i] == '\\';
    }

    private static string ReadElement(XElement element) => element.Name.LocalName switch
    {
        "r" => ReadRun(element),
        "f" => ReadFraction(element),
        "sSup" => $"{Base(element)}^{Group(element, "sup")}",
        "sSub" => $"{Base(element)}_{Group(element, "sub")}",
        "sSubSup" => $"{Base(element)}_{Group(element, "sub")}^{Group(element, "sup")}",
        "sPre" => $"{{}}_{Group(element, "sub")}^{Group(element, "sup")}{Base(element)}",
        "rad" => ReadRoot(element),
        "nary" => ReadLargeOperator(element),
        "d" => ReadBrackets(element),
        "m" => $"\\begin{{matrix}}{ReadRows(element.Children("mr").Select(row => string.Join(" & ", row.Children("e").Select(ReadChildren))))}\\end{{matrix}}",
        "eqArr" => $"\\begin{{aligned}}{ReadRows(element.Children("e").Select(ReadChildren))}\\end{{aligned}}",
        "func" => $"{ReadChildren(element.Child("fName"))}{Group(element, "e")}",
        "acc" => ReadAccent(element),
        "bar" => $"\\{(element.Child("barPr").Val("pos") == "top" ? "overline" : "underline")}{Group(element, "e")}",
        "groupChr" => $"\\{(element.Child("groupChrPr").Val("pos") == "top" ? "overbrace" : "underbrace")}{Group(element, "e")}",
        "limLow" => ReadLimit(element, '_', "underset"),
        "limUpp" => ReadLimit(element, '^', "overset"),
        "borderBox" => $"\\boxed{Group(element, "e")}",
        _ when element.Name.LocalName.EndsWith("Pr", StringComparison.Ordinal) => "",
        _ => ReadChildren(element)
    };

    private static string Group(XElement parent, string name) => $"{{{ReadChildren(parent.Child(name)).Trim()}}}";

    /// <summary>What an exponent or index belongs to. More than one sign needs braces.</summary>
    private static string Base(XElement parent)
    {
        string content = ReadChildren(parent.Child("e")).Trim();
        bool isOneSign = content.Length == 1 || (content.StartsWith('\\') && content.Skip(1).All(char.IsAsciiLetter));
        return isOneSign ? content : $"{{{content}}}";
    }

    private static string ReadRun(XElement run)
    {
        string text = string.Concat(run.Children("t").Select(part => part.Value));
        if (text.Length == 0) return "";
        XElement? properties = run.Child("rPr");
        bool isPlain = properties.Child("nor") is not null || properties.Val("sty") == "p";
        string word = text.Trim();
        if (isPlain && Functions.Contains(word)) return $"\\{word}";
        if (properties.Child("nor") is not null) return $"\\text{{{EscapeText(text)}}}";
        return Escape(text);
    }

    private static string EscapeText(string text) => string.Concat(text.Select(ch => ch is '%' or '$' or '#' or '&' or '_' or '{' or '}' ? $"\\{ch}" : ch.ToString()));

    private static string Escape(string text)
    {
        var latex = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            string sign = char.IsSurrogatePair(text, i) ? ReadStyledLetter(char.ConvertToUtf32(text, i++)) : ReadSign(text[i]);
            if (sign.Length > 0 && char.IsAsciiLetter(sign[0]) && EndsWithCommand(latex)) latex.Append(' ');
            latex.Append(sign);
        }
        return latex.ToString();
    }

    private static string ReadSign(char ch)
    {
        if (Symbols.TryGetValue(ch, out string? name)) return $"\\{name}";
        return ch switch
        {
            '%' or '$' or '#' or '&' or '_' or '{' or '}' => $"\\{ch}",
            '\\' => "\\backslash",
            '\u2212' => "-",
            '\u210E' => "h",
            '\u2061' or '\u2062' or '\u2063' or '\u200B' => "",
            '\u2003' => "\\quad ",
            // LaTeX has no Chinese letters among its signs, only in text.
            >= '\u2E80' => $"\\text{{{ch}}}",
            _ => ch.ToString()
        };
    }

    /// <summary>Word can write the letters of a formula as signs of their own, such as an italic x.</summary>
    private static string ReadStyledLetter(int codePoint)
    {
        const int First = 0x1D400;
        const int Last = 0x1D6A3;
        if (codePoint is < First or > Last) return char.ConvertFromUtf32(codePoint);
        int letter = (codePoint - First) % 52;
        return ((char)(letter < 26 ? 'A' + letter : 'a' + letter - 26)).ToString();
    }

    private static string ReadFraction(XElement element) => element.Child("fPr").Val("type") switch
    {
        "lin" or "skw" => $"{Group(element, "num")}/{Group(element, "den")}",
        "noBar" => $"\\genfrac{{}}{{}}{{0pt}}{{}}{Group(element, "num")}{Group(element, "den")}",
        _ => $"\\frac{Group(element, "num")}{Group(element, "den")}"
    };

    private static string ReadRoot(XElement element)
    {
        string degree = ReadChildren(element.Child("deg")).Trim();
        return degree.Length == 0 ? $"\\sqrt{Group(element, "e")}" : $"\\sqrt[{degree}]{Group(element, "e")}";
    }

    private static string ReadLargeOperator(XElement element)
    {
        string sign = ReadSign((element.Child("naryPr").Val("chr") is { Length: > 0 } chosen ? chosen : "∫")[0]);
        string from = ReadChildren(element.Child("sub")).Trim();
        string to = ReadChildren(element.Child("sup")).Trim();
        if (from.Length > 0) sign += $"_{{{from}}}";
        if (to.Length > 0) sign += $"^{{{to}}}";
        return $"{sign} {ReadChildren(element.Child("e")).Trim()}";
    }

    private static string ReadBrackets(XElement element)
    {
        XElement? properties = element.Child("dPr");
        string open = ReadBracket(properties.Child("begChr"), "(");
        string close = ReadBracket(properties.Child("endChr"), ")");
        string separator = properties.Val("sepChr") ?? "|";
        List<XElement> parts = element.Children("e").ToList();
        // A matrix inside plain brackets has a name of its own.
        if (parts is [var only] && only.Elements().Where(child => !child.Is("ctrlPr")).ToList() is [var matrix] && matrix.Is("m"))
        {
            string? kind = (open, close) switch { ("(", ")") => "pmatrix", ("[", "]") => "bmatrix", ("|", "|") => "vmatrix", _ => null };
            if (kind is not null) return ReadElement(matrix).Replace("{matrix}", $"{{{kind}}}", StringComparison.Ordinal);
        }
        string content = string.Join(separator, parts.Select(part => ReadChildren(part).Trim()));
        return $"\\left{open}{content}\\right{close}";
    }

    private static string ReadBracket(XElement? choice, string usual)
    {
        string sign = choice is null ? usual : choice.Attr("val") ?? "";
        return sign.Length == 0 ? "." : ReadSign(sign[0]);
    }

    private static string ReadRows(IEnumerable<string> rows) => $" {string.Join(" \\\\ ", rows)} ";

    private static string ReadAccent(XElement element) =>
        Accents.TryGetValue(element.Child("accPr").Val("chr") ?? "\u0302", out string? accent)
            ? $"\\{accent}{Group(element, "e")}"
            : ReadChildren(element.Child("e"));

    private static string ReadLimit(XElement element, char side, string general)
    {
        string name = ReadChildren(element.Child("e")).Trim();
        return name is "\\lim" or "\\max" or "\\min" or "\\sup" or "\\inf"
            ? $"{name}{side}{Group(element, "lim")}"
            : $"\\{general}{Group(element, "lim")}{{{name}}}";
    }
}
