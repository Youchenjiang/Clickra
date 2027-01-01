using Clickra.Core.Modules.Img.Crop.Application;
using Clickra.Core.Modules.Img.Shared.Infrastructure;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Img.Crop.Processing;

/// <summary>Writes a copy of a picture that holds only one part of it. Everything outside is really gone.</summary>
public sealed class ImageCropProcessor(CropArea area) : SingleFileProcessorBase
{
    private const int StartProgress = 10;

    protected override string GetOutputSuffix() => "_cropped.png";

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
        string name = Path.GetFileName(fullPath);
        onProgress?.Invoke(
            ProgressCalculator.GetProgressBase(fileIndex) + StartProgress,
            ProgressCalculator.GetProgressMax(totalFiles),
            ExecutionLocalizationOptions.Text(language, "core_progress_reading_file", ("name", name)));
        ImageRewriter.Rewrite(fullPath, targetOutputPath, new ImageEdit(Crop, RemovesPixels: true), language, cancellationToken);

        IBitmapImage Crop(IBitmapService service, IBitmapImage source) => service.Crop(
            source,
            area.ToPixels(source.Width, source.Height) ?? throw new InvalidOperationException(
                ExecutionLocalizationOptions.Text(language, "error_crop_outside_image", ("name", name))));
    }
}
