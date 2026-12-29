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

                int placeholderIndex = text.IndexOf(placeholder, StringComparison.Ordinal);
                int literalIndex = -1;
                int searchFrom = 0;
                int closestDistance = int.MaxValue;
                while (searchFrom < text.Length)
                {
                    int candidate = text.IndexOf(literal, searchFrom, StringComparison.Ordinal);
                    if (candidate < 0) break;
                    int distance = Math.Abs(candidate - placeholderIndex);
                    if (distance < closestDistance)
                    {
                        closestDistance = distance;
                        literalIndex = candidate;
                    }
                    searchFrom = candidate + literal.Length;
                }

                if (literalIndex >= 0)
                {
                    text = text.Remove(literalIndex, literal.Length);
                    text = Regex.Replace(text, @"[ \t]{2,}", " ", RegexOptions.None, TimeSpan.FromSeconds(1));
                }
            }

            return text;
        }

    }
