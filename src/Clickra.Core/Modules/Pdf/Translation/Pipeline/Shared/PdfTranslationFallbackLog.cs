using Clickra.Core.Diagnostics;

namespace Clickra.Core.Modules.Pdf.Translation.Pipeline;

/// <summary>Notes the optional steps a translation went on without. Only the step and the kind of error
/// are written, because an error message can quote text from the document.</summary>
internal static class PdfTranslationFallbackLog
{
    public static void Skipped(string step, Exception ex) =>
        ClickraLog.Warn("PdfTranslate", $"{step} ({ex.GetType().Name})");
}
