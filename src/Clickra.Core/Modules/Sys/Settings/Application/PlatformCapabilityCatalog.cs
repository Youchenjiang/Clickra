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
    PendingVerification,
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
    public const string ReasonPendingVerificationKey = "ui_capability_pending_verification";

    /// <summary>All 18 primary actions displayed in the desktop action catalog.</summary>
    public static IReadOnlyList<string> AllCatalogCommands { get; } =
    [
        "compress-pdf",
        "merge-pdf",
        "split-pdf",
        "pdf2img",
        "translate-pdf",
        "decrypt-pdf",
        "print-pdf",
        "word2pdf",
        "excel2pdf",
        "ppt2pdf",
        "md2pdf",
        "md2word",
        "img2pdf",
        "img-merge",
        "img-stitch",
        "img-compress",
        "img-to-png",
        "batch-rename",
    ];

    private static readonly Dictionary<string, ActionAvailability> NonWindowsCapabilities = new(StringComparer.OrdinalIgnoreCase)
    {
        // Fully cross-platform actions (5) + split-pdf (core split works without thumbnails)
        ["merge-pdf"] = ActionAvailability.Available,
        ["decrypt-pdf"] = ActionAvailability.Available,
        ["translate-pdf"] = ActionAvailability.Available,
        ["md2pdf"] = ActionAvailability.Available,
        ["batch-rename"] = ActionAvailability.Available,
        ["split-pdf"] = ActionAvailability.Available,

        // Office conversions require LibreOffice on macOS/Linux (3)
        ["word2pdf"] = ActionAvailability.RequiresLibreOffice,
        ["excel2pdf"] = ActionAvailability.RequiresLibreOffice,
        ["ppt2pdf"] = ActionAvailability.RequiresLibreOffice,

        // Pending verification on non-Windows: marked pending until verified (2)
        ["compress-pdf"] = ActionAvailability.PendingVerification,
        ["md2word"] = ActionAvailability.PendingVerification,

        // Windows-only PDF rendering, printing, and imaging engines (7 + image variants)
        ["pdf2img"] = ActionAvailability.Unavailable,
        ["print-pdf"] = ActionAvailability.Unavailable,
        ["img2pdf"] = ActionAvailability.Unavailable,
        ["img-merge"] = ActionAvailability.Unavailable,
        ["img-stitch"] = ActionAvailability.Unavailable,
        ["img-compress"] = ActionAvailability.Unavailable,
        ["img-to-png"] = ActionAvailability.Unavailable,
        ["img-to-jpg"] = ActionAvailability.Unavailable,
        ["img-to-webp"] = ActionAvailability.Unavailable,
        ["img-to-gif"] = ActionAvailability.Unavailable,
        ["img-to-heic"] = ActionAvailability.Unavailable,
    };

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
        if (platform == DesktopPlatform.Windows)
            return new PlatformActionCapability(command, ActionAvailability.Available, null);

        if (!NonWindowsCapabilities.TryGetValue(command ?? string.Empty, out ActionAvailability availability))
            availability = ActionAvailability.Unavailable;

        string? reasonKey = availability switch
        {
            ActionAvailability.Available => null,
            ActionAvailability.RequiresLibreOffice => ReasonRequiresLibreOfficeKey,
            ActionAvailability.PendingVerification => ReasonPendingVerificationKey,
            _ => ReasonWindowsOnlyKey,
        };

        return new PlatformActionCapability(command ?? string.Empty, availability, reasonKey);
    }

    /// <summary>Returns whether a command is mapped in the non-Windows capability matrix.</summary>
    public static bool IsMapped(string command) =>
        !string.IsNullOrEmpty(command) && NonWindowsCapabilities.ContainsKey(command);
}
