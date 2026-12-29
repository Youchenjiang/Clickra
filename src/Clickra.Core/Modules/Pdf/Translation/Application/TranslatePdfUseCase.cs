using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.Translation.Processing;
using Clickra.Core.Modules.Pdf.Translation.Translation;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.Translation.Application;

/// <summary>Authoritative application workflow for translating PDF files.</summary>
public sealed class TranslatePdfUseCase : PerFileConversionUseCaseBase
{
    public const string CommandName = "translate-pdf";
    public const string TargetLanguageOptionKey = "targetLang";
    public const string EngineOptionKey = "engine";
    public const string AiEndpointOptionKey = "aiEndpoint";
    public const string AiApiKeyOptionKey = "aiApiKey";
    public const string AiModelOptionKey = "aiModel";

    private readonly IConversionSettings _settings;

    public TranslatePdfUseCase(IConversionSettings? settings = null) => _settings = settings ?? SavedConversionSettings.Instance;

    public override string Command => CommandName;

    public override IReadOnlySet<ConversionCapability> Capabilities { get; } =
        new HashSet<ConversionCapability> { ConversionCapability.Translation, ConversionCapability.Password };

    protected override string UseCaseName => nameof(TranslatePdfUseCase);

    protected override string InputRequirementError => "At least one PDF file is required.";

    protected override string UnsupportedInputError(string path) =>
        $"Unsupported translation input '{path}'.";

    protected override string OutputCountError =>
        "PDF translation requires one output per input.";

    protected override string GetOutputFileName(string input) =>
        Path.GetFileNameWithoutExtension(input) + "_translated.pdf";

    protected override ConversionValidationResult ValidateOptions(ConversionRequest request)
    {
        if (request.Options is not null
            && request.Options.TryGetValue(TargetLanguageOptionKey, out object? targetLanguage)
            && (targetLanguage is not string text || string.IsNullOrWhiteSpace(text)))
        {
            return ConversionValidationResult.Failure(
                "Translation target language must be a non-empty string.");
        }

        return ConversionValidationResult.Success();
    }

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        var options = request.Options is null
            ? new Dictionary<string, object>(StringComparer.Ordinal)
            : new Dictionary<string, object>(request.Options, StringComparer.Ordinal);
        if (!options.ContainsKey(TargetLanguageOptionKey))
        {
            options[TargetLanguageOptionKey] =
                _settings.TranslationTargetLanguage;
        }
        if (!options.ContainsKey(EngineOptionKey))
        {
            options[EngineOptionKey] = _settings.TranslateEngine;
        }
        if (!options.ContainsKey(AiEndpointOptionKey))
        {
            options[AiEndpointOptionKey] = _settings.TranslateAiEndpoint;
        }
        if (!options.ContainsKey(AiApiKeyOptionKey))
        {
            options[AiApiKeyOptionKey] = _settings.TranslateAiApiKey;
        }
        if (!options.ContainsKey(AiModelOptionKey))
        {
            options[AiModelOptionKey] = _settings.TranslateAiModel;
        }
        if (!options.ContainsKey(ExecutionLocalizationOptions.LanguageKey))
        {
            options[ExecutionLocalizationOptions.LanguageKey] =
                _settings.Language;
        }
        if (!options.ContainsKey(ProcessorExecutionOptions.DataDirectoryKey))
        {
            options[ProcessorExecutionOptions.DataDirectoryKey] = StoragePathController.GetDataDirectory();
        }
        return options;
    }

    protected override object CreateExecutionState(ConversionPlan plan)
    {
        if (!plan.NormalizedOptions.TryGetValue(TargetLanguageOptionKey, out object? value)
            || value is not string targetLanguage
            || string.IsNullOrWhiteSpace(targetLanguage))
        {
            throw new InvalidOperationException("PDF translation requires a target language.");
        }
        string uiLanguage = plan.NormalizedOptions.TryGetValue(ExecutionLocalizationOptions.LanguageKey, out object? languageValue)
            ? languageValue?.ToString() ?? ClickraSettings.DefaultEmpty
            : ClickraSettings.DefaultEmpty;
        return new TranslationExecutionState(targetLanguage, uiLanguage, ReadEngineChoice(plan.NormalizedOptions));
    }

    /// <summary>The service this run was planned with, which can differ from the saved one.</summary>
    private static TranslationEngineChoice ReadEngineChoice(IReadOnlyDictionary<string, object> options)
    {
        string? Read(string key) => options.TryGetValue(key, out object? value) ? value?.ToString() : null;
        return new TranslationEngineChoice(
            Read(EngineOptionKey) ?? string.Empty,
            Read(AiEndpointOptionKey),
            Read(AiApiKeyOptionKey),
            Read(AiModelOptionKey));
    }

    protected override async Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken)
    {
        var state = (TranslationExecutionState)executionState!;

        using var unlock = await PdfUnlockStep.UnlockAsync(
            index,
            plan.Inputs[index],
            interaction,
            PasswordCache,
            cancellationToken).ConfigureAwait(false);

        if (unlock.IsSkipped)
        {
            throw new ConversionFileSkippedException(ConversionSkipReason.NeedsPassword);
        }

        var processor = new PdfTranslateProcessor();
        var options = new Dictionary<string, object>
        {
            ["targetLang"] = state.TargetLanguage,
            [ExecutionLocalizationOptions.LanguageKey] = state.UiLanguage,
            [PdfTranslateProcessor.EngineChoiceKey] = state.Engine
        };
        await Task.Run(
            () => processor.Process(
                new List<string> { unlock.EffectivePath },
                plan.Outputs[index],
                options,
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
    }

    private readonly record struct TranslationExecutionState(
        string TargetLanguage, string UiLanguage, TranslationEngineChoice Engine);

    protected override ConversionFailureKind ClassifyFailure(Exception exception) =>
        ConversionFailureClassifier.Classify(exception);
}
