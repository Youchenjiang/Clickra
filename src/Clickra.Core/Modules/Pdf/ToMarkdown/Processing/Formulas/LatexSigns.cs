namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;

/// <summary>The LaTeX commands for the signs of formulas.</summary>
internal static class LatexSigns
{
    /// <summary>One sign and its command per word.</summary>
    private const string Commands = """
        α \alpha β \beta γ \gamma δ \delta ε \varepsilon ϵ \epsilon ζ \zeta η \eta θ \theta ϑ \vartheta ι \iota κ \kappa λ \lambda
        μ \mu µ \mu ν \nu ξ \xi π \pi ϖ \varpi ρ \rho ϱ \varrho σ \sigma ς \varsigma τ \tau υ \upsilon φ \varphi ϕ \phi χ \chi ψ \psi ω \omega
        Γ \Gamma Δ \Delta ∆ \Delta Θ \Theta Λ \Lambda Ξ \Xi Π \Pi Σ \Sigma Υ \Upsilon Φ \Phi Ψ \Psi Ω \Omega Ω \Omega
        ∑ \sum ∏ \prod ∐ \coprod ∫ \int ∬ \iint ∭ \iiint ∮ \oint ⋃ \bigcup ⋂ \bigcap ⨆ \bigsqcup ⋁ \bigvee ⋀ \bigwedge
        ⨁ \bigoplus ⨂ \bigotimes ⨀ \bigodot
        ≤ \le ≥ \ge ⩽ \leqslant ⩾ \geqslant ≪ \ll ≫ \gg ≠ \neq ≡ \equiv ≈ \approx ≃ \simeq ≅ \cong ∼ \sim ∝ \propto ≺ \prec ≻ \succ ⪯ \preceq ⪰ \succeq
        ≲ \lesssim ≳ \gtrsim ≜ \triangleq ≐ \doteq ⊢ \vdash ⊨ \models ⊥ \perp ∥ \| ‖ \| ∣ \mid ∤ \nmid
        ∈ \in ∉ \notin ∋ \ni ⊂ \subset ⊃ \supset ⊆ \subseteq ⊇ \supseteq ⊊ \subsetneq ∪ \cup ∩ \cap ∖ \setminus ∅ \emptyset ⊔ \sqcup ⊓ \sqcap
        → \to ← \leftarrow ↔ \leftrightarrow ⇒ \Rightarrow ⇐ \Leftarrow ⇔ \Leftrightarrow ↦ \mapsto ↑ \uparrow ↓ \downarrow ⟶ \longrightarrow ⟵ \longleftarrow
        ⟹ \Longrightarrow ⟺ \Longleftrightarrow ↪ \hookrightarrow ⇝ \rightsquigarrow ⇀ \rightharpoonup ↠ \twoheadrightarrow
        · \cdot ⋅ \cdot × \times ÷ \div ± \pm ∓ \mp ∗ * ⋆ \star ◦ \circ ∘ \circ • \bullet ⊕ \oplus ⊖ \ominus ⊗ \otimes ⊙ \odot ∧ \wedge ∨ \vee ¬ \neg † \dagger ‡ \ddagger
        ∀ \forall ∃ \exists ∄ \nexists ∂ \partial ∇ \nabla ∞ \infty ℓ \ell ℏ \hbar ℜ \Re ℑ \Im ℵ \aleph ∠ \angle △ \triangle □ \square ■ \blacksquare ◇ \diamond ⋄ \diamond
        … \ldots ⋯ \cdots ⋮ \vdots ⋱ \ddots ′ ' ″ '' − - – - ⟨ \langle ⟩ \rangle 〈 \langle 〉 \rangle ⌊ \lfloor ⌋ \rfloor ⌈ \lceil ⌉ \rceil
        ∶ : ∴ \therefore ∵ \because ⊤ \top ℝ \mathbb{R} ℕ \mathbb{N} ℤ \mathbb{Z} ℚ \mathbb{Q} ℂ \mathbb{C} ℙ \mathbb{P} ° ^{\circ} ‰ \text{‰}
        % \% # \# & \& $ \$ _ \_ { \{ } \} ~ \sim
        """;

    private static readonly Dictionary<string, string> BySign = ReadCommands();

    private static readonly HashSet<string> Large = new("∑ ∏ ∐ ∫ ∬ ∭ ∮ ⋃ ⋂ ⨆ ⋁ ⋀ ⨁ ⨂ ⨀".Split(' '), StringComparer.Ordinal);

    private static readonly HashSet<string> Functions = new(
        "arccos arcsin arctan arg cos cosh cot coth csc deg det dim exp gcd hom inf ker lg lim liminf limsup ln log max min Pr sec sin sinh sup tan tanh".Split(' '),
        StringComparer.Ordinal);

    /// <summary>Functions that have what they run over below them.</summary>
    private static readonly HashSet<string> WithLimits = new("argmax argmin det gcd inf lim liminf limsup max min Pr sup".Split(' '), StringComparer.Ordinal);

    private static Dictionary<string, string> ReadCommands()
    {
        string[] words = Commands.Split((char[])[' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var signs = new Dictionary<string, string>(words.Length / 2, StringComparer.Ordinal);
        for (int i = 0; i + 1 < words.Length; i += 2) signs[words[i]] = words[i + 1];
        return signs;
    }

    public static bool IsLargeOperator(string sign) => Large.Contains(sign);

    public static string WriteFunction(string word) => Functions.Contains(word) ? "\\" + word : $"\\operatorname*{{{word}}}";

    public static bool IsFunction(string word) => Functions.Contains(word) || WithLimits.Contains(word);

    public static bool TakesLimits(string word) => WithLimits.Contains(word);

    /// <summary>The command for a sign, the sign itself when LaTeX takes it as it is, or null when it is not known.</summary>
    public static string? Find(string text)
    {
        if (BySign.TryGetValue(text, out string? command)) return command;
        foreach (char letter in text)
        {
            if (letter is <= ' ' or '\\' or '^' or > '~') return null;
        }
        return text;
    }
}
