using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.File.BatchRename.Domain;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.File.BatchRename.Processing;

/// <summary>Progress report emitted during batch renaming.</summary>
public sealed record BatchRenameProgress(
    int CompletedCount,
    int TotalCount,
    string CurrentFile,
    int Percentage);

/// <summary>Outcome of a batch rename execution.</summary>
public sealed record BatchRenameResult(
    bool Succeeded,
    int TotalProcessed,
    IReadOnlyList<(string OldPath, string NewPath)> RenamedFiles,
    IReadOnlyList<string> Errors);

/// <summary>
/// Runs a rename plan as a whole: every name changes, or every name is put back. Names that trade places go
/// through a temporary name first. What lies deepest is renamed first, so a folder can be renamed together with
/// something inside it.
/// </summary>
public static class BatchRenameExecutor
{
    /// <param name="language">The language of the errors in the result; empty means the system language.</param>
    public static async Task<BatchRenameResult> ExecuteAsync(
        BatchRenamePlan plan,
        IProgress<BatchRenameProgress>? progress = null,
        CancellationToken cancellationToken = default,
        string language = "")
    {
        if (!plan.CanExecute)
        {
            var errors = plan.Items
                .Where(i => i.Status is not (RenameItemStatus.Valid or RenameItemStatus.Unchanged))
                .Select(i => $"{i.OriginalName}: {i.StatusMessage ?? i.Status.ToString()}")
                .ToList();

            return new BatchRenameResult(false, 0, [], errors);
        }

        var validItems = plan.Items
            .Where(i => i.Status == RenameItemStatus.Valid)
            .ToList();

        return await Task.Run(() => new RenameRun(validItems, progress, language).Execute(cancellationToken), cancellationToken);
    }

    /// <summary>One run of a plan. Every move is written down, so all of them can be undone in reverse order.</summary>
    private sealed class RenameRun(
        List<RenameItem> items,
        IProgress<BatchRenameProgress>? progress,
        string language)
    {
        /// <summary>The items by the depth of the folder they are in; only items in one folder can trade names.</summary>
        private readonly List<BatchRenamePlan> _levels = items
            .GroupBy(item => item.OriginalPath.Count(c => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar))
            .OrderByDescending(level => level.Key)
            .Select(level => new BatchRenamePlan(level.ToList()))
            .ToList();

        private readonly List<(string From, string To)> _moves = [];
        private readonly Dictionary<string, string> _finalPaths = new(StringComparer.Ordinal);
        private int _totalSteps;

        public BatchRenameResult Execute(CancellationToken cancellationToken)
        {
            RenameItem? current = null;
            try
            {
                _totalSteps = _levels.Sum(level => level.RequiresTwoPhaseSwap ? level.TotalCount * 2 : level.TotalCount);
                foreach (BatchRenamePlan level in _levels)
                {
                    foreach (var (item, from, to) in level.RequiresTwoPhaseSwap ? PlanSwap(level.Items) : PlanDirect(level.Items))
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        current = item;
                        Move(from, to);
                        _moves.Add((from, to));
                        ReportStep(item);
                    }
                    RecordFinalPaths(level.Items);
                }
            }
            catch (OperationCanceledException)
            {
                Undo();
                throw;
            }
            catch (Exception ex)
            {
                string name = current?.OriginalName ?? "";
                ClickraLog.Error("BatchRename", $"Could not rename '{name}'", ex);
                List<string> errors = Undo();
                if (errors.Count == 0)
                {
                    errors.Add(ExecutionLocalizationOptions.Text(language, "core_rename_failed", ("name", name)));
                }
                return new BatchRenameResult(false, 0, [], errors);
            }

            var renamed = items.ConvertAll(item => (item.OriginalPath, _finalPaths[item.OriginalPath]));
            return new BatchRenameResult(true, renamed.Count, renamed, []);
        }

        private static void Move(string source, string target)
        {
            if (Directory.Exists(source)) Directory.Move(source, target);
            else System.IO.File.Move(source, target);
        }

        /// <summary>Notes where the items are now, and follows the ones inside a folder that has just been renamed.</summary>
        private void RecordFinalPaths(IReadOnlyList<RenameItem> level)
        {
            foreach (string original in _finalPaths.Keys.ToList())
            {
                string path = _finalPaths[original];
                RenameItem? folder = level.FirstOrDefault(item => item.IsFolder &&
                    path.StartsWith(item.OriginalPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
                if (folder is not null) _finalPaths[original] = folder.NewPath + path[folder.OriginalPath.Length..];
            }
            foreach (RenameItem item in level) _finalPaths[item.OriginalPath] = item.NewPath;
        }

        private static IEnumerable<(RenameItem Item, string From, string To)> PlanDirect(IReadOnlyList<RenameItem> items) =>
            items.Select(item => (item, item.OriginalPath, item.NewPath));

        private static IEnumerable<(RenameItem Item, string From, string To)> PlanSwap(IReadOnlyList<RenameItem> items)
        {
            var staged = items.Select(item => (Item: item, Temporary: Path.Combine(
                Path.GetDirectoryName(item.OriginalPath) ?? "", $".clickra_tmp_{Guid.NewGuid():N}.tmp"))).ToList();
            return staged.Select(entry => (entry.Item, entry.Item.OriginalPath, entry.Temporary))
                .Concat(staged.Select(entry => (entry.Item, entry.Temporary, entry.Item.NewPath)));
        }

        private void ReportStep(RenameItem item)
        {
            int percent = (int)Math.Round(_moves.Count * 100.0 / _totalSteps);
            progress?.Report(new BatchRenameProgress(_moves.Count, _totalSteps, item.NewName, percent));
        }

        /// <summary>Puts the names back, last change first. Returns a sentence for each one that would not go back.</summary>
        private List<string> Undo()
        {
            var problems = new List<string>();
            for (int i = _moves.Count - 1; i >= 0; i--)
            {
                var (from, to) = _moves[i];
                try
                {
                    Move(to, from);
                }
                catch (Exception ex)
                {
                    ClickraLog.Error("BatchRename", $"Could not put back '{from}'", ex);
                    problems.Add(ExecutionLocalizationOptions.Text(language, "core_rename_not_restored",
                        ("name", Path.GetFileName(from)), ("current", Path.GetFileName(to))));
                }
            }
            return problems;
        }
    }
}
