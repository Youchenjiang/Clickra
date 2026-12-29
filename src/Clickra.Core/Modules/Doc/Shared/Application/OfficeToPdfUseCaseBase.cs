using Clickra.Core.Application;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.Shared.Application;

/// <summary>Shared application lifecycle for legacy Office batch-to-PDF conversions.</summary>
public abstract class OfficeToPdfUseCaseBase : ConversionUseCaseBase
{
    private readonly IConversionSettings _settings;
    private readonly IOfficeEngineSource? _engines;

    protected OfficeToPdfUseCaseBase(IConversionSettings? settings, IOfficeEngineSource? engines)
    {
        _settings = settings ?? SavedConversionSettings.Instance;
        _engines = engines;
    }

    protected abstract string OutputCountError { get; }

    protected abstract Task ExecuteBatchAsync(
        ConversionPlan plan,
        IProgress<ConversionProgress>? progress,
        CancellationToken cancellationToken);

    public override ConversionPlan Plan(ConversionRequest request)
    {
        ConversionValidationResult validation = Validate(request);
        if (!validation.IsValid)
            throw new InvalidOperationException(validation.Error);

        var inputs = request.InputFiles.ToList();
        List<string> requestedOutputs = inputs
            .Select(input => Path.Combine(
                StoragePathController.GetOutputDirectory(input),
                Path.GetFileNameWithoutExtension(input) + ".pdf"))
            .ToList();
        List<string> outputs = ResolveUniqueOutputs(inputs, requestedOutputs);

        return new ConversionPlan(
            Command,
            inputs,
            outputs,
            new HashSet<ConversionCapability>(),
            SnapshotSavedOptions(request.Options),
            ExistingTaskId: request.ExistingTaskId,
            BestEffortTaskPersistence: request.BestEffortTaskPersistence,
            TrackTaskLifecycle: request.TrackTaskLifecycle,
            TaskLifecycleRepository: request.TaskLifecycleRepository)
        {
            RequestedOutputs = requestedOutputs
        };
    }

    private IReadOnlyDictionary<string, object> SnapshotSavedOptions(IReadOnlyDictionary<string, object>? requestOptions)
    {
        var options = requestOptions is null
            ? new Dictionary<string, object>(StringComparer.Ordinal)
            : new Dictionary<string, object>(requestOptions, StringComparer.Ordinal);

        if (!options.ContainsKey(OfficeConversionOptions.EngineKey))
            options[OfficeConversionOptions.EngineKey] = _settings.OfficeEngineValue;
        if (!options.ContainsKey(OfficeConversionOptions.LanguageKey) || options[OfficeConversionOptions.LanguageKey] is null)
            options[OfficeConversionOptions.LanguageKey] = _settings.Language;
        // Security: only allow the trusted application-configured LibreOffice path; do not accept caller path overrides.
        options[OfficeConversionOptions.LibreOfficePathKey] = _settings.LibreOfficePath;
        if (!options.ContainsKey(OfficeConversionOptions.LibreOfficeRemovalPendingRestartKey))
        {
            options[OfficeConversionOptions.LibreOfficeRemovalPendingRestartKey] =
                _settings.LibreOfficeRemovalPendingRestart;
        }

        return options;
    }

    public override async Task<ConversionResult> ExecuteAsync(
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        IConversionExecutionObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        var (stopwatch, lifecycle) = StartExecution(
            plan,
            interaction,
            plan.Inputs.Count == plan.Outputs.Count,
            OutputCountError,
            observer);

        int completedFiles = 0;
        IReadOnlyList<string> outputs = plan.Outputs;
        return await ConversionLifecycleResultRunner.RunAsync(
            new ConversionLifecycleRunContext(
                plan, stopwatch, lifecycle, string.Join(";", plan.Outputs), false),
            async _ =>
            {
                string? readinessError = GetReadinessError(plan);
                if (readinessError is not null)
                    throw new InvalidOperationException(readinessError);

                outputs = Enumerable.Range(0, plan.Inputs.Count).Select(index => ReserveOutput(plan, index)).ToArray();
                try
                {
                    await ExecuteBatchAsync(plan with { Outputs = outputs }, progress, cancellationToken);
                }
                finally
                {
                    // The engine converts the whole batch, so after a failure the files on disk show what was done.
                    for (int i = 0; i < outputs.Count; i++)
                    {
                        if (System.IO.File.Exists(outputs[i])) CompleteOutput(plan.Inputs[i], outputs[i]);
                    }
                }
                completedFiles = plan.Inputs.Count;
            },
            () => completedFiles,
            effectiveOutputs: () => outputs);
    }

    protected static void ReportProgress(
        IProgress<ConversionProgress>? progress,
        int current,
        int total,
        string message)
    {
        string? waitingEngine = OfficeEngineLock.CurrentWaitingEngine;
        progress?.Report(new ConversionProgress(
            current,
            total,
            message,
            IsWaitingForEngine: waitingEngine is not null,
            WaitingEngineName: waitingEngine));
    }

    private string? GetReadinessError(ConversionPlan plan)
    {
        OfficeConversionSettings settings = OfficeConversionOptions.Read(plan.NormalizedOptions);
        if (OfficeEngineDetector.IsCommandReady(
                Command,
                settings.Engine,
                settings.LibreOfficeRemovalPendingRestart,
                settings.LibreOfficePath,
                _engines))
        {
            return null;
        }

        string errorKey = OfficeEngineDetector.GetUnavailableErrorKey(settings.Engine);
        return Localization.T(errorKey, settings.Language);
    }
}
