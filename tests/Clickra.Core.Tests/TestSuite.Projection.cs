using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Clickra.Core;

namespace Clickra.Core.Tests;

/// <summary>Clickra's own Select and Where (src/Shared/Projection.cs) must be the ones in use, and do what LINQ's do.</summary>
static partial class TestSuite
{
    public static void RegisterProjectionTests(TestRunner runner)
    {
        runner.Run("Projection: Select and Where give what LINQ gives, and only when asked", TestProjectionMatchesLinq);
        runner.RunGuard("Projection: Core and the window both compile the shared Select and Where", TestProjectionIsLinked);
    }

    private static void TestProjectionMatchesLinq()
    {
        int[] numbers = [5, 3, 8, 1, 8, 2];
        IEnumerable<int> even = numbers.Where(n => n % 2 == 0);
        IEnumerable<(int Value, double Half)> halves = even.Select(n => (n, n / 2.0));

        Assert.True(halves.GetType().DeclaringType == typeof(Projection), "Code inside Clickra must find its own Select first.");
        Assert.True(even.GetType().DeclaringType == typeof(Projection), "Code inside Clickra must find its own Where first.");

        var expected = Enumerable.Select(Enumerable.Where(numbers, n => n % 2 == 0), n => (n, n / 2.0)).ToArray();
        Assert.True(halves.SequenceEqual(expected), "The order and the values must be LINQ's.");
        Assert.True(halves.SequenceEqual(expected), "Going through it again must start from the beginning.");
        Assert.True(numbers.Select((n, index) => n * index).SequenceEqual(new[] { 0, 3, 16, 3, 32, 10 }), "The form with an index must still be LINQ's.");

        int asked = 0;
        IEnumerable<int> counted = numbers.Select(n => { asked++; return n; });
        Assert.Equal(0, asked);
        _ = counted.First();
        Assert.Equal(1, asked);

        IEnumerable<int> missing = null!;
        Assert.True(ThrowsArgumentNull(() => missing.Select(n => -n)) && ThrowsArgumentNull(() => missing.Where(n => n > 0)),
            "A missing list must be reported at the call, not at the first item.");
    }

    private static bool ThrowsArgumentNull(Func<object> call)
    {
        try { _ = call(); return false; }
        catch (ArgumentNullException) { return true; }
    }

    private static void TestProjectionIsLinked()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepoRootNotFoundMessage);

        foreach (string project in new[] { "src/Clickra.Core/Clickra.Core.csproj", "src/Clickra.Desktop/Clickra.Desktop.csproj" })
        {
            Assert.True(File.ReadAllText(Path.Combine(root, project)).Contains(@"..\Shared\Projection.cs", StringComparison.Ordinal),
                project + " must compile src/Shared/Projection.cs; without it the app grows by several megabytes.");
        }
    }
}
