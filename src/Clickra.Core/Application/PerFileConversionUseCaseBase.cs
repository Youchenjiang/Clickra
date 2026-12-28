using Clickra.Core.Modules.Sys.Settings.Application;
namespace Clickra.Core.Application;

/// <summary>Shared application lifecycle for one-input/one-output file conversions.</summary>
public abstract class PerFileConversionUseCaseBase : ConversionUseCaseBase
{
    protected abstract string OutputCountError { get; }

    protected abstract string GetOutputFileName(string input);

    protected virtual IReadOnlySet<ConversionCapability> GetCapabilities(ConversionRequest request) =>
        new HashSet<ConversionCapability>();

    protected virtual IReadOnlyDictionary<string, object> NormalizeOptions(ConversionRequest request) =>
        request.Options is null
            ? new Dictionary<string, object>(StringComparer.Ordinal)
            : new Dictionary<string, object>(request.Options, StringComparer.Ordinal);

    protected virtual object? CreateExecutionState(ConversionPlan plan) => null;

    protected virtual int GetInitialCompletedFiles(ConversionPlan plan) =>
        Math.Clamp(plan.ResumeStartIndex, 0, plan.Inputs.Count);

    /// <summary>A missing input or folder is reported as such, so callers can say which file is gone.</summary>
    protected virtual ConversionFailureKind ClassifyFailure(Exception exception) =>
        ConversionFailureClassifier.Classify(exception);

    protected virtual string NormalizeOutputOverride(string outputOverride) =>
        Path.GetFullPath(outputOverride);

    protected virtual void ValidateOutputs(
        IReadOnlyList<string> inputs,
        IReadOnlyList<string> outputs)
    {
    }

    protected virtual void ValidateOutputs(
        IReadOnlyList<string> inputs,
        IReadOnlyList<string> outputs,
        ConversionRequest request) =>
        ValidateOutputs(inputs, outputs);

    protected abstract Task ExecuteFileAsync(
        int index,
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        object? executionState,
        CancellationToken cancellationToken);

    public override ConversionPlan Plan(ConversionRequest request)
    {
        ConversionValidationResult validation = Validate(request);
        if (!validation.IsValid)
            throw new InvalidOperationException(validation.Error);

        var inputs = request.InputFiles.ToList();
        string? outputOverride = string.IsNullOrWhiteSpace(request.OutputOverride)
            ? null
            : NormalizeOutputOverride(request.OutputOverride);
        List<string> requestedOutputs = inputs
            .Select(input => Path.Combine(
                outputOverride ?? StoragePathController.GetOutputDirectory(input),
                GetOutputFileName(input)))
            .ToList();
        List<string> outputs = ResolveUniqueOutputs(inputs, requestedOutputs);
        ValidateOutputs(inputs, outputs, request);

        return new ConversionPlan(
            Command,
            inputs,
            outputs,
            GetCapabilities(request),
            NormalizeOptions(request),
            ExistingTaskId: request.ExistingTaskId,
            BestEffortTaskPersistence: request.BestEffortTaskPersistence,
            TrackTaskLifecycle: request.TrackTaskLifecycle,
            TaskLifecycleRepository: request.TaskLifecycleRepository)
        {
            RequestedOutputs = requestedOutputs
        };
    }

    private readonly AsyncLocal<ConversionPasswordCache?> _executionPasswordCache = new();

    protected ConversionPasswordCache PasswordCache =>
        _executionPasswordCache.Value ?? throw new InvalidOperationException("PasswordCache is only available during ExecuteAsync.");

    public override async Task<ConversionResult> ExecuteAsync(
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        IConversionExecutionObserver? observer = null,
        CancellationToken cancellationToken = default)
    {
        ConversionPasswordCache? previousCache = _executionPasswordCache.Value;
        _executionPasswordCache.Value = new ConversionPasswordCache();
        try
        {
            return await ExecuteWithPerExecutionCacheAsync(plan, interaction, progress, observer, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _executionPasswordCache.Value = previousCache;
        }
    }

    private async Task<ConversionResult> ExecuteWithPerExecutionCacheAsync(
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        IConversionExecutionObserver? observer,
        CancellationToken cancellationToken)
    {
        object? executionState = CreateExecutionState(plan);
        var (stopwatch, lifecycle) = StartExecution(
            plan,
            interaction,
            plan.Inputs.Count == plan.Outputs.Count,
            OutputCountError,
            observer);

        int completedFiles = GetInitialCompletedFiles(plan);
        var skippedFiles = new List<SkippedFileInfo>();
        var successfulOutputs = new List<string>();

        return await ConversionLifecycleResultRunner.RunAsync(
            new ConversionLifecycleRunContext(
                plan, stopwatch, lifecycle, string.Join(";", plan.Outputs), true, ClassifyFailure),
            async currentLifecycle =>
            {
                string[] outputs = plan.Outputs.ToArray();
                ConversionPlan running = plan with { Outputs = outputs };
                for (int i = completedFiles; i < plan.Inputs.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Diagnostics.ClickraLog.SetTaskFile(i, plan.Inputs.Count, plan.Inputs[i]);
                    currentLifecycle?.RecordFileStarting(i);
                    observer?.OnFileStarting(i);
                    try
                    {
                        outputs[i] = ReserveOutput(plan, i);
                        await ExecuteFileAsync(
                            i,
                            running,
                            interaction,
                            progress,
                            executionState,
                            cancellationToken);
                        successfulOutputs.AddRange(CompleteOutput(plan.Inputs[i], outputs[i]));
                        if (i < plan.Inputs.Count - 1) currentLifecycle?.RecordFileFinished();
                    }
                    catch (ConversionFileSkippedException ex)
                    {
                        Diagnostics.ClickraLog.Info(plan.Command, $"skipped reason={ex.Reason}");
                        skippedFiles.Add(new SkippedFileInfo(plan.Inputs[i], ex.Reason));
                    }
                    completedFiles = i + 1;
                }

                ThrowIfAllFilesSkipped(skippedFiles, plan.Inputs.Count, plan.NormalizedOptions);
            },
            () => completedFiles,
            () => skippedFiles,
            () => successfulOutputs.Count > 0 || skippedFiles.Count == 0 ? successfulOutputs : plan.Outputs,
            () => FormatSkippedHistoryReason(skippedFiles, plan.NormalizedOptions),
            passwordCache: _executionPasswordCache.Value);
    }

    private static void ThrowIfAllFilesSkipped(
        List<SkippedFileInfo> skippedFiles,
        int totalInputs,
        IReadOnlyDictionary<string, object>? options)
    {
        if (skippedFiles.Count != totalInputs) return;
        string lang = ReadLanguage(options);
        string errorKey = skippedFiles.All(s => s.Reason == ConversionSkipReason.NotEncrypted)
            ? "pdf_not_encrypted"
            : "core_pdf_all_files_need_password";
        throw new InvalidOperationException(Localization.T(errorKey, lang));
    }

    private static string ReadLanguage(IReadOnlyDictionary<string, object>? options) =>
        options is not null && options.TryGetValue(ConversionRequest.LanguageOptionKey, out object? value)
            ? Convert.ToString(value) ?? ""
            : "";

    private static string? FormatSkippedHistoryReason(List<SkippedFileInfo> skippedFiles, IReadOnlyDictionary<string, object>? options)
    {
        if (skippedFiles.Count == 0) return null;
        string lang = ReadLanguage(options);
        int needsPasswordCount = skippedFiles.Count(s => s.Reason == ConversionSkipReason.NeedsPassword);
        if (needsPasswordCount > 0)
        {
            return Localization.Format("core_history_reason_skipped_needs_password", lang, ("count", needsPasswordCount));
        }
        return Localization.T("pdf_not_encrypted", lang);
    }

    protected static void ReportFileProgress(
        ConversionPlan plan,
        int index,
        IProgress<ConversionProgress>? progress,
        int current,
        string message) =>
        progress?.Report(new ConversionProgress(
            (index * 100) + current,
            plan.Inputs.Count * 100,
            message));
}
