using System;
using System.Collections.Generic;

namespace Clickra;

/// <summary>
/// Stands in for Select and Where of <see cref="System.Linq.Enumerable"/> in Core and in the window, because code in a namespace
/// below this one finds them first. The native compiler of .NET 8 makes a copy of Select for every pair of value types it
/// could meet, and of the filtered list for each of them, which added about 12 MB of machine code to the app.
/// </summary>
internal static class Projection
{
    public static IEnumerable<TResult> Select<TSource, TResult>(this IEnumerable<TSource> source, Func<TSource, TResult> selector)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selector);
        return Convert(source, selector);
    }

    public static IEnumerable<TSource> Where<TSource>(this IEnumerable<TSource> source, Func<TSource, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(predicate);
        return Filter(source, predicate);
    }

    private static IEnumerable<TResult> Convert<TSource, TResult>(IEnumerable<TSource> source, Func<TSource, TResult> selector)
    {
        foreach (TSource item in source)
            yield return selector(item);
    }

    private static IEnumerable<TSource> Filter<TSource>(IEnumerable<TSource> source, Func<TSource, bool> predicate)
    {
        foreach (TSource item in source)
        {
            if (!predicate(item)) continue;
            yield return item;
        }
    }
}
