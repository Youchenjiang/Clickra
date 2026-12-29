using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Pdf.Translation.Model;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline.TextProcessing;

    public static class FormulaLiteralCleaner
    {
        public static string RemoveDuplicateFormulaLiterals(
            string text, IReadOnlyList<MathFormula> formulas)
        {
            if (string.IsNullOrEmpty(text) || formulas == null || formulas.Count == 0)
                return text;

            for (int formulaId = 0; formulaId < formulas.Count; formulaId++)
            {
                string placeholder = $"{{v{formulaId}}}";
                if (!text.Contains(placeholder, StringComparison.Ordinal))
                    continue;

                string literal = FontUtilities.NormalizeMathValue(
                    string.Concat(formulas[formulaId].Letters.Select(letter => letter.Value))
                        .Normalize(NormalizationForm.FormKD));
                if (literal.Length < 3)
                    continue;

                int literalIndex = FindClosest(
                    text, literal, text.IndexOf(placeholder, StringComparison.Ordinal));
                if (literalIndex >= 0)
                {
                    text = text.Remove(literalIndex, literal.Length);
                    text = Regex.Replace(text, @"[ \t]{2,}", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
                }
            }

            return text;
        }

        /// <summary>Start of the occurrence nearest to a position, or -1 when the text has none.</summary>
        private static int FindClosest(string text, string value, int position)
        {
            int closest = -1;
            int candidate = text.IndexOf(value, StringComparison.Ordinal);
            while (candidate >= 0)
            {
                if (closest < 0 || Math.Abs(candidate - position) < Math.Abs(closest - position))
                    closest = candidate;
                candidate = text.IndexOf(value, candidate + value.Length, StringComparison.Ordinal);
            }
            return closest;
        }
    }
