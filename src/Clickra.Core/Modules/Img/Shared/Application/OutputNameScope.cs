using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Shared.Infrastructure;

namespace Clickra.Core.Modules.Img.Shared.Application;

/// <summary>
/// Output names of one running job. A name is reserved the moment it is chosen and stays reserved until the
/// job ends, so two jobs can never write the same file. The scope also remembers which files were really
/// written, and tells the user when a file could not keep its planned name.
/// </summary>
internal sealed class OutputNameScope : IDisposable
{
    private const int MaxNamesInNotice = 3;
    private const string NameTokenKey = "name";

    private static readonly AsyncLocal<OutputNameScope?> CurrentScope = new();

    private readonly object _gate = new();
    private readonly OutputNameScope? _previous;
    private readonly HashSet<string> _inputs;
    private readonly string _language;
    private readonly Dictionary<string, Claim> _claims = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IDisposable> _reservations = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _parts = new();
    private readonly List<string> _finishedOutputs = new();

    /// <summary>The name a claimed path was meant to have, and why it could not be used (null when it was).</summary>
    private sealed record Claim(string DesiredPath, string? ReasonKey);

    private OutputNameScope(IEnumerable<string> inputs, string language)
    {
        _inputs = inputs.Where(input => !string.IsNullOrWhiteSpace(input)).Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _language = language;
        _previous = CurrentScope.Value;
        CurrentScope.Value = this;
    }

    public static OutputNameScope? Current => CurrentScope.Value;

    public static OutputNameScope Begin(IEnumerable<string> inputs, string language) => new(inputs, language);

    /// <summary>Every file finished so far, including those finished before a pause.</summary>
    public string FinishedOutputs
    {
        get { lock (_gate) return string.Join(";", _finishedOutputs); }
    }

    /// <summary>Adds the outputs recorded before a pause.</summary>
    public void RestoreFinishedOutputs(string finishedOutputs)
    {
        lock (_gate)
            _finishedOutputs.InsertRange(0, finishedOutputs.Split(';', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Reserves the output planned for one input. The name is chosen again here, because files may have
    /// appeared since planning. Plans without requested names keep their outputs unchanged.
    /// </summary>
    public string ClaimPlanned(ConversionPlan plan, int index)
    {
        lock (_gate) _parts.Clear();
        return plan.RequestedOutputs is { } requested ? ClaimFree(requested[index]) : plan.Outputs[index];
    }

    /// <summary>Reserves a name chosen by the processor while running, such as one file per page.</summary>
    public string ClaimPart(string desiredPath)
    {
        lock (_gate)
        {
            // A PDF can have thousands of pages, so let go of the parts that are already on disk.
            ReleaseWritten(_parts.TakeLast(1));
            string path = ClaimFree(desiredPath);
            _parts.Add(path);
            return path;
        }
    }

    /// <summary>
    /// Records what one input produced: its parts when the processor named them, otherwise the planned
    /// output. Adds a notice when any of them was renamed.
    /// </summary>
    public IReadOnlyList<string> CompleteFile(string input, string plannedOutput)
    {
        lock (_gate)
        {
            string[] outputs = _parts.Count > 0 ? _parts.ToArray() : new[] { plannedOutput };
            _parts.Clear();
            _finishedOutputs.AddRange(outputs);
            ReleaseWritten(outputs);

            string[] renamed = outputs
                .Where(path => _claims.GetValueOrDefault(path)?.ReasonKey is not null && System.IO.File.Exists(path))
                .ToArray();
            if (renamed.Length > 0)
                ConversionFileNoticeScope.AddMessage(input, DescribeRename(_claims[renamed[0]], renamed));
            return outputs;
        }
    }

    public void Dispose()
    {
        CurrentScope.Value = _previous;
        lock (_gate)
        {
            foreach (IDisposable reservation in _reservations.Values) reservation.Dispose();
            _reservations.Clear();
        }
    }

    /// <summary>A file on disk protects its own name, so its reservation is no longer needed.</summary>
    private void ReleaseWritten(IEnumerable<string> paths)
    {
        foreach (string path in paths.Where(System.IO.File.Exists))
        {
            if (_reservations.Remove(path, out IDisposable? reservation)) reservation.Dispose();
        }
    }

    private string DescribeRename(Claim claim, string[] renamed)
    {
        string names = string.Join(", ", renamed.Take(MaxNamesInNotice).Select(Path.GetFileName));
        if (renamed.Length > MaxNamesInNotice) names += "…";
        return Localization.Format(
            "core_output_renamed_to",
            _language,
            ("reason", Localization.Format(claim.ReasonKey!, _language, (NameTokenKey, Path.GetFileName(claim.DesiredPath)))),
            ("names", names));
    }

    private string ClaimFree(string desiredPath)
    {
        string desired = Path.GetFullPath(desiredPath);
        lock (_gate)
        {
            string? reasonKey = null;
            foreach (string candidate in ImageOutputSafety.CandidatePaths(desired))
            {
                string? takenKey = TryReserve(candidate);
                if (takenKey is null)
                {
                    _claims[candidate] = new Claim(desired, reasonKey);
                    return candidate;
                }
                reasonKey ??= takenKey;
            }
        }
        throw new IOException($"No free output name is left for '{Path.GetFileName(desired)}'.");
    }

    /// <summary>Reserves the path, or returns the locale key that says why it is taken.</summary>
    private string? TryReserve(string path)
    {
        const string existsKey = "core_output_name_exists";
        if (_inputs.Contains(path)) return "error_image_output_overwrites_input";
        if (_claims.ContainsKey(path)) return "error_image_output_collision";
        if (System.IO.File.Exists(path)) return existsKey;

        IDisposable? reservation = OutputNameLock.TryAcquire(path);
        if (reservation is null) return existsKey;
        if (System.IO.File.Exists(path))
        {
            // Another job finished this file and let go of the name between the two checks.
            reservation.Dispose();
            return existsKey;
        }
        _reservations.Add(path, reservation);
        return null;
    }
}
