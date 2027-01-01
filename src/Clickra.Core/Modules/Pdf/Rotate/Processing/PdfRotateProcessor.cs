using Clickra.Core.Processors;
using Clickra.Core.Rendering;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Clickra.Core.Modules.Pdf.Rotate.Processing;

/// <summary>
/// Writes a copy of a PDF whose pages are turned. Only the direction each page is shown in changes, so text stays
/// text and pictures keep their quality.
/// </summary>
public sealed class PdfRotateProcessor(ImageTurn turn) : SingleFileProcessorBase
{
    private const int FullCircle = 360;
    private const int OpenedProgress = 10;
    private const int SavingProgress = 70;

    protected override string GetOutputSuffix() => "_rotated.pdf";

    protected override void ProcessSingleFile(
        string fullPath,
        string targetOutputPath,
        int fileIndex,
        int totalFiles,
        Dictionary<string, object>? options,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        string language = ExecutionLocalizationOptions.ReadLanguage(options);
        Report(OpenedProgress, "core_progress_reading_pdf");
        using PdfDocument document = PdfReader.Open(fullPath, PdfDocumentOpenMode.Modify);
        foreach (PdfPage page in document.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            page.Rotate = (ReadAngle(page) + Angle(turn)) % FullCircle;
        }

        Report(SavingProgress, "core_progress_saving");
        // The finished file appears in one step, so stopping leaves nothing half-written behind.
        string unfinished = $"{targetOutputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            document.Save(unfinished);
            cancellationToken.ThrowIfCancellationRequested();
            System.IO.File.Move(unfinished, targetOutputPath, overwrite: true);
        }
        finally
        {
            System.IO.File.Delete(unfinished);
        }

        void Report(int percent, string key) => onProgress?.Invoke(
            ProgressCalculator.GetProgressBase(fileIndex) + percent,
            ProgressCalculator.GetProgressMax(totalFiles),
            ExecutionLocalizationOptions.Text(language, key));
    }

    /// <summary>The page's own direction as a quarter turn from 0 to 270; files may also count backwards, as in -90.</summary>
    private static int ReadAngle(PdfPage page)
    {
        const int quarter = 90;
        int angle = (int)Math.Round(page.Elements.GetReal("/Rotate") / quarter) * quarter % FullCircle;
        return angle < 0 ? angle + FullCircle : angle;
    }

    private static int Angle(ImageTurn turn) => turn switch
    {
        ImageTurn.Right => 90,
        ImageTurn.Left => 270,
        ImageTurn.HalfTurn => 180,
        _ => throw new ArgumentOutOfRangeException(nameof(turn), turn, "PDF pages can only be rotated."),
    };
}
