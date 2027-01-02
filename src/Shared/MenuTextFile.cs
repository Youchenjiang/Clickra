using System;

namespace Clickra.Shared;

/// <summary>
/// Reads one text out of a Resources.resw file for the right-click menu. The XML reader of .NET would bring its network
/// and encryption code along and make ClickraShell.dll, which Windows loads into the menu, more than twice as large.
/// It reads the plain form the files of this repository have: double quotes, name as the first attribute, no comments
/// and no CDATA. A test compares every text with what the XML reader finds.
/// </summary>
public static class MenuTextFile
{
    private const string ValueStart = "<value>";
    private const string ValueEnd = "</value>";

    /// <summary>Returns null when the file has no such text.</summary>
    public static string? Find(string resw, string key)
    {
        int entry = resw.IndexOf($"<data name=\"{key}\"", StringComparison.Ordinal);
        if (entry < 0) return null;

        int entryEnd = resw.IndexOf("</data>", entry, StringComparison.Ordinal);
        int start = resw.IndexOf(ValueStart, entry, StringComparison.Ordinal);
        if (entryEnd < 0 || start < 0 || start > entryEnd) return null;

        start += ValueStart.Length;
        int end = resw.IndexOf(ValueEnd, start, StringComparison.Ordinal);
        return end < 0 || end > entryEnd ? null : Unescape(resw[start..end]);
    }

    /// <summary>The ampersand comes last, so that text such as "&amp;amp;lt;" is unescaped only once.</summary>
    private static string Unescape(string text) => text
        .Replace("&lt;", "<", StringComparison.Ordinal)
        .Replace("&gt;", ">", StringComparison.Ordinal)
        .Replace("&quot;", "\"", StringComparison.Ordinal)
        .Replace("&apos;", "'", StringComparison.Ordinal)
        .Replace("&amp;", "&", StringComparison.Ordinal);
}
