using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Img.Shared.Application;

/// <summary>Shared workflow for commands that save an edited copy of each picture in its own format.</summary>
public abstract class ImageEditUseCaseBase(IConversionSettings? settings) : PerFileConversionUseCaseBase
{
    private readonly IConversionSettings _settings = settings ?? SavedConversionSettings.Instance;

    protected abstract string NameSuffix { get; }

    protected override string UseCaseName => GetType().Name;
    protected override string InputRequirementError => "At least one image file is required.";
    protected override string OutputCountError => "Editing images requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported image input '{path}'.";
    protected override string GetOutputFileName(string input) =>
        AddNameSuffix(input, NameSuffix) + ImageFormats.GetSavableExtension(Path.GetExtension(input));

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        var options = new Dictionary<string, object>(request.Options ?? new Dictionary<string, object>(), StringComparer.Ordinal);
        if (options.GetValueOrDefault(ExecutionLocalizationOptions.LanguageKey) is null)
            options[ExecutionLocalizationOptions.LanguageKey] = _settings.Language;
        return options;
    }

    protected abstract IFileProcessor CreateProcessor(int index, ConversionPlan plan);

    protected override Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken) =>
        Task.Run(
            () => CreateProcessor(index, plan).Process(
                [plan.Inputs[index]],
                plan.Outputs[index],
                new Dictionary<string, object>(plan.NormalizedOptions, StringComparer.Ordinal),
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
}
