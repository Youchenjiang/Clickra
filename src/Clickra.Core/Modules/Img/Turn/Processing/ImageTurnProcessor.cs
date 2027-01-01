using Clickra.Core.Modules.Img.Shared.Infrastructure;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Img.Turn.Processing;

/// <summary>Writes a turned or mirrored copy of a picture.</summary>
public sealed class ImageTurnProcessor(ImageTurn turn) : SingleFileProcessorBase
{
    private const int StartProgress = 10;

    protected override string GetOutputSuffix() => "_turned.png";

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
        onProgress?.Invoke(
            ProgressCalculator.GetProgressBase(fileIndex) + StartProgress,
            ProgressCalculator.GetProgressMax(totalFiles),
            ExecutionLocalizationOptions.Text(language, "core_progress_reading_file", ("name", Path.GetFileName(fullPath))));
        var edit = new ImageEdit((service, source) => service.Turn(source, turn), SwapsSides: turn.SwapsSides());
        ImageRewriter.Rewrite(fullPath, targetOutputPath, edit, language, cancellationToken);
    }
}
