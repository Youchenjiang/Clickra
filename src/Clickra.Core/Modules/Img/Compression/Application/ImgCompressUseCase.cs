using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Compression.Processing;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Img.Compression.Application;
using Clickra.Core.Modules.Img.Shared.Application;

/// <summary>Authoritative application workflow for compressing image files.</summary>
public sealed class ImgCompressUseCase : PerFileConversionUseCaseBase
{
    public const string CommandName = "img-compress";

    private readonly IConversionSettings _settings;

    public ImgCompressUseCase(IConversionSettings? settings = null) => _settings = settings ?? SavedConversionSettings.Instance;

    public override string Command => CommandName;
    protected override string UseCaseName => nameof(ImgCompressUseCase);
    protected override string InputRequirementError => "At least one image file is required.";
    protected override string OutputCountError => "Image compression requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported image input '{path}'.";
    protected override string GetOutputFileName(string input) =>
        Path.GetFileNameWithoutExtension(input) + "_compressed" + Path.GetExtension(input);
    protected override string NormalizeOutputOverride(string outputOverride) => outputOverride;

    protected override void ValidateOutputs(
        IReadOnlyList<string> inputs,
        IReadOnlyList<string> outputs,
        ConversionRequest request)
    {
        object? requested = null;
        _ = request.Options?.TryGetValue(ExecutionLocalizationOptions.LanguageKey, out requested);
        string language = requested?.ToString() ?? _settings.Language;
        ImageOutputSafety.EnsureUniqueOutputs(outputs, language);
        ImageOutputSafety.EnsureOutputsDoNotOverwriteInputs(inputs, outputs, language);
    }

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        var options = request.Options is null
            ? new Dictionary<string, object>(SnapshotSavedOptions(), StringComparer.Ordinal)
            : new Dictionary<string, object>(request.Options, StringComparer.Ordinal);

        bool hasValidLevel = options.TryGetValue("level", out object? rawLevel) &&
            rawLevel is string levelStr &&
            !string.IsNullOrWhiteSpace(levelStr) &&
            ImageCompressionOptions.TryParseLevel(levelStr, out _);

        if (!hasValidLevel)
        {
            int sliderLevel = ClickraSettings.ClampNumericSetting(
                ClickraSettings.ImageCompressLevel,
                _settings.ImageCompressionLevel);
            ImageCompressionLevel level = ImageCompressionOptions.FromSliderLevel(sliderLevel);
            options["level"] = ImageCompressionOptions.ToOptionName(level);
            if (!options.ContainsKey("quality"))
            {
                options["quality"] = ImageCompressionOptions.GetQuality(level);
            }
        }

        if (!options.ContainsKey("max_dimension"))
        {
            int maxDimension = ClickraSettings.ClampNumericSetting(
                ClickraSettings.ImageCompressMaxDimension,
                _settings.ImageCompressionMaxDimension);
            options["max_dimension"] = maxDimension;
        }

        if (!options.ContainsKey(ExecutionLocalizationOptions.LanguageKey))
        {
            options[ExecutionLocalizationOptions.LanguageKey] = _settings.Language;
        }
        return options;
    }

    private IReadOnlyDictionary<string, object> SnapshotSavedOptions()
    {
        int sliderLevel = ClickraSettings.ClampNumericSetting(
            ClickraSettings.ImageCompressLevel,
            _settings.ImageCompressionLevel);
        ImageCompressionLevel level = ImageCompressionOptions.FromSliderLevel(sliderLevel);
        int maxDimension = ClickraSettings.ClampNumericSetting(
            ClickraSettings.ImageCompressMaxDimension,
            _settings.ImageCompressionMaxDimension);

        return new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["level"] = ImageCompressionOptions.ToOptionName(level),
            ["quality"] = ImageCompressionOptions.GetQuality(level),
            ["max_dimension"] = maxDimension
        };
    }

    protected override object CreateExecutionState(ConversionPlan plan) =>
        new Dictionary<string, object>(plan.NormalizedOptions, StringComparer.Ordinal);

    protected override async Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken)
    {
        var options = (IReadOnlyDictionary<string, object>?)executionState
            ?? plan.NormalizedOptions;
        var processor = new ImageCompressionProcessor();
        await Task.Run(
            () => processor.Process(
                new List<string> { plan.Inputs[index] },
                plan.Outputs[index],
                new Dictionary<string, object>(options, StringComparer.Ordinal),
                (current, total, message) =>
                    ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
    }
}
