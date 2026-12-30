using System;
using System.Collections.Generic;

namespace Clickra.Core.Application;

/// <summary>Orders names the way file managers show them: a number inside a name counts by its value, so 2 comes before 10.</summary>
public sealed class NaturalPathComparer : IComparer<string>
{
    public static readonly NaturalPathComparer Instance = new();

    private NaturalPathComparer()
    {
    }

    public int Compare(string? x, string? y)
    {
        if (x is null || y is null) return Comparer<bool>.Default.Compare(x is not null, y is not null);

        int left = 0;
        int right = 0;
        while (left < x.Length && right < y.Length)
        {
            ReadOnlySpan<char> leftPart = TakePart(x, ref left);
            ReadOnlySpan<char> rightPart = TakePart(y, ref right);
            int order = char.IsAsciiDigit(leftPart[0]) && char.IsAsciiDigit(rightPart[0])
                ? CompareNumbers(leftPart, rightPart)
                : leftPart.CompareTo(rightPart, StringComparison.CurrentCultureIgnoreCase);
            if (order != 0) return order;
        }

        int rest = (x.Length - left).CompareTo(y.Length - right);
        return rest != 0 ? rest : string.CompareOrdinal(x, y);
    }

    /// <summary>The next run of only digits or only other characters.</summary>
    private static ReadOnlySpan<char> TakePart(string text, ref int position)
    {
        int start = position;
        bool digits = char.IsAsciiDigit(text[start]);
        do position++;
        while (position < text.Length && char.IsAsciiDigit(text[position]) == digits);
        return text.AsSpan(start, position - start);
    }

    private static int CompareNumbers(ReadOnlySpan<char> left, ReadOnlySpan<char> right)
    {
        left = left.TrimStart('0');
        right = right.TrimStart('0');
        return left.Length != right.Length
            ? left.Length.CompareTo(right.Length)
            : left.CompareTo(right, StringComparison.Ordinal);
    }
}
