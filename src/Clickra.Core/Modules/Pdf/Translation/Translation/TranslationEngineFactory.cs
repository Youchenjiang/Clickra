using System;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Modules.Pdf.Translation.Translation;

/// <summary>The translation service one run uses, and how to reach it when it is a custom AI service.</summary>
public sealed record TranslationEngineChoice(string Engine, string? Endpoint = null, string? ApiKey = null, string? Model = null)
{
    // The key must not reach a log through this record's text.
    public override string ToString() => Engine;
}

public static class TranslationEngineFactory
{
    public const string GoogleEngine = "google";
    public const string GoogleFreeEngine = "google-free";
    public const string CustomAiEngine = "custom-ai";

    /// <summary>Uses the saved service.</summary>
    public static ITranslationEngine Create() => Create(choice: null);

    /// <summary>
    /// Uses <paramref name="choice"/>, or the saved service when it is null.
    /// The CLICKRA_TRANSLATION_ENGINE variable still decides which engine runs, for layout tests.
    /// </summary>
    public static ITranslationEngine Create(TranslationEngineChoice? choice)
    {
        choice ??= new TranslationEngineChoice(
            SettingsController.TranslateEngine,
            SettingsController.TranslateAiEndpoint,
            SettingsController.TranslateAiApiKey,
            SettingsController.TranslateAiModel);

        string? forcedEngine = Environment.GetEnvironmentVariable("CLICKRA_TRANSLATION_ENGINE");
        return Create(
            string.IsNullOrWhiteSpace(forcedEngine) ? choice.Engine : forcedEngine,
            choice.Endpoint,
            choice.ApiKey,
            choice.Model);
    }

    public static ITranslationEngine Create(string? engine, string? endpoint = null, string? apiKey = null, string? model = null)
    {
        if (string.Equals(engine, "identity", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(engine, "passthrough", StringComparison.OrdinalIgnoreCase))
        {
            return new IdentityTranslator();
        }
        if (string.Equals(engine, "synthetic-cjk", StringComparison.OrdinalIgnoreCase))
        {
            return new SyntheticCjkTranslator();
        }
        if (string.Equals(engine, CustomAiEngine, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(engine, "openai", StringComparison.OrdinalIgnoreCase))
        {
            return new OpenAiTranslator(endpoint, apiKey, model);
        }

        return new GoogleFreeTranslator();
    }
}
