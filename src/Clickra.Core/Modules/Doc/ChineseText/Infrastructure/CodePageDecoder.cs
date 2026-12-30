#if WINDOWS
using System.Runtime.InteropServices;
#else
using System.Text;
#endif

namespace Clickra.Core.Modules.Doc.ChineseText.Infrastructure;

/// <summary>
/// Decodes text in one of the older encodings of Windows. Windows does it itself, because the tables of .NET would add
/// about half a megabyte to each program of the Store package.
/// </summary>
internal static partial class CodePageDecoder
{
#if WINDOWS
    private const uint FailOnInvalidBytes = 8;

    /// <summary>Returns null when the bytes are not text in this encoding.</summary>
    public static string? TryDecode(int codePage, ReadOnlySpan<byte> bytes)
    {
        int length = MultiByteToWideChar((uint)codePage, FailOnInvalidBytes, bytes, bytes.Length, default, 0);
        if (length == 0) return null;

        var text = new char[length];
        return MultiByteToWideChar((uint)codePage, FailOnInvalidBytes, bytes, bytes.Length, text, length) == length
            ? new string(text)
            : null;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int MultiByteToWideChar(
        uint codePage, uint flags, ReadOnlySpan<byte> source, int sourceLength, Span<char> target, int targetLength);
#else
    /// <summary>Returns null when the bytes are not text in this encoding.</summary>
    public static string? TryDecode(int codePage, ReadOnlySpan<byte> bytes)
    {
        Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(
            codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;
        try
        {
            return encoding.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
#endif
}
