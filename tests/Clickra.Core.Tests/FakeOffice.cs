using System.Reflection;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;

namespace Clickra.Core.Tests;

/// <summary>
/// Stands in for Word, Excel or PowerPoint: writes down every call, answers with the values a test sets, and
/// writes a small file when asked to export.
/// </summary>
internal sealed class FakeOffice : IOfficeProcesses
{
    public const int OwnProcessId = 4321;
    public const string ExportedText = "exported";

    private readonly Lock _gate = new();
    private readonly List<string> _calls = new();
    private readonly List<int> _processIds = new();
    private int _openObjects;

    /// <summary>Runs in place of the named call, for example "Document.Close".</summary>
    public Dictionary<string, Action<object[]>> Handlers { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, int> Numbers { get; } = new(StringComparer.Ordinal)
    {
        ["Document.TrackRevisions"] = 0,
        ["Presentations.Count"] = 0,
        ["PowerPoint.Visible"] = 0
    };

    /// <summary>How many more times the named property holds an object, for example "StoryRange.NextStoryRange".</summary>
    public Dictionary<string, int> OptionalObjects { get; } = new(StringComparer.Ordinal);

    /// <summary>Processes that appear when the program starts.</summary>
    public List<int> ProcessesOnStart { get; } = new() { OwnProcessId };

    public List<int> TerminatedIds { get; } = new();
    public Action? OnTerminate { get; set; }
    public ApartmentState? Apartment { get; private set; }

    /// <summary>The calls so far. A copy, because the export runs on another thread.</summary>
    public IReadOnlyList<string> GetCalls()
    {
        lock (_gate) return _calls.ToArray();
    }

    public int OpenObjects => Volatile.Read(ref _openObjects);

    public void AddRunningProcess(int processId) => _processIds.Add(processId);

    public IOfficeObject Start(string progId)
    {
        if (OperatingSystem.IsWindows())
            Apartment = Thread.CurrentThread.GetApartmentState();
        Record($"Start {progId}", progId, Array.Empty<object>());
        lock (_gate) _processIds.AddRange(ProcessesOnStart);
        return new Node(this, progId.Split('.')[0]);
    }

    public IReadOnlyCollection<int> GetIds(string appType)
    {
        lock (_gate) return _processIds.ToArray();
    }

    public void Terminate(int processId, string appType, DateTime startedAfterUtc)
    {
        lock (_gate) TerminatedIds.Add(processId);
        OnTerminate?.Invoke();
    }

    private void Record(string entry, string member, object[] arguments)
    {
        lock (_gate) _calls.Add(entry);
        if (Handlers.TryGetValue(member, out Action<object[]>? handler))
            handler(arguments);
        else if (member is "Document.ExportAsFixedFormat" or "Document.SaveAs2" or "Workbook.ExportAsFixedFormat" or "Presentation.SaveAs")
            WriteExport(arguments);
    }

    public static void WriteExport(object[] arguments) =>
        File.WriteAllText(arguments.OfType<string>().Single(), ExportedText);

    private sealed class Node : IOfficeObject
    {
        private readonly FakeOffice _office;
        private readonly string _name;
        private int _disposed;

        public Node(FakeOffice office, string name)
        {
            _office = office;
            _name = name;
            Interlocked.Increment(ref _office._openObjects);
        }

        public IOfficeObject GetObject(string name) => new Node(_office, name);

        public IOfficeObject? GetOptionalObject(string name)
        {
            string member = $"{_name}.{name}";
            if (_office.OptionalObjects.GetValueOrDefault(member) == 0) return null;
            _office.OptionalObjects[member]--;
            return new Node(_office, _name);
        }

        public IOfficeObject GetItem(int index) => CallObject("Item", index);

        public int GetInt32(string name) => _office.Numbers[$"{_name}.{name}"];

        public void Set(string name, object value) =>
            _office.Record($"{_name}.{name} = {value}", $"{_name}.{name}", new[] { value });

        public void Call(string name, params object[] arguments) =>
            _office.Record(
                $"{_name}.{name}({string.Join(", ", arguments.Select(Describe))})",
                $"{_name}.{name}",
                arguments);

        public IOfficeObject CallObject(string name, params object[] arguments)
        {
            Call(name, arguments);
            return new Node(_office, _name.TrimEnd('s'));
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                Interlocked.Decrement(ref _office._openObjects);
        }

        private static string Describe(object argument) => argument switch
        {
            Missing => "missing",
            string text => Path.GetFileName(text),
            _ => Convert.ToString(argument, System.Globalization.CultureInfo.InvariantCulture) ?? ""
        };
    }
}
