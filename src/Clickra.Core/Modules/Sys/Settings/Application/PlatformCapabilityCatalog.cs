using System;
using System.Collections.Generic;

namespace Clickra.Core.Modules.Sys.Settings.Application;

/// <summary>Target desktop operating system family for capability lookup.</summary>
public enum DesktopPlatform
{
    Windows,
    MacOS,
    Linux,
    Other,
}

/// <summary>Execution availability of a conversion action on a given platform.</summary>
public enum ActionAvailability
{
    Available,
    RequiresLibreOffice,
    Unavailable,
}

/// <summary>Capability classification and localization reason key for one action on one platform.</summary>
public sealed record PlatformActionCapability(
    string Command,
    ActionAvailability Availability,
    string? ReasonKey);

/// <summary>
/// Declarative capability matrix mapping each desktop conversion action and platform
/// to its availability and localized reason key when disabled.
/// </summary>
public static class PlatformCapabilityCatalog
{
    public const string ReasonWindowsOnlyKey = "ui_capability_windows_only";
    public const string ReasonRequiresLibreOfficeKey = "ui_capability_requires_libreoffice";
    public const string ReasonPdfImageFormatUnavailableKey = "ui_capability_pdf_image_format_unavailable";

    /// <summary>All 24 primary actions displayed in the desktop action catalog.</summary>
    public static IReadOnlyList<string> AllCatalogCommands { get; } =
    [
        "compress-pdf",
        "merge-pdf",
        "split-pdf",
        "pdf2img",
        "pdf2pptx",
        "pdf2md",
        "translate-pdf",
        "decrypt-pdf",
        "print-pdf",
        "word2pdf",
        "excel2pdf",
        "ppt2pdf",
        "md2pdf",
        "md2word",
        "word2md",
        "to-traditional",
        "img2pdf",
        "img-merge",
        "img-stitch",
        "rotate-right",
        "img-crop",
        "img-compress",
        "img-to-png",
        "batch-rename",
    ];

    private static readonly HashSet<string> NonWindowsUnsupportedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".tif",
        ".tiff",
        ".heic",
        ".heif",
        ".hif",
    };

    private static readonly Dictionary<string, ActionAvailability> NonWindowsCapabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        // Cross-platform actions (23) + 3 image format outputs (PNG, JPG, WebP)
        ["merge-pdf"] = ActionAvailability.Available,
        ["decrypt-pdf"] = ActionAvailability.Available,
        ["translate-pdf"] = ActionAvailability.Available,
        ["md2pdf"] = ActionAvailability.Available,
        ["md2word"] = ActionAvailability.Available,
        ["word2md"] = ActionAvailability.Available,
        ["to-traditional"] = ActionAvailability.Available,
        ["to-simplified"] = ActionAvailability.Available,
        ["batch-rename"] = ActionAvailability.Available,
        ["split-pdf"] = ActionAvailability.Available,
        ["compress-pdf"] = ActionAvailability.Available,
        ["img2pdf"] = ActionAvailability.Available,
        ["img-merge"] = ActionAvailability.Available,
        ["img-stitch"] = ActionAvailability.Available,
        ["rotate-right"] = ActionAvailability.Available,
        ["rotate-left"] = ActionAvailability.Available,
        ["rotate-180"] = ActionAvailability.Available,
        ["flip-horizontal"] = ActionAvailability.Available,
        ["flip-vertical"] = ActionAvailability.Available,
        ["img-crop"] = ActionAvailability.Available,
        ["img-compress"] = ActionAvailability.Available,
        ["img-to-png"] = ActionAvailability.Available,
        ["img-to-jpg"] = ActionAvailability.Available,
        ["img-to-webp"] = ActionAvailability.Available,
        ["pdf2img"] = ActionAvailability.Available,
        ["pdf2img-png"] = ActionAvailability.Available,
        ["pdf2img-jpg"] = ActionAvailability.Available,
        ["pdf2img-webp"] = ActionAvailability.Available,
        ["pdf2pptx"] = ActionAvailability.Available,
        ["pdf2md"] = ActionAvailability.Available,
        ["print-pdf"] = ActionAvailability.Available,

        // Office conversions require LibreOffice on macOS/Linux (3)
        ["word2pdf"] = ActionAvailability.RequiresLibreOffice,
        ["excel2pdf"] = ActionAvailability.RequiresLibreOffice,
        ["ppt2pdf"] = ActionAvailability.RequiresLibreOffice,

        // Cross-platform GIF encoding; HEIC is enabled separately on macOS.
        ["img-to-gif"] = ActionAvailability.Available,
        ["img-to-heic"] = ActionAvailability.Unavailable,
    };

    private static readonly Dictionary<(string Command, DesktopPlatform Platform), PlatformActionCapability> TestOverrides = new();
    private static readonly object OverrideLock = new();

    /// <summary>Allows tests to temporarily override capability lookups for specific commands.</summary>
    public static IDisposable SetTestOverride(string command, DesktopPlatform platform, ActionAvailability availability, string? reasonKey = null)
    {
        var key = (command ?? string.Empty, platform);
        var cap = new PlatformActionCapability(command ?? string.Empty, availability, reasonKey ?? (availability switch
        {
            ActionAvailability.Available => null,
            ActionAvailability.RequiresLibreOffice => ReasonRequiresLibreOfficeKey,
            _ => command?.StartsWith("pdf2img-", StringComparison.OrdinalIgnoreCase) == true
                ? ReasonPdfImageFormatUnavailableKey
                : ReasonWindowsOnlyKey,
        }));

        lock (OverrideLock)
        {
            TestOverrides[key] = cap;
        }

        return new OverrideScope(key);
    }

    private sealed class OverrideScope((string Command, DesktopPlatform Platform) key) : IDisposable
    {
        public void Dispose()
        {
            lock (OverrideLock)
            {
                TestOverrides.Remove(key);
            }
        }
    }

    /// <summary>Returns the current host OS as a <see cref="DesktopPlatform"/> value.</summary>
    public static DesktopPlatform GetCurrentPlatform()
    {
        if (OperatingSystem.IsWindows()) return DesktopPlatform.Windows;
        if (OperatingSystem.IsMacOS()) return DesktopPlatform.MacOS;
        if (OperatingSystem.IsLinux()) return DesktopPlatform.Linux;
        return DesktopPlatform.Other;
    }

    /// <summary>Looks up the capability of <paramref name="command"/> on <paramref name="platform"/>.</summary>
    public static PlatformActionCapability GetCapability(string command, DesktopPlatform platform)
    {
        lock (OverrideLock)
        {
            if (TestOverrides.TryGetValue((command ?? string.Empty, platform), out var overridden))
            {
                return overridden;
            }
        }

        if (platform == DesktopPlatform.Windows)
            return new PlatformActionCapability(command ?? string.Empty, ActionAvailability.Available, null);

        if (platform == DesktopPlatform.MacOS && string.Equals(command, "img-to-heic", StringComparison.OrdinalIgnoreCase))
        {
            bool available = CanUseMacImageIo(encode: true, tiff: false);
            return new PlatformActionCapability(command ?? string.Empty, available ? ActionAvailability.Available : ActionAvailability.Unavailable,
                available ? null : ReasonPdfImageFormatUnavailableKey);
        }

        if (!NonWindowsCapabilities.TryGetValue(command ?? string.Empty, out ActionAvailability availability))
            availability = ActionAvailability.Unavailable;

        string? reasonKey = availability switch
        {
            ActionAvailability.Available => null,
            ActionAvailability.RequiresLibreOffice => ReasonRequiresLibreOfficeKey,
            _ => command?.StartsWith("pdf2img-", StringComparison.OrdinalIgnoreCase) == true
                ? ReasonPdfImageFormatUnavailableKey
                : ReasonWindowsOnlyKey,
        };

        return new PlatformActionCapability(command ?? string.Empty, availability, reasonKey);
    }

    /// <summary>Returns whether a command is mapped in the non-Windows capability matrix.</summary>
    public static bool IsMapped(string command) =>
        !string.IsNullOrEmpty(command) && NonWindowsCapabilities.ContainsKey(command);

    /// <summary>
    /// Returns whether <paramref name="extension"/> is supported as an input on <paramref name="platform"/>.
    /// Linux cannot decode TIFF or HEIC/HEIF; macOS uses ImageIO when available.
    /// </summary>
    public static bool IsInputExtensionSupported(string? extension, DesktopPlatform platform)
    {
        if (platform == DesktopPlatform.Windows || string.IsNullOrEmpty(extension)
            || !NonWindowsUnsupportedImageExtensions.Contains(extension))
            return true;

        return platform == DesktopPlatform.MacOS && CanUseMacImageIo(encode: false,
            tiff: extension.Equals(".tif", StringComparison.OrdinalIgnoreCase) || extension.Equals(".tiff", StringComparison.OrdinalIgnoreCase));
    }

    private static bool CanUseMacImageIo(bool encode, bool tiff)
    {
        // A foreign-platform lookup describes the platform contract; on macOS probe the actual codec.
        if (!OperatingSystem.IsMacOS()) return true;
#if !WINDOWS
        if (encode) return Clickra.Core.Rendering.MacImageIoInterop.CanEncodeHeic();
        return tiff ? Clickra.Core.Rendering.MacImageIoInterop.CanDecodeUti(Clickra.Core.Rendering.MacImageIoInterop.UtiTiff)
            : Clickra.Core.Rendering.MacImageIoInterop.CanDecodeHeic();
#else
        return false;
#endif
    }
}
