using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Doc.Shared.Processing;
using Clickra.Core.Modules.Doc.MarkdownPdf.Processing;

namespace Clickra.Core.Modules.Doc.MarkdownPdf.Application;

/// <summary>Authoritative application workflow for converting Markdown documents to PDF.</summary>
public sealed class MarkdownToPdfUseCase : MarkdownConversionUseCaseBase
{
    public const string CommandName = "md2pdf";

    public MarkdownToPdfUseCase(IConversionSettings? settings = null)
        : base(settings)
    {
    }

    public override string Command => CommandName;

    protected override string UseCaseName => nameof(MarkdownToPdfUseCase);

    protected override string OutputCountError =>
        "Markdown to PDF conversion requires one output per input.";

    protected override string GetOutputFileName(string input) =>
        Path.GetFileNameWithoutExtension(input) + ".pdf";

    protected override Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken)
    {
        var options = (Dictionary<string, object>)executionState!;
        var processor = new MarkdownToPdfProcessor();
        return Task.Run(
            () => processor.Process(
                new List<string> { plan.Inputs[index] },
                plan.Outputs[index],
                options,
                (current, _, message) => ReportFileProgress(plan, index, progress, current, message),
                cancellationToken),
            cancellationToken);
    }
}
