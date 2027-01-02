using Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Reading;

namespace Clickra.Core.Modules.Pdf.ToMarkdown.Processing.Lines;

/// <summary>
/// Finds small raised and lowered letters and the larger letter each one belongs to. They have a baseline of their own,
/// so without this they would become lines of their own.
/// </summary>
internal static class ScriptFinder
{
    private const double LargestScript = 0.86;
    private const double SmallestScript = 0.45;
    private const double NearestGap = -0.35;
    private const double FarthestGap = 0.35;
    private const double LeastShift = 0.08;
    private const double MostRaised = 0.8;
    private const double MostLowered = 0.45;

    /// <summary>Marks the small letters and returns the large one of each.</summary>
    public static Dictionary<Glyph, Glyph> Find(IReadOnlyList<Glyph> glyphs)
    {
        var hosts = new Dictionary<Glyph, Glyph>(ReferenceEqualityComparer.Instance);
        List<Glyph> sorted = glyphs.OrderBy(glyph => glyph.Left).ToList();
        for (int i = 0; i < sorted.Count; i++)
        {
            Glyph small = sorted[i];
            if (small.IsLargeSign || FindHost(sorted, i, hosts) is not { } host) continue;
            hosts[small] = host;
            small.Script = small.Baseline < host.Baseline ? ScriptPosition.Raised : ScriptPosition.Lowered;
        }
        AddMarksInFront(sorted, hosts);
        return hosts;
    }

    private static Glyph? FindHost(List<Glyph> sorted, int index, Dictionary<Glyph, Glyph> hosts)
    {
        Glyph small = sorted[index];
        Glyph? best = null;
        double nearest = double.MaxValue;
        // The letter in front of it is one of the last before it, but lines above and below lie in between.
        for (int i = index - 1; i >= 0 && small.Left - sorted[i].Left < 6 * small.Size; i--)
        {
            Glyph other = sorted[i];
            double gap = small.Left - other.Right;
            if (Math.Abs(gap) >= nearest) continue;
            Glyph? host = null;
            if (hosts.TryGetValue(other, out Glyph? known))
            {
                if (ContinuesScript(other, small, gap)) host = known;
            }
            else if (IsScriptOf(small, other, gap))
            {
                host = other;
            }
            if (host is not null) (best, nearest) = (host, Math.Abs(gap));
        }
        return best;
    }

    private static bool IsScriptOf(Glyph small, Glyph large, double gap)
    {
        if (small.Size > LargestScript * large.Size || small.Size < SmallestScript * large.Size || large.IsLargeSign) return false;
        double raised = large.Baseline - small.Baseline;
        return gap >= NearestGap * large.Size && gap <= FarthestGap * large.Size
            && Math.Abs(raised) > LeastShift * large.Size && raised < MostRaised * large.Size && raised > -MostLowered * large.Size;
    }

    private static bool ContinuesScript(Glyph before, Glyph small, double gap) =>
        small.Size <= before.Size * 1.1 && gap >= NearestGap * before.Size && gap <= FarthestGap * before.Size
        && Math.Abs(before.Baseline - small.Baseline) < 0.6 * before.Size;

    /// <summary>The number of a footnote stands in front of its text.</summary>
    private static void AddMarksInFront(List<Glyph> sorted, Dictionary<Glyph, Glyph> hosts)
    {
        for (int i = sorted.Count - 1; i >= 0; i--)
        {
            Glyph small = sorted[i];
            if (small.IsLargeSign || hosts.ContainsKey(small)) continue;
            for (int j = i + 1; j < sorted.Count && sorted[j].Left - small.Right < small.Size; j++)
            {
                Glyph next = sorted[j];
                double gap = next.Left - small.Right;
                Glyph host = hosts.GetValueOrDefault(next, next);
                bool isInFront = hosts.ContainsKey(next)
                    ? ContinuesScript(small, next, gap) && Math.Abs(small.Baseline - next.Baseline) < 0.5
                    : IsScriptOf(small, next, Math.Min(gap, 0)) && small.Baseline < next.Baseline;
                if (!isInFront) continue;
                hosts[small] = host;
                small.Script = ScriptPosition.Raised;
                break;
            }
        }
    }
}
