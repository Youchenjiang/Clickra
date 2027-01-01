using System.Diagnostics;
using Clickra.Core.Processors;

namespace Clickra.Core.Application;

/// <summary>Common validation and task-start behavior for application conversion use cases.</summary>
public abstract class ConversionUseCaseBase : IConversionUseCase
{
    public abstract string Command { get; }
    public virtual IReadOnlySet<ConversionCapability> Capabilities => new HashSet<ConversionCapability>();
    public virtual bool GeneratesHistoryTask => true;
    public virtual bool AcceptsAllFileExtensions => false;
    public virtual RequiredInputType InputRequirement
    {
        get
        {
            if (Capabilities.Contains(ConversionCapability.SplitPages))
                return RequiredInputType.PageRange;
            if (Capabilities.Contains(ConversionCapability.MarkdownOptions) ||
                Capabilities.Contains(ConversionCapability.PrintOptions) ||
                Capabilities.Contains(ConversionCapability.BatchRename))
            {
                return RequiredInputType.CustomOptions;
            }
            return RequiredInputType.None;
        }
    }

    protected abstract string UseCaseName { get; }

    protected abstract string InputRequirementError { get; }

    protected abstract string UnsupportedInputError(string path);

    protected virtual ConversionValidationResult ValidateOptions(ConversionRequest request) =>
        ConversionValidationResult.Success();

    protected virtual ConversionValidationResult ValidateInputs(ConversionRequest request) =>
        ConversionValidationResult.Success();

    public virtual ConversionValidationResult Validate(ConversionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.Command.Equals(Command, StringComparison.OrdinalIgnoreCase))
            return ConversionValidationResult.Failure($"{UseCaseName} cannot handle '{request.Command}'.");
        if (request.InputFiles.Count < ConvertCommandRegistry.GetMinFiles(Command))
            return ConversionValidationResult.Failure(InputRequirementError);

        if (!AcceptsAllFileExtensions)
        {
            string[] allowed = ConvertCommandRegistry.GetAllowedExtensions(Command);
            string? invalid = request.InputFiles.FirstOrDefault(path =>
                !allowed.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));
            if (invalid is not null)
                return ConversionValidationResult.Failure(UnsupportedInputError(invalid));
        }

        var inputValidation = ValidateInputs(request);
        if (!inputValidation.IsValid)
            return inputValidation;

        return ValidateOptions(request);
    }

    /// <summary>
    /// Numbers planned outputs that match a selected input, an earlier output in the batch, or an existing file,
    /// e.g. "a (2).pdf", so planning never points at a file the user already has.
    /// </summary>
    protected static List<string> ResolveUniqueOutputs(
        IReadOnlyList<string> inputs,
        IReadOnlyList<string> plannedOutputs) =>
        Modules.Img.Shared.Application.ImageOutputSafety.ResolveUniqueOutputs(inputs, plannedOutputs);

    /// <summary>
    /// The input's name with a suffix such as "_rotated" and no extension. Working on the result again keeps one
    /// suffix instead of piling them up.
    /// </summary>
    protected static string AddNameSuffix(string input, string suffix)
    {
        string name = Path.GetFileNameWithoutExtension(input);
        int at = name.LastIndexOf(suffix, StringComparison.OrdinalIgnoreCase);
        return at > 0 && IsNumber(name.AsSpan(at + suffix.Length)) ? name[..at] + suffix : name + suffix;

        // Nothing, or the number in "photo_rotated (2)".
        static bool IsNumber(ReadOnlySpan<char> rest) =>
            rest.IsEmpty || (rest.StartsWith(" (") && rest.EndsWith(")") && int.TryParse(rest[2..^1], out _));
    }

    /// <summary>Reserves the output of one input for the running job and returns its final path.</summary>
    protected static string ReserveOutput(ConversionPlan plan, int index) =>
        Modules.Img.Shared.Application.OutputNameScope.Current?.ClaimPlanned(plan, index) ?? plan.Outputs[index];

    /// <summary>Records the files one input really produced, and notes any that had to be renamed.</summary>
    protected static IReadOnlyList<string> CompleteOutput(string input, string output) =>
        Modules.Img.Shared.Application.OutputNameScope.Current?.CompleteFile(input, output) ?? new[] { output };

    protected (Stopwatch Stopwatch, ConversionTaskLifecycle? Lifecycle) StartExecution(
        ConversionPlan plan,
        IConversionInteraction interaction,
        bool outputShapeIsValid,
        string outputCountError,
        IConversionExecutionObserver? observer)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(interaction);
        if (!plan.Command.Equals(Command, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"{UseCaseName} cannot execute '{plan.Command}'.");
        if (!outputShapeIsValid)
            throw new InvalidOperationException(outputCountError);

        var stopwatch = Stopwatch.StartNew();
        ConversionTaskLifecycle? lifecycle = plan.TrackTaskLifecycle
            ? ConversionTaskLifecycle.Start(
                Command,
                plan.Inputs,
                plan.ExistingTaskId,
                plan.BestEffortTaskPersistence,
                repository: plan.TaskLifecycleRepository)
            : null;
        if (lifecycle is not null)
        {
            if (!string.IsNullOrWhiteSpace(lifecycle.TaskId))
            {
                observer?.OnTaskStarted(lifecycle.TaskId);
            }
            else
            {
                string reason = lifecycle.LastPersistenceError?.Message ?? "task identifier was not assigned";
                Diagnostics.ClickraLog.Warn("TaskStart", $"Best-effort task start failed for '{Command}': {reason}.");
            }
        }
        return (stopwatch, lifecycle);
    }

    public abstract ConversionPlan Plan(ConversionRequest request);

    public abstract Task<ConversionResult> ExecuteAsync(
        ConversionPlan plan,
        IConversionInteraction interaction,
        IProgress<ConversionProgress>? progress,
        IConversionExecutionObserver? observer = null,
        CancellationToken cancellationToken = default);
}
