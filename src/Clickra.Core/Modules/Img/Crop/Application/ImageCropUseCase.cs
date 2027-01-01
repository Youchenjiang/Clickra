using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Crop.Processing;
using Clickra.Core.Modules.Img.Shared.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Img.Crop.Application;

/// <summary>Application workflow that keeps one part of each picture.</summary>
public sealed class ImageCropUseCase(IConversionSettings? settings = null) : ImageEditUseCaseBase(settings)
{
    public const string CommandName = "img-crop";

    public override string Command => CommandName;
    public override RequiredInputType InputRequirement => RequiredInputType.CustomOptions;
    protected override string NameSuffix => "_cropped";

    protected override ConversionValidationResult ValidateOptions(ConversionRequest request)
    {
        if (ImageCropOptions.Read(request.Options) is not { } areas)
        {
            return ConversionValidationResult.Failure(
                "Cropping needs an area such as 0,0,800,600 or 10%,10%,80%,80% (left, top, width, height).");
        }
        return areas.Count == 1 || areas.Count == request.InputFiles.Count
            ? ConversionValidationResult.Success()
            : ConversionValidationResult.Failure("Cropping needs one area for all images, or one for each image.");
    }

    protected override IFileProcessor CreateProcessor(int index, ConversionPlan plan)
    {
        IReadOnlyList<CropArea> areas = ImageCropOptions.Read(plan.NormalizedOptions)!;
        return new ImageCropProcessor(areas.Count == 1 ? areas[0] : areas[index]);
    }
}
