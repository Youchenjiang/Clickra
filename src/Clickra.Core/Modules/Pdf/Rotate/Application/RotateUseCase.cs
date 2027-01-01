using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Turn.Processing;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.Rotate.Processing;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Pdf.Rotate.Application;

/// <summary>
/// Application workflow that turns PDF files and pictures. Both can be selected together, so one command owns the
/// whole selection: pages are turned here and pictures go to the module for pictures.
/// </summary>
public sealed class RotateUseCase : PerFileConversionUseCaseBase
{
    public const string RightCommand = "rotate-right";
    public const string LeftCommand = "rotate-left";
    public const string HalfCommand = "rotate-180";

    private const string PdfExtension = ".pdf";

    private readonly ImageTurn _turn;
    private readonly IConversionSettings _settings;

    public RotateUseCase(string command, IConversionSettings? settings = null)
    {
        (Command, _turn) = command switch
        {
            RightCommand => (RightCommand, ImageTurn.Right),
            LeftCommand => (LeftCommand, ImageTurn.Left),
            HalfCommand => (HalfCommand, ImageTurn.HalfTurn),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown rotate command.")
        };
        _settings = settings ?? SavedConversionSettings.Instance;
    }

    public override string Command { get; }
    protected override string UseCaseName => $"RotateUseCase for '{Command}'";
    protected override string InputRequirementError => "At least one PDF or image file is required.";
    protected override string OutputCountError => "Rotating requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported input '{path}': only PDF and image files can be rotated.";

    public override IReadOnlySet<ConversionCapability> Capabilities =>
        new HashSet<ConversionCapability> { ConversionCapability.Password };

    protected override string GetOutputFileName(string input) =>
        AddNameSuffix(input, "_rotated") + (IsPdf(input) ? PdfExtension : ImageFormats.GetSavableExtension(Path.GetExtension(input)));

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        var options = new Dictionary<string, object>(request.Options ?? new Dictionary<string, object>(), StringComparer.Ordinal);
        if (options.GetValueOrDefault(ExecutionLocalizationOptions.LanguageKey) is null)
            options[ExecutionLocalizationOptions.LanguageKey] = _settings.Language;
        return options;
    }

    protected override async Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken)
    {
        string input = plan.Inputs[index];
        if (!IsPdf(input))
        {
            await RunAsync(new ImageTurnProcessor(_turn), input).ConfigureAwait(false);
            return;
        }

        using var unlock = await PdfUnlockStep.UnlockAsync(index, input, interaction, PasswordCache, cancellationToken).ConfigureAwait(false);
        if (unlock.IsSkipped)
            throw new ConversionFileSkippedException(ConversionSkipReason.NeedsPassword);
        await RunAsync(new PdfRotateProcessor(_turn), unlock.EffectivePath).ConfigureAwait(false);

        Task RunAsync(IFileProcessor processor, string path) => Task.Run(
            () => processor.Process(
                [path],
                plan.Outputs[index],
                new Dictionary<string, object>(plan.NormalizedOptions, StringComparer.Ordinal),
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
    }

    private static bool IsPdf(string path) => Path.GetExtension(path).Equals(PdfExtension, StringComparison.OrdinalIgnoreCase);
}
