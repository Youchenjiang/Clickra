namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Formulas;

/// <summary>A formula holds something that can't be written in LaTeX, so it is kept as a picture.</summary>
public sealed class FormulaNotUnderstoodException() : Exception("The formula cannot be written in LaTeX.");
