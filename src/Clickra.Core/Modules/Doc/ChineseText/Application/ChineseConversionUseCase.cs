using Clickra.Core.Application;
using Clickra.Core.Modules.Doc.ChineseText.Processing;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.ChineseText.Application;

/// <summary>Application workflow that converts documents and text files to Traditional or Simplified Chinese.</summary>
public sealed class ChineseConversionUseCase : PerFileConversionUseCaseBase
{
    public const string TraditionalCommand = "to-traditional";
    public const string SimplifiedCommand = "to-simplified";

    private readonly ChineseScript _target;
    private readonly IConversionSettings _settings;

    public ChineseConversionUseCase(string command, IConversionSettings? settings = null)
    {
        (Command, _target) = command switch
        {
            TraditionalCommand => (TraditionalCommand, ChineseScript.Traditional),
            SimplifiedCommand => (SimplifiedCommand, ChineseScript.Simplified),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown Chinese conversion command.")
        };
        _settings = settings ?? SavedConversionSettings.Instance;
    }

    public override string Command { get; }
    protected override string UseCaseName => $"ChineseConversionUseCase for '{Command}'";
    protected override string InputRequirementError => "At least one document or text file is required.";
    protected override string OutputCountError => "Chinese conversion requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported text input '{path}'.";
    protected override string GetOutputFileName(string input) => ChineseConversionProcessor.GetOutputFileName(input, _target);

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        Dictionary<string, object> options = OfficeConversionOptions.WithSavedSettings(request.Options, _settings);
        options[ChineseConversionOptions.WordingKey] = ChineseConversionOptions.ReadWording(request.Options);
        if (options.GetValueOrDefault(ExecutionLocalizationOptions.LanguageKey) is null)
            options[ExecutionLocalizationOptions.LanguageKey] = _settings.Language;
        return options;
    }

    protected override Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken) =>
        Task.Run(
            () => new ChineseConversionProcessor(_target).Process(
                [plan.Inputs[index]],
                plan.Outputs[index],
                new Dictionary<string, object>(plan.NormalizedOptions, StringComparer.Ordinal),
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
}
