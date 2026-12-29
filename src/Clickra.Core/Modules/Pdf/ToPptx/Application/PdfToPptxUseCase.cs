using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.ToPptx.Processing;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.ToPptx.Application;

/// <summary>Application workflow for turning PDF files into presentations with editable objects.</summary>
public sealed class PdfToPptxUseCase : PerFileConversionUseCaseBase
{
    public const string CommandName = "pdf2pptx";

    public override string Command => CommandName;
    protected override string UseCaseName => nameof(PdfToPptxUseCase);
    protected override string InputRequirementError => "At least one PDF file is required.";
    protected override string OutputCountError => "PDF to presentation conversion requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported PDF input '{path}'.";
    protected override string GetOutputFileName(string input) => Path.GetFileNameWithoutExtension(input) + PdfToPptxProcessor.Extension;

    public override IReadOnlySet<ConversionCapability> Capabilities =>
        new HashSet<ConversionCapability> { ConversionCapability.Password };

    protected override IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request)
    {
        var normalized = new Dictionary<string, object>(request.Options ?? new Dictionary<string, object>(), StringComparer.Ordinal);
        string? pages = normalized.GetValueOrDefault(PdfToPptxOptions.PagesOptionKey) as string;
        normalized[PdfToPptxOptions.PagesOptionKey] = string.IsNullOrWhiteSpace(pages) ? PdfToPptxOptions.AllPages : pages.Trim();
        return normalized;
    }

    protected override async Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken)
    {
        if (plan.NormalizedOptions.GetValueOrDefault(PdfToPptxOptions.PasswordOptionKey) is string { Length: > 0 } password)
            PasswordCache.Add(password);

        string input = plan.Inputs[index];
        using var unlock = await PdfUnlockStep.UnlockAsync(index, input, interaction, PasswordCache, cancellationToken).ConfigureAwait(false);
        if (unlock.IsSkipped)
            throw new ConversionFileSkippedException(ConversionSkipReason.NeedsPassword);

        var options = new Dictionary<string, object>(plan.NormalizedOptions, StringComparer.Ordinal)
        {
            [ProcessorExecutionOptions.SourcePathKey] = input
        };
        await Task.Run(
            () => new PdfToPptxProcessor().Process(
                [unlock.EffectivePath],
                plan.Outputs[index],
                options,
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }
}
