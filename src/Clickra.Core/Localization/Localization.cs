using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core;

    public static partial class Localization
    {
        private const string LangTw = "zh-TW";
        private const string LangCn = "zh-CN";
        private const string LangEn = "en-US";
        private const string LangJa = "ja-JP";
        private const string LangKo = "ko-KR";

        /// <summary>Each language is read when its first text is needed: a window uses one or two of the five.</summary>
        private static readonly Dictionary<string, Lazy<Dictionary<string, string>>> Translations =
            SupportedLanguages.ToDictionary(
                lang => lang,
                lang => new Lazy<Dictionary<string, string>>(() => LoadEmbeddedTranslations(lang)),
                StringComparer.OrdinalIgnoreCase);

        private static Dictionary<string, string> LoadEmbeddedTranslations(string lang)
        {
            var translations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var assembly = typeof(Localization).Assembly;
            using var stream = assembly.GetManifestResourceStream($"Clickra.Core.Resources.Locales.{lang}.json")
                ?? FindFallbackResourceStream(assembly, lang);
            if (stream == null) return translations;

            using var doc = JsonDocument.Parse(stream);
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                translations[prop.Name] = prop.Value.GetString() ?? string.Empty;
            }
            return translations;
        }

        private static Stream? FindFallbackResourceStream(Assembly assembly, string lang)
        {
            string suffix = $".{lang}.json";
            string? match = assembly.GetManifestResourceNames()
                .FirstOrDefault(name => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

            return match != null ? assembly.GetManifestResourceStream(match) : null;
        }

        /// <summary>Maps a language code (or the current UI culture when empty) to one of the
        /// supported language keys, defaulting to Traditional Chinese.</summary>
        public static string NormalizeLanguageCode(string langCode)
        {
            if (string.IsNullOrEmpty(langCode))
            {
                langCode = System.Globalization.CultureInfo.CurrentUICulture.Name;
            }

            if (langCode.StartsWith("en", StringComparison.OrdinalIgnoreCase)) return LangEn;
            if (langCode.Equals(LangCn, StringComparison.OrdinalIgnoreCase)) return LangCn;
            if (langCode.StartsWith("ja", StringComparison.OrdinalIgnoreCase)) return LangJa;
            if (langCode.StartsWith("ko", StringComparison.OrdinalIgnoreCase)) return LangKo;
            if (langCode.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return LangTw;

            return LangTw;
        }

        /// <summary>Translates a resource key into the target language, falling back to
        /// Traditional Chinese and finally to the key itself.</summary>
        public static string T(string key, string langCode)
        {
            string targetKey = NormalizeLanguageCode(langCode);

            // Try looking up the logical ID in the target language
            if (Translations.TryGetValue(targetKey, out var dict) && dict.Value.TryGetValue(key, out var translated))
            {
                return translated;
            }

            // Fallback: If not found in target language, try Traditional Chinese (zh-TW)
            if (targetKey != LangTw && Translations.TryGetValue(LangTw, out var twDict) && twDict.Value.TryGetValue(key, out var twTranslated))
            {
                return twTranslated;
            }

            // Fallback: If not found anywhere, return the key as-is
            return key;
        }

        /// <summary>
        /// Translates a resource key using the currently configured language setting.
        /// </summary>
        public static string T(string key) =>
            T(key, SettingsController.Language);

        /// <summary>
        /// Translates a resource key using the currently configured language setting and formats it with arguments.
        /// </summary>
        public static string T(string key, params object[] args)
        {
            string template = T(key);
            if (args is not { Length: > 0 }) return template;
            try
            {
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);
        private static readonly Regex NamedTokenRegex = new(@"\{([a-zA-Z0-9_]+)\}", RegexOptions.Compiled, RegexTimeout);

        /// <summary>
        /// Translates <paramref name="key"/> for <paramref name="langCode"/> and fills its named
        /// placeholders, such as <c>{name}</c> or <c>{count}</c>. Values are formatted with the
        /// invariant culture; a placeholder with no matching argument is left as written.
        /// </summary>
        public static string Format(string key, string langCode, params (string Name, object? Value)[] args)
        {
            string text = T(key, langCode);
            if (args is not { Length: > 0 }) return text;
            var dict = new Dictionary<string, string>(args.Length, StringComparer.Ordinal);
            foreach (var (name, value) in args)
            {
                dict[name] = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
            }
            return NamedTokenRegex.Replace(text, match =>
            {
                string tokenName = match.Groups[1].Value;
                return dict.TryGetValue(tokenName, out string? val) ? val : match.Value;
            });
        }

        /// <summary>Canonical list of the 5 supported language codes.</summary>
        public static IReadOnlyList<string> SupportedLanguages => new[] { LangTw, LangCn, LangEn, LangJa, LangKo };

        /// <summary>
        /// Checks if an exact, non-empty translation exists for the given key in the specified language (bypassing fallback to zh-TW).
        /// </summary>
        public static bool HasExactTranslation(string key, string langCode)
        {
            string targetKey = NormalizeLanguageCode(langCode);
            return Translations.TryGetValue(targetKey, out var dict) &&
                   dict.Value.TryGetValue(key, out var val) &&
                   !string.IsNullOrWhiteSpace(val);
        }

        /// <summary>
        /// Returns all unique translation keys registered in any language dictionary.
        /// </summary>
        public static IReadOnlyCollection<string> GetAllKeys()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var dict in Translations.Values)
            {
                foreach (var k in dict.Value.Keys)
                {
                    keys.Add(k);
                }
            }
            return keys;
        }

        /// <summary>
        /// Analyzes translations for the specified keys (or all registered keys if null) across
        /// the given languages (or all supported languages if null), and returns a dictionary
        /// mapping each language to its list of missing keys.
        /// </summary>
        public static IReadOnlyDictionary<string, IReadOnlyList<string>> FindMissingTranslations(
            IEnumerable<string>? keysToCheck = null,
            IEnumerable<string>? languagesToCheck = null)
        {
            var langs = (languagesToCheck ?? SupportedLanguages).ToArray();
            var keys = (keysToCheck ?? GetAllKeys()).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();

            var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (string lang in langs)
            {
                List<string> missing = keys
                    .Where(key => !HasExactTranslation(key, lang))
                    .ToList();

                if (missing.Count > 0)
                {
                    result[lang] = missing;
                }
            }

            return result;
        }

        /// <summary>
        /// Formats a human-readable diagnosis report grouping missing keys by language.
        /// </summary>
        public static string FormatMissingReport(IReadOnlyDictionary<string, IReadOnlyList<string>> missing)
        {
            if (missing.Count == 0) return string.Empty;

            int total = 0;
            foreach (var list in missing.Values) total += list.Count;

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"Missing translations detected across languages (total missing: {total} in {missing.Count} language(s)):");

            foreach (var kvp in missing.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                sb.AppendLine();
                sb.AppendLine($"[{kvp.Key}] ({kvp.Value.Count} missing):");
                foreach (string key in kvp.Value)
                {
                    sb.AppendLine($"  - {key}");
                }
            }

            return sb.ToString().TrimEnd();
        }
    }
