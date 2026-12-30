namespace Clickra.Core.Modules.Doc.ChineseText.Application;

/// <summary>Options of the conversion between Simplified and Traditional Chinese.</summary>
public static class ChineseConversionOptions
{
    /// <summary>Whether words that differ between Taiwan and mainland China change too. On when left out.</summary>
    public const string WordingKey = "chinese_wording";

    public static bool ReadWording(IReadOnlyDictionary<string, object>? options) =>
        options?.GetValueOrDefault(WordingKey) is not bool withWording || withWording;
}
