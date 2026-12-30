using Clickra.Core.Application;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.WordMarkdown.Processing;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.WordMarkdown.Application;

/// <summary>Application workflow that converts Word documents to Markdown.</summary>
public sealed class WordToMarkdownUseCase : PerFileConversionUseCaseBase
{
    public const string CommandName = "word2md";

    private readonly IConversionSettings _settings;

    public WordToMarkdownUseCase(IConversionSettings? settings = null) => _settings = settings ?? SavedConversionSettings.Instance;

    public override string Command => CommandName;
    protected override string UseCaseName => nameof(WordToMarkdownUseCase);
    protected override string InputRequirementError => "At least one Word document is required.";
    protected override string OutputCountError => "Word to Markdown conversion requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported Word input '{path}'.";

    protected override string GetOutputFileName(string input) =>
        Path.GetFileNameWithoutExtension(input) + WordToMarkdownProcessor.OutputExtension;

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        // Only the older format needs Word or LibreOffice, so their settings count here too.
        Dictionary<string, object> options = OfficeConversionOptions.WithSavedSettings(request.Options, _settings);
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
            () => new WordToMarkdownProcessor().Process(
                [plan.Inputs[index]],
                plan.Outputs[index],
                new Dictionary<string, object>(plan.NormalizedOptions, StringComparer.Ordinal),
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
}
