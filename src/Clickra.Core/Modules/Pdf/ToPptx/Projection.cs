namespace Clickra.Core.Modules.Pdf.ToPptx;

/// <summary>
/// Stands in for <see cref="Enumerable"/>'s Select everywhere below this namespace. The native compiler of .NET 8 makes
/// a copy of that method for every pair of value types it could meet, and the points, colors and rectangles used here
/// would add about 10 MB to the app.
/// </summary>
internal static class Projection
{
    public static IEnumerable<TResult> Select<TSource, TResult>(this IEnumerable<TSource> source, Func<TSource, TResult> selector)
    {
        foreach (TSource item in source)
            yield return selector(item);
    }
}
