using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Compression.Processing;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.Compression.Application;

/// <summary>Authoritative application workflow for compressing PDF files.</summary>
public sealed class CompressPdfUseCase : PerFileConversionUseCaseBase
{
    public const string CommandName = "compress-pdf";
    public const string LevelOptionKey = "level";

    private readonly IConversionSettings _settings;

    public CompressPdfUseCase(IConversionSettings? settings = null) => _settings = settings ?? SavedConversionSettings.Instance;

    public override string Command => CommandName;
    public override IReadOnlySet<ConversionCapability> Capabilities =>
        new HashSet<ConversionCapability> { ConversionCapability.Compression, ConversionCapability.Password };
    protected override string UseCaseName => nameof(CompressPdfUseCase);
    protected override string InputRequirementError => "At least one PDF file is required.";
    protected override string OutputCountError => "PDF compression requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported compression input '{path}'.";
    protected override string GetOutputFileName(string input) =>
        Path.GetFileNameWithoutExtension(input) + "_compressed.pdf";

    protected override ConversionValidationResult ValidateOptions(ConversionRequest request)
    {
        if (request.Options is not null &&
            request.Options.TryGetValue(LevelOptionKey, out object? levelValue) &&
            !PdfCompressionOptions.TryParseLevel(levelValue?.ToString(), out _))
        {
            return ConversionValidationResult.Failure($"Unsupported PDF compression level: {levelValue}");
        }

        return ConversionValidationResult.Success();
    }

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        var options = request.Options is null
            ? new Dictionary<string, object>(StringComparer.Ordinal)
            : new Dictionary<string, object>(request.Options, StringComparer.Ordinal);

        bool callerSuppliedLevel = options.TryGetValue(LevelOptionKey, out object? rawLevel) &&
            rawLevel is string levelStr &&
            !string.IsNullOrWhiteSpace(levelStr) &&
            PdfCompressionOptions.TryParseLevel(levelStr, out _);

        if (!callerSuppliedLevel)
        {
            int sliderLevel = ClickraSettings.NormalizePdfCompressLevel(
                _settings.PdfCompressionImageLevel);
            PdfCompressionLevel level = PdfCompressionOptions.FromSliderLevel(sliderLevel);
            options[LevelOptionKey] = PdfCompressionOptions.ToOptionName(level);
        }

        return options;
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

        var processor = new PdfCompressionProcessor();
        await Task.Run(
            () => processor.Process(
                new List<string> { unlock.EffectivePath },
                plan.Outputs[index],
                new Dictionary<string, object>(options, StringComparer.Ordinal),
                (current, total, message) =>
                    ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
    }
}
