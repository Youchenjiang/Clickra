using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Shared.Infrastructure;

namespace Clickra.Core.Modules.Img.Shared.Application;

/// <summary>
/// Output names of one running job. A name is reserved the moment it is chosen and stays reserved until the
/// job ends, so two jobs can never write the same file. The scope also remembers which files were really
/// written.
/// </summary>
internal sealed class OutputNameScope : IDisposable
{
    private static readonly AsyncLocal<OutputNameScope?> CurrentScope = new();

    private readonly object _gate = new();
    private readonly OutputNameScope? _previous;
    private readonly HashSet<string> _inputs;
    private readonly HashSet<string> _claims = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IDisposable> _reservations = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _parts = new();
    private readonly List<string> _finishedOutputs = new();

    private OutputNameScope(IEnumerable<string> inputs)
    {
        _inputs = inputs.Where(input => !string.IsNullOrWhiteSpace(input)).Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _previous = CurrentScope.Value;
        CurrentScope.Value = this;
    }

    public static OutputNameScope? Current => CurrentScope.Value;

    public static OutputNameScope Begin(IEnumerable<string> inputs) => new(inputs);

    /// <summary>Every file finished so far.</summary>
    public string FinishedOutputs
    {
        get { lock (_gate) return string.Join(";", _finishedOutputs); }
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
    /// output.
    /// </summary>
    public IReadOnlyList<string> CompleteFile(string input, string plannedOutput)
    {
        lock (_gate)
        {
            string[] outputs = _parts.Count > 0 ? _parts.ToArray() : new[] { plannedOutput };
            _parts.Clear();
            _finishedOutputs.AddRange(outputs);
            ReleaseWritten(outputs);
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

    private string ClaimFree(string desiredPath)
    {
        string desired = Path.GetFullPath(desiredPath);
        lock (_gate)
        {
            foreach (string candidate in ImageOutputSafety.CandidatePaths(desired))
            {
                if (!TryReserve(candidate)) continue;
                _claims.Add(candidate);
                return candidate;
            }
        }
        throw new IOException($"No free output name is left for '{Path.GetFileName(desired)}'.");
    }

    private bool TryReserve(string path)
    {
        if (_inputs.Contains(path) || _claims.Contains(path) || System.IO.File.Exists(path)) return false;

        IDisposable? reservation = OutputNameLock.TryAcquire(path);
        if (reservation is null) return false;
        if (System.IO.File.Exists(path))
        {
            // Another job finished this file and let go of the name between the two checks.
            reservation.Dispose();
            return false;
        }
        _reservations.Add(path, reservation);
        return true;
    }
}
