using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.ToMarkdown.Processing;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Application;

/// <summary>Application workflow for turning papers and other PDF files into Markdown.</summary>
public sealed class PdfToMarkdownUseCase : PerFileConversionUseCaseBase
{
    public const string CommandName = "pdf2md";
    public const string PasswordOptionKey = "password";

    public override string Command => CommandName;
    protected override string UseCaseName => nameof(PdfToMarkdownUseCase);
    protected override string InputRequirementError => "At least one PDF file is required.";
    protected override string OutputCountError => "PDF to Markdown conversion requires one output per input.";
    protected override string UnsupportedInputError(string path) => $"Unsupported PDF input '{path}'.";

    protected override string GetOutputFileName(string input) =>
        Path.GetFileNameWithoutExtension(input) + PdfToMarkdownProcessor.Extension;

    public override IReadOnlySet<ConversionCapability> Capabilities =>
        new HashSet<ConversionCapability> { ConversionCapability.Password };

    protected override async Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken)
    {
        if (plan.NormalizedOptions.GetValueOrDefault(PasswordOptionKey) is string { Length: > 0 } password)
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
            () => new PdfToMarkdownProcessor().Process(
                [unlock.EffectivePath],
                plan.Outputs[index],
                options,
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }
}
