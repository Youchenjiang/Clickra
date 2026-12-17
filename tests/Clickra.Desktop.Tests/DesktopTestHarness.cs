using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Avalonia;
using Avalonia.Headless;

namespace Clickra.Desktop.Tests;

public enum TestFilterMode
{
    All,
    GuardsOnly,
    FunctionalOnly
}

public enum TestCategory
{
    Functional,
    Guard
}

public sealed class TestSkippedException(string message) : Exception(message);

static class Assert
{
    public static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException(
                message ?? $"Expected '{expected}', but got '{actual}'.");
        }
    }
}

static class HeadlessHost
{
    private static int _initialized;
    private static readonly Lock InitLock = new();

    public static void EnsureInitialized()
    {
        if (Volatile.Read(ref _initialized) == 1)
        {
            return;
        }

        lock (InitLock)
        {
            if (_initialized == 1)
            {
                return;
            }

            Environment.SetEnvironmentVariable("CLICKRA_REDUCE_MOTION", "1");

            if (Avalonia.Application.Current is null)
            {
                AppBuilder.Configure<Clickra.Desktop.App>()
                    .UseHeadless(new AvaloniaHeadlessPlatformOptions
                    {
                        UseHeadlessDrawing = true
                    })
                    .SetupWithoutStarting();
            }

            Volatile.Write(ref _initialized, 1);
        }
    }
}

sealed class TestRunner(string suiteTempRoot, bool requireFixtures = false, TestFilterMode filterMode = TestFilterMode.All, string? nameFilter = null, int repeatCount = 1)
{
    private readonly int[] _guardCounts = new int[3];
    private readonly int[] _functionalCounts = new int[3];
    private readonly string? _normalizedFilter = string.IsNullOrWhiteSpace(nameFilter) ? null : nameFilter.Trim();
    private readonly int _effectiveRepeat = Math.Max(1, repeatCount);

    public int Passed => _guardCounts[0] + _functionalCounts[0];
    public int Failures => _guardCounts[1] + _functionalCounts[1];
    public int Skipped => _guardCounts[2] + _functionalCounts[2];

    public void RunGuard(string name, Action test) => Run(name, test, TestCategory.Guard);

    public void Run(string name, Action test) => Run(name, test, TestCategory.Functional);

    public void Run(string name, Action test, TestCategory category)
    {
        bool skipByMode = (filterMode == TestFilterMode.GuardsOnly && category != TestCategory.Guard) ||
                          (filterMode == TestFilterMode.FunctionalOnly && category != TestCategory.Functional);
        if (skipByMode)
        {
            return;
        }
        if (_normalizedFilter is not null && !name.Contains(_normalizedFilter, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string tag = category == TestCategory.Guard ? " [GUARD]" : "";
        int[] bucket = category == TestCategory.Guard ? _guardCounts : _functionalCounts;
        for (int iter = 0; iter < _effectiveRepeat; iter++)
        {
            RunSingleIteration(name, test, tag, bucket);
        }
    }

    private void RunSingleIteration(string name, Action test, string tag, int[] bucket)
    {
        var savedCulture = CultureInfo.CurrentCulture;
        var savedUiCulture = CultureInfo.CurrentUICulture;

        try
        {
            ResetSuiteDataDirectory();
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

            test();
            bucket[0]++;
            Console.WriteLine($"PASS{tag} {name}");
        }
        catch (TestSkippedException ex)
        {
            if (requireFixtures)
            {
                bucket[1]++;
                Console.WriteLine($"FAIL{tag} {name}");
            }
            else
            {
                bucket[2]++;
                Console.WriteLine($"SKIP{tag} {name}");
            }
            Console.WriteLine(ex.Message);
        }
        catch (Exception ex)
        {
            bucket[1]++;
            Console.WriteLine($"FAIL{tag} {name}");
            Console.WriteLine(ex.Message);
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
            ResetSuiteDataDirectory();
        }
    }

    private void ResetSuiteDataDirectory()
    {
        if (!Directory.Exists(suiteTempRoot))
        {
            return;
        }

        foreach (string entry in Directory.EnumerateFileSystemEntries(suiteTempRoot))
        {
            try
            {
                if (Directory.Exists(entry))
                {
                    Directory.Delete(entry, recursive: true);
                }
                else
                {
                    File.Delete(entry);
                }
            }
            catch
            {
                // Best-effort per-test data reset.
            }
        }
    }

    public void PrintSummary()
    {
        Console.WriteLine($"SUMMARY: {Passed} passed, {Failures} failed, {Skipped} skipped");
        Console.WriteLine($"  Guards:     {_guardCounts[0]} passed, {_guardCounts[1]} failed, {_guardCounts[2]} skipped");
        Console.WriteLine($"  Functional: {_functionalCounts[0]} passed, {_functionalCounts[1]} failed, {_functionalCounts[2]} skipped");
        if (Failures > 0)
        {
            Console.WriteLine($"FAILURES: {_guardCounts[1]} guard failure(s), {_functionalCounts[1]} functional failure(s).");
        }
    }
}
