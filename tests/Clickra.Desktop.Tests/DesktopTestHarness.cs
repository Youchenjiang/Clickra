using System;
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

sealed class TestSkippedException(string message) : Exception(message);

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
    private static readonly object InitLock = new();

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

            if (Avalonia.Application.Current is null)
            {
                AppBuilder.Configure<Avalonia.Application>()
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

sealed class TestRunner
{
    private readonly bool _requireFixtures;
    private readonly TestFilterMode _filterMode;
    private readonly string _suiteTempRoot;

    public TestRunner(string suiteTempRoot, bool requireFixtures = false, TestFilterMode filterMode = TestFilterMode.All)
    {
        _suiteTempRoot = suiteTempRoot;
        _requireFixtures = requireFixtures;
        _filterMode = filterMode;
    }

    public int Passed => GuardPassed + FunctionalPassed;
    public int Failures => GuardFailures + FunctionalFailures;
    public int Skipped => GuardSkipped + FunctionalSkipped;

    public int GuardPassed { get; private set; }
    public int GuardFailures { get; private set; }
    public int GuardSkipped { get; private set; }

    public int FunctionalPassed { get; private set; }
    public int FunctionalFailures { get; private set; }
    public int FunctionalSkipped { get; private set; }

    public void RunGuard(string name, Action test) => Run(name, test, TestCategory.Guard);

    public void Run(string name, Action test) => Run(name, test, TestCategory.Functional);

    public void Run(string name, Action test, TestCategory category)
    {
        if (!ShouldRun(category))
        {
            return;
        }

        string tag = category == TestCategory.Guard ? " [GUARD]" : "";
        var savedCulture = CultureInfo.CurrentCulture;
        var savedUiCulture = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

            test();
            RecordPassed(category);
            Console.WriteLine($"PASS{tag} {name}");
        }
        catch (TestSkippedException ex)
        {
            if (_requireFixtures)
            {
                RecordFailure(category);
                Console.WriteLine($"FAIL{tag} {name}");
            }
            else
            {
                RecordSkipped(category);
                Console.WriteLine($"SKIP{tag} {name}");
            }
            Console.WriteLine(ex.Message);
        }
        catch (Exception ex)
        {
            RecordFailure(category);
            Console.WriteLine($"FAIL{tag} {name}");
            Console.WriteLine(ex.Message);
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
        }
    }

    private bool ShouldRun(TestCategory category) =>
        _filterMode switch
        {
            TestFilterMode.GuardsOnly => category == TestCategory.Guard,
            TestFilterMode.FunctionalOnly => category == TestCategory.Functional,
            _ => true
        };

    private void RecordPassed(TestCategory category)
    {
        if (category == TestCategory.Guard) GuardPassed++;
        else FunctionalPassed++;
    }

    private void RecordFailure(TestCategory category)
    {
        if (category == TestCategory.Guard) GuardFailures++;
        else FunctionalFailures++;
    }

    private void RecordSkipped(TestCategory category)
    {
        if (category == TestCategory.Guard) GuardSkipped++;
        else FunctionalSkipped++;
    }

    public void PrintSummary()
    {
        Console.WriteLine($"SUMMARY: {Passed} passed, {Failures} failed, {Skipped} skipped");
        Console.WriteLine($"  Guards:     {GuardPassed} passed, {GuardFailures} failed, {GuardSkipped} skipped");
        Console.WriteLine($"  Functional: {FunctionalPassed} passed, {FunctionalFailures} failed, {FunctionalSkipped} skipped");
        if (Failures > 0)
        {
            Console.WriteLine($"FAILURES: {GuardFailures} guard failure(s), {FunctionalFailures} functional failure(s).");
        }
    }
}
