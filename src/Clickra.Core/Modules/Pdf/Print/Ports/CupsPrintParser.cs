using System;
using System.Collections.Generic;

namespace Clickra.Core.Modules.Pdf.Print.Ports;

internal enum CupsFailureKind
{
    Offline,
    Rejected,
}

/// <summary>
/// Pure parsing and option-mapping helpers for CUPS CLI tools (<c>lpstat</c>, <c>lpoptions</c>, <c>lp</c>).
/// Separated from OS process invocation so all parsing logic can be unit-tested on any OS.
/// </summary>
internal static class CupsPrintParser
{
    private const string PaperLetter = "Letter";
    private const string PaperLegal = "Legal";
    private static readonly string[] DefaultFallbackPaperSizes = ["A4", PaperLetter, PaperLegal];

    public static IReadOnlyList<string> ParseInstalledPrinters(string? lpstatEOutput, string? lpstatAOutput)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(lpstatEOutput))
        {
            foreach (string rawLine in lpstatEOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                string name = rawLine.Trim();
                if (!string.IsNullOrEmpty(name) && IsValidPrinterName(name) && seen.Add(name))
                {
                    list.Add(name);
                }
            }
        }

        if (list.Count == 0 && !string.IsNullOrWhiteSpace(lpstatAOutput))
        {
            ParseLpstatAOutput(lpstatAOutput, list, seen);
        }

        return list;
    }

    private static void ParseLpstatAOutput(string lpstatAOutput, List<string> list, HashSet<string> seen)
    {
        foreach (string rawLine in lpstatAOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = rawLine.Trim();
            int spaceIdx = trimmed.IndexOf(' ');
            string name = spaceIdx > 0 ? trimmed[..spaceIdx] : trimmed;
            if (!string.IsNullOrEmpty(name) &&
                !name.Equals("lpstat:", StringComparison.OrdinalIgnoreCase) &&
                IsValidPrinterName(name) &&
                seen.Add(name))
            {
                list.Add(name);
            }
        }
    }

    public static string? ParseDefaultPrinter(string? lpstatDOutput)
    {
        if (string.IsNullOrWhiteSpace(lpstatDOutput))
        {
            return null;
        }

        foreach (string rawLine in lpstatDOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            const string prefix = "system default destination:";
            int idx = line.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                string candidate = line[(idx + prefix.Length)..].Trim();
                if (!string.IsNullOrEmpty(candidate) && IsValidPrinterName(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public static IReadOnlyList<string> ParseSupportedPaperSizes(string? lpoptionsLOutput)
    {
        if (string.IsNullOrWhiteSpace(lpoptionsLOutput))
        {
            return DefaultFallbackPaperSizes;
        }

        foreach (string rawLine in lpoptionsLOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (!line.StartsWith("PageSize/", StringComparison.OrdinalIgnoreCase) &&
                !line.StartsWith("media/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            int colonIdx = line.IndexOf(':');
            if (colonIdx < 0 || colonIdx + 1 >= line.Length)
            {
                continue;
            }

            string valuesPart = line[(colonIdx + 1)..];
            return ParsePageSizeTokens(valuesPart.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        return DefaultFallbackPaperSizes;
    }

    private static List<string> ParsePageSizeTokens(string[] tokens)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string rawToken in tokens)
        {
            string token = rawToken.TrimStart('*').Trim();
            if (string.IsNullOrEmpty(token) ||
                token.StartsWith("Custom.", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("custom_min", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("custom_max", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (seen.Add(token))
            {
                list.Add(token);
            }
        }

        return list;
    }

                string normalized = NormalizePaperDisplayName(token);
                if (seen.Add(normalized))
                {
                    list.Add(normalized);
                }
            }

            if (list.Count > 0)
            {
                return list;
            }
        }

        return DefaultFallbackPaperSizes;
    }

    public static bool ParseCanDuplex(string? lpoptionsLOutput)
    {
        if (string.IsNullOrWhiteSpace(lpoptionsLOutput))
        {
            return false;
        }

        foreach (string rawLine in lpoptionsLOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            if (!line.StartsWith("Duplex/", StringComparison.OrdinalIgnoreCase) &&
                !line.StartsWith("sides/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (line.Contains("DuplexNoTumble", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("DuplexTumble", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("two-sided", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static (bool IsOfflineOrPaused, string Reason) ParsePrinterState(string? lpstatPOutput)
    {
        if (string.IsNullOrWhiteSpace(lpstatPOutput))
        {
            return (false, string.Empty);
        }

        string text = lpstatPOutput.Trim();
        if (text.Contains("disabled", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("paused", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("offline", StringComparison.OrdinalIgnoreCase))
        {
            return (true, text);
        }

        return (false, text);
    }

    public static CupsFailureKind ClassifyLpFailure(int exitCode, string? stderr, string? stdout = null)
    {
        _ = exitCode;
        string combined = $"{stderr}\n{stdout}";
        if (combined.Contains("disabled", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("paused", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("offline", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("not responding", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("unable to connect", StringComparison.OrdinalIgnoreCase))
        {
            return CupsFailureKind.Offline;
        }

        return CupsFailureKind.Rejected;
    }

    public static string MapMediaOption(string? paperSize)
    {
        if (string.IsNullOrWhiteSpace(paperSize))
        {
            return "A4";
        }

        string s = paperSize.Trim();
        if (s.Contains("A3", StringComparison.OrdinalIgnoreCase)) return "A3";
        if (s.Contains("A4", StringComparison.OrdinalIgnoreCase)) return "A4";
        if (s.Contains("A5", StringComparison.OrdinalIgnoreCase)) return "A5";
        if (s.Contains("B4", StringComparison.OrdinalIgnoreCase)) return "B4";
        if (s.Contains("B5", StringComparison.OrdinalIgnoreCase)) return "B5";
        if (s.Contains("Tabloid", StringComparison.OrdinalIgnoreCase) || s.Contains("Ledger", StringComparison.OrdinalIgnoreCase)) return "Tabloid";
        if (s.Contains(PaperLegal, StringComparison.OrdinalIgnoreCase)) return PaperLegal;
        if (s.Contains(PaperLetter, StringComparison.OrdinalIgnoreCase)) return PaperLetter;
        if (s.Contains("Executive", StringComparison.OrdinalIgnoreCase)) return "Executive";
        return s;
    }

    private static string NormalizePaperDisplayName(string token)
    {
        if (token.Contains("a4", StringComparison.OrdinalIgnoreCase)) return "A4";
        if (token.Contains("a3", StringComparison.OrdinalIgnoreCase)) return "A3";
        if (token.Contains("a5", StringComparison.OrdinalIgnoreCase)) return "A5";
        if (token.Contains("b4", StringComparison.OrdinalIgnoreCase)) return "B4";
        if (token.Contains("b5", StringComparison.OrdinalIgnoreCase)) return "B5";
        if (token.Contains("letter", StringComparison.OrdinalIgnoreCase)) return PaperLetter;
        if (token.Contains("legal", StringComparison.OrdinalIgnoreCase)) return PaperLegal;
        if (token.Contains("tabloid", StringComparison.OrdinalIgnoreCase) || token.Contains("ledger", StringComparison.OrdinalIgnoreCase)) return "Tabloid";
        if (token.Contains("executive", StringComparison.OrdinalIgnoreCase)) return "Executive";
        return token;
    }

    /// <summary>
    /// Validates that a printer name conforms to CUPS destination naming rules (optionally supporting "printer/instance").
    /// Rejects whitespace, '/', '#', control characters, quotes, leading '-', or length outside [1, 127].
    /// Accepts other printable characters including '+', '@', '(', ')', '_', '.', and '-'.
    /// </summary>
    public static bool IsValidPrinterName(string? printerName)
    {
        if (string.IsNullOrWhiteSpace(printerName)) return false;
        string trimmed = printerName.Trim();
        if (trimmed.Length is < 1 or > 127) return false;

        string[] parts = trimmed.Split('/');
        if (parts.Length > 2) return false;

        foreach (string part in parts)
        {
            if (string.IsNullOrEmpty(part) || part.StartsWith('-'))
            {
                return false;
            }
            if (part.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '#' or '"' or '\''))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Validates that a paper size name matches the printer's supported media list or standard CUPS option constraints.
    /// </summary>
    public static bool IsValidPaperSize(string? paperSize, IReadOnlyList<string>? supportedSizes = null)
    {
        if (string.IsNullOrWhiteSpace(paperSize)) return false;
        string trimmed = paperSize.Trim();
        if (trimmed.StartsWith('-') || trimmed.Length > 64) return false;
        if (trimmed.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '#' or '"' or '\'' or ';' or '&' or '|' or '`' or '$'))
        {
            return false;
        }

        if (supportedSizes is { Count: > 0 })
        {
            string normalizedInput = NormalizePaperDisplayName(trimmed);
            return supportedSizes.Any(supported =>
                string.Equals(supported, trimmed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(NormalizePaperDisplayName(supported), normalizedInput, StringComparison.OrdinalIgnoreCase));
        }

        return true;
    }
}
