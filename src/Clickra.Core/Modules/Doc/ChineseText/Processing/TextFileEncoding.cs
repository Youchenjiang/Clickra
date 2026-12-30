using System.Text;
using Clickra.Core.Modules.Doc.ChineseText.Infrastructure;

namespace Clickra.Core.Modules.Doc.ChineseText.Processing;

/// <summary>Reads a text file whatever Chinese encoding it is stored in.</summary>
internal static class TextFileEncoding
{
    private const int Big5CodePage = 950;
    private const int Gb18030CodePage = 54936;

    /// <summary>Below this share of everyday characters, a guess is more likely wrong than right.</summary>
    private const double LowestPlausibleShare = 0.5;

    /// <summary>How many two-byte characters decide between Big5 and GB18030.</summary>
    private const int SampleLimit = 20_000;

    /// <summary>
    /// Decodes a file. Returns null when it is not text, or not in UTF-8, UTF-16, Big5 or GB18030 (which includes
    /// GBK and GB2312).
    /// </summary>
    public static DecodedText? Decode(byte[] bytes)
    {
        foreach (Encoding marked in new Encoding[]
        {
            new UTF8Encoding(true, true),
            new UTF32Encoding(false, true, true),
            new UnicodeEncoding(false, true, true),
            new UnicodeEncoding(true, true, true)
        })
        {
            byte[] mark = marked.GetPreamble();
            if (bytes.AsSpan().StartsWith(mark))
                return TryDecode(marked, bytes.AsSpan(mark.Length)) is { } text ? new DecodedText(text, true) : null;
        }

        if (GuessUnmarkedUtf16(bytes) is { } utf16)
            return TryDecode(utf16, bytes) is { } text ? new DecodedText(text, true) : null;
        if (bytes.AsSpan().Contains((byte)0))
            return null;
        if (TryDecode(new UTF8Encoding(false, true), bytes) is { } utf8)
            return new DecodedText(utf8, false);
        return DecodeChinese(bytes) is { } chinese ? new DecodedText(chinese, true) : null;
    }

    private static string? DecodeChinese(byte[] bytes)
    {
        (double big5, double gb) = MeasureEverydayShare(bytes);
        (int Page, double Share)[] guesses = big5 > gb
            ? [(Big5CodePage, big5), (Gb18030CodePage, gb)]
            : [(Gb18030CodePage, gb), (Big5CodePage, big5)];
        foreach ((int page, double share) in guesses)
        {
            if (share >= LowestPlausibleShare && CodePageDecoder.TryDecode(page, bytes) is { } text)
                return text;
        }

        return null;
    }

    /// <summary>
    /// Both encodings accept most of each other's text, but each keeps its everyday characters and punctuation in one
    /// range. The share of characters in that range tells them apart.
    /// </summary>
    private static (double Big5, double Gb) MeasureEverydayShare(byte[] bytes)
    {
        int total = 0, big5 = 0, gb = 0;
        for (int i = 0; i + 1 < bytes.Length && total < SampleLimit; i++)
        {
            byte lead = bytes[i];
            if (lead < 0x80) continue;
            byte trail = bytes[++i];
            total++;
            bool isTrailLow = trail is >= 0x40 and <= 0x7E;
            bool isTrailHigh = trail is >= 0xA1 and <= 0xFE;
            if ((isTrailLow || isTrailHigh) && (lead is >= 0xA4 and <= 0xC6 || (lead == 0xA1 && isTrailLow)))
                big5++;
            if (isTrailHigh && (lead is >= 0xB0 and <= 0xD7 || lead is 0xA1 or 0xA3))
                gb++;
        }

        return total == 0 ? (0, 0) : ((double)big5 / total, (double)gb / total);
    }

    /// <summary>
    /// Text saved as UTF-16 without a mark still has a zero byte in every line break and space. Other characters
    /// do not tell the byte order: one byte is zero in \u4E00 (one) too, which would be an N the other way round.
    /// </summary>
    private static UnicodeEncoding? GuessUnmarkedUtf16(byte[] bytes)
    {
        if (bytes.Length % 2 != 0) return null;
        int littleEndian = 0, bigEndian = 0;
        for (int i = 0; i + 1 < bytes.Length; i += 2)
        {
            if (bytes[i + 1] == 0 && IsLineBreakOrSpace(bytes[i])) littleEndian++;
            if (bytes[i] == 0 && IsLineBreakOrSpace(bytes[i + 1])) bigEndian++;
        }

        return littleEndian == bigEndian ? null : new UnicodeEncoding(bigEndian > littleEndian, false, true);
    }

    private static bool IsLineBreakOrSpace(byte value) => value is (byte)'\n' or (byte)'\r' or (byte)' ';

    private static string? TryDecode(Encoding encoding, ReadOnlySpan<byte> bytes)
    {
        try
        {
            return encoding.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}

/// <param name="NeedsMark">
/// Whether the converted file starts with a byte order mark: when the original did, or was not UTF-8. Older players
/// need it to recognize UTF-8 subtitles.
/// </param>
internal sealed record DecodedText(string Text, bool NeedsMark);
