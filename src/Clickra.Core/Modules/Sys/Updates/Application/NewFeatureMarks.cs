using System.Globalization;
using Clickra.Core.Modules.Sys.HistoryTasks.Application;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Modules.Sys.Updates.Application;

/// <summary>
/// Decides which features carry the small "new" mark. A feature gets it when the main window opens for the first time
/// after an update that added it, and loses it once the feature was used or after two weeks. A fresh installation
/// marks nothing, because everything is new there.
/// </summary>
/// <param name="features">The features that can be marked.</param>
/// <param name="now">The current time in UTC. Tests replace it.</param>
public sealed class NewFeatureMarks(IReadOnlyList<NewFeature> features, Func<DateTime>? now = null)
{
    private const string DateFormat = "yyyy-MM-dd";
    private const int LifetimeDays = 14;

    private readonly Func<DateTime> _now = now ?? (() => DateTime.UtcNow);

    public static NewFeatureMarks Default { get; } = new(NewFeatureCatalog.All);

    /// <summary>
    /// Call before anything is saved, whichever window opens: people who start with the right-click menu would
    /// otherwise look like they updated from an old version.
    /// </summary>
    public static void NoteFirstStart(string version)
    {
        if (SettingsController.LastOpenedVersion.Length == 0 && !StoragePathController.HasUserData())
            SettingsController.LastOpenedVersion = version;
    }

    /// <summary>The main window opened: marks what came with the updates since the last time, over skipped versions too.</summary>
    public void Open(string version)
    {
        if (ReleaseVersion.Parse(version) is not { } current) return;
        NoteFirstStart(version);
        Dictionary<string, DateTime> marks = Read();
        Version? last = ReleaseVersion.Parse(SettingsController.LastOpenedVersion);
        if (last is null || last < current)
        {
            // Without a saved version the last one is older than these marks, and so older than every feature here.
            foreach (NewFeature feature in features.Where(f => f.AddedIn <= current && (last is null || f.AddedIn > last)))
                marks[feature.Card] = _now().Date;
        }
        // The version is saved last: if Clickra stops in between, the next start marks the same features again.
        Save(WithoutUsed(marks));
        if (last is null || last < current) SettingsController.LastOpenedVersion = version;
    }

    /// <summary>Drops the marks of features that were used elsewhere, such as in the right-click menu.</summary>
    public void Refresh() => Save(WithoutUsed(Read()));

    /// <summary>The cards to mark now.</summary>
    public IReadOnlyCollection<string> GetMarked() => Read().Keys;

    /// <summary>The feature was started with its card or any command behind it, so it is no longer new.</summary>
    public void MarkUsed(string command)
    {
        NewFeature? feature = features.FirstOrDefault(f => f.Commands.Contains(command, StringComparer.OrdinalIgnoreCase));
        Dictionary<string, DateTime> marks = Read();
        if (feature is not null && marks.Remove(feature.Card)) Save(marks);
    }

    private Dictionary<string, DateTime> WithoutUsed(Dictionary<string, DateTime> marks)
    {
        if (marks.Count == 0) return marks;
        HashSet<string> used = ReadUsedCommands();
        foreach (NewFeature feature in features.Where(f => f.Commands.Any(used.Contains)))
            marks.Remove(feature.Card);
        return marks;
    }

    private static HashSet<string> ReadUsedCommands()
    {
        try
        {
            return HistoryQueryController.GetCompleted(0)
                .Select(record => record.Command.Replace('_', '-'))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (TimeoutException)
        {
            return []; // another Clickra is writing the history; a later look takes the marks away
        }
    }

    /// <summary>The saved marks that are still in their two weeks. A date in the future comes from a wrong clock.</summary>
    private Dictionary<string, DateTime> Read()
    {
        var marks = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (string entry in SettingsController.NewFeatureMarks.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = entry.Split(':');
            if (parts.Length != 2 ||
                !DateTime.TryParseExact(parts[1], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime start))
                continue;
            if ((_now().Date - start).Days is >= 0 and < LifetimeDays) marks[parts[0]] = start;
        }
        return marks;
    }

    private static void Save(Dictionary<string, DateTime> marks)
    {
        string text = string.Join(',', marks.Select(m => $"{m.Key}:{m.Value.ToString(DateFormat, CultureInfo.InvariantCulture)}"));
        if (text != SettingsController.NewFeatureMarks) SettingsController.NewFeatureMarks = text;
    }
}
