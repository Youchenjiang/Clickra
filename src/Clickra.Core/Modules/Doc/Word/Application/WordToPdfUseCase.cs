using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.Word.Application;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;
using Clickra.Core.Modules.Doc.Word.Processing;

/// <summary>Authoritative application workflow for converting Word documents to PDF.</summary>
public sealed class WordToPdfUseCase : OfficeToPdfUseCaseBase
{
    public const string CommandName = "word2pdf";

    public WordToPdfUseCase(IConversionSettings? settings = null, IOfficeEngineSource? engines = null)
        : base(settings, engines)
    {
    }

    public override string Command => CommandName;

    protected override string UseCaseName => nameof(WordToPdfUseCase);

    protected override string InputRequirementError => "At least one Word document is required.";

    protected override string UnsupportedInputError(string path) =>
        $"Unsupported Word input '{path}'.";

    protected override string OutputCountError =>
        "Word to PDF conversion requires one output per input.";

    protected override Task ExecuteBatchAsync(
        ConversionPlan plan,
        IProgress<ConversionProgress>? progress,
        CancellationToken cancellationToken) =>
        Task.Run(
            () => new WordToPdfProcessor().Process(
                plan.Inputs.ToList(),
                null,
                BuildExecutionOptions(plan),
                (current, total, message) => ReportProgress(progress, current, total, message),
                cancellationToken),
            cancellationToken);

    private static Dictionary<string, object> BuildExecutionOptions(ConversionPlan plan)
    {
        var options = new Dictionary<string, object>(plan.NormalizedOptions, StringComparer.Ordinal)
        {
            [ProcessorExecutionOptions.OutputPathsKey] = plan.Outputs.ToArray()
        };
        return options;
    }
}
