using System;
using System.Collections.Generic;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Modules.Doc.Shared.Application;

internal readonly record struct OfficeConversionSettings(
    string Engine,
    string Language,
    string LibreOfficePath,
    bool LibreOfficeRemovalPendingRestart);

/// <param name="OutputPath">A .pdf file or, from Word documents only, a .docx file.</param>
internal readonly record struct OfficeConversionRequest(
    string AppType,
    string FullPath,
    string OutputPath,
    int FileIndex,
    int TotalFiles)
{
    /// <summary>Set to have Word convert the text to the other Chinese script before saving.</summary>
    public ChineseRewrite? Chinese { get; init; }
}

/// <param name="WithWording">Whether words that differ between Taiwan and mainland China change too.</param>
internal sealed record ChineseRewrite(ChineseScript Target, bool WithWording);

internal static class OfficeConversionOptions
{
    public const string EngineKey = "office_engine";
    public const string LanguageKey = "office_language";
    public const string LibreOfficePathKey = "libreoffice_path";
    public const string LibreOfficeRemovalPendingRestartKey = "libreoffice_removal_pending_restart";

    public static OfficeConversionSettings Read(IReadOnlyDictionary<string, object>? options)
    {
        string engine = ReadString(options, EngineKey, ClickraSettings.DefaultOfficeEngineAuto);
        string language = ReadString(options, LanguageKey, ClickraSettings.DefaultEmpty);
        string libreOfficePath = ReadString(options, LibreOfficePathKey, ClickraSettings.DefaultEmpty);
        bool removalPending = ReadBool(options, LibreOfficeRemovalPendingRestartKey);
        return new OfficeConversionSettings(engine, language, libreOfficePath, removalPending);
    }

    /// <summary>The options of a request, with the saved engine settings where it leaves them out.</summary>
    public static Dictionary<string, object> WithSavedSettings(
        IReadOnlyDictionary<string, object>? requestOptions,
        IConversionSettings settings)
    {
        var options = requestOptions is null
            ? new Dictionary<string, object>(StringComparer.Ordinal)
            : new Dictionary<string, object>(requestOptions, StringComparer.Ordinal);

        if (!options.ContainsKey(EngineKey))
            options[EngineKey] = settings.OfficeEngineValue;
        if (!options.ContainsKey(LanguageKey) || options[LanguageKey] is null)
            options[LanguageKey] = settings.Language;
        // Security: only allow the trusted application-configured LibreOffice path; do not accept caller path overrides.
        options[LibreOfficePathKey] = settings.LibreOfficePath;
        if (!options.ContainsKey(LibreOfficeRemovalPendingRestartKey))
            options[LibreOfficeRemovalPendingRestartKey] = settings.LibreOfficeRemovalPendingRestart;

        return options;
    }

    private static string ReadString(
        IReadOnlyDictionary<string, object>? options,
        string key,
        string fallback) =>
        options is not null && options.TryGetValue(key, out object? value)
            ? Convert.ToString(value) ?? fallback
            : fallback;

    private static bool ReadBool(IReadOnlyDictionary<string, object>? options, string key) =>
        options is not null &&
        options.TryGetValue(key, out object? value) &&
        bool.TryParse(Convert.ToString(value), out bool parsed) &&
        parsed;
}
