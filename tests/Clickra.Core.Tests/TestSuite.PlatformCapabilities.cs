using System;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterPlatformCapabilityTests(TestRunner runner)
    {
        runner.Run("Platform capability catalog covers all 24 actions per OS", PlatformCapabilityTests.Run);
    }
}

internal static class PlatformCapabilityTests
{
    private const string Pdf2ImgPngCommand = "pdf2img-png";

    private static readonly string[] AvailableUnixCommands =
    [
        "merge-pdf",
        "decrypt-pdf",
        "translate-pdf",
        "md2pdf",
        "md2word",
        "word2md",
        "to-traditional",
        "to-simplified",
        "batch-rename",
        "split-pdf",
        "compress-pdf",
        "img2pdf",
        "img-merge",
        "img-stitch",
        "rotate-right",
        "rotate-left",
        "rotate-180",
        "flip-horizontal",
        "flip-vertical",
        "img-crop",
        "img-compress",
        "img-to-png",
        "img-to-jpg",
        "img-to-webp",
        "img-to-gif",
        "pdf2img",
        "pdf2pptx",
        "pdf2md",
        Pdf2ImgPngCommand,
        "pdf2img-jpg",
        "pdf2img-webp",
        "print-pdf",
    ];

    private static readonly string[] LibreOfficeUnixCommands = ["word2pdf", "excel2pdf", "ppt2pdf"];

    public static void Run()
    {
        AssertWindowsSupportsWholeCatalog();
        foreach (DesktopPlatform unixPlatform in new[] { DesktopPlatform.MacOS, DesktopPlatform.Linux })
        {
            AssertUnixInputExtensions(unixPlatform);
            AssertUnixCommands(unixPlatform);
            AssertUnixImageOutputLimits(unixPlatform);
            AssertOverrideScopeRestores(unixPlatform);
        }
    }

    private static void AssertWindowsSupportsWholeCatalog()
    {
        Assert(PlatformCapabilityCatalog.AllCatalogCommands.Count == 24,
            $"Expected 24 catalog commands, got {PlatformCapabilityCatalog.AllCatalogCommands.Count}");

        foreach (string cmd in PlatformCapabilityCatalog.AllCatalogCommands)
        {
            Assert(PlatformCapabilityCatalog.IsMapped(cmd),
                $"Catalog command '{cmd}' must be mapped in PlatformCapabilityCatalog.");

            var winCap = PlatformCapabilityCatalog.GetCapability(cmd, DesktopPlatform.Windows);
            Assert(winCap.Availability == ActionAvailability.Available && winCap.ReasonKey is null,
                $"Windows must support '{cmd}' without a disabled reason.");
        }
    }

    private static void AssertUnixInputExtensions(DesktopPlatform unixPlatform)
    {
        bool mac = unixPlatform == DesktopPlatform.MacOS;
        foreach (string extension in new[] { ".tif", ".TIFF", ".heic", ".HEIF", ".hif" })
            Assert(PlatformCapabilityCatalog.IsInputExtensionSupported(extension, unixPlatform) == mac,
                $"{unixPlatform} has incorrect support for {extension} input.");
        Assert(PlatformCapabilityCatalog.IsInputExtensionSupported(".png", unixPlatform),
            $"{unixPlatform} must allow .png input.");
    }

    private static void AssertUnixCommands(DesktopPlatform unixPlatform)
    {
        foreach (string cmd in AvailableUnixCommands)
        {
            var cap = PlatformCapabilityCatalog.GetCapability(cmd, unixPlatform);
            Assert(cap.Availability == ActionAvailability.Available && cap.ReasonKey is null,
                $"{unixPlatform} expected Available for '{cmd}', got {cap.Availability} ({cap.ReasonKey}).");
        }

        foreach (string cmd in LibreOfficeUnixCommands)
        {
            var cap = PlatformCapabilityCatalog.GetCapability(cmd, unixPlatform);
            Assert(cap.Availability == ActionAvailability.RequiresLibreOffice &&
                   cap.ReasonKey == PlatformCapabilityCatalog.ReasonRequiresLibreOfficeKey,
                $"{unixPlatform} expected RequiresLibreOffice for '{cmd}', got {cap.Availability} ({cap.ReasonKey}).");
        }
    }

    private static void AssertUnixImageOutputLimits(DesktopPlatform unixPlatform)
    {
        bool mac = unixPlatform == DesktopPlatform.MacOS;
        var heic = PlatformCapabilityCatalog.GetCapability("IMG-TO-HEIC", unixPlatform);
        Assert(heic.Availability == (mac ? ActionAvailability.Available : ActionAvailability.Unavailable) &&
               heic.ReasonKey == (mac ? null : PlatformCapabilityCatalog.ReasonWindowsOnlyKey),
            $"{unixPlatform} has incorrect HEIC output capability.");

        var unmappedPdfImgCap = PlatformCapabilityCatalog.GetCapability("pdf2img-tiff", unixPlatform);
        Assert(unmappedPdfImgCap.Availability == ActionAvailability.Unavailable &&
               unmappedPdfImgCap.ReasonKey == PlatformCapabilityCatalog.ReasonPdfImageFormatUnavailableKey,
            $"{unixPlatform} expected ReasonPdfImageFormatUnavailableKey for 'pdf2img-tiff'.");
    }

    private static void AssertOverrideScopeRestores(DesktopPlatform unixPlatform)
    {
        using (PlatformCapabilityCatalog.SetTestOverride(Pdf2ImgPngCommand, unixPlatform, ActionAvailability.Unavailable))
        {
            var overridden = PlatformCapabilityCatalog.GetCapability(Pdf2ImgPngCommand, unixPlatform);
            Assert(overridden.Availability == ActionAvailability.Unavailable &&
                   overridden.ReasonKey == PlatformCapabilityCatalog.ReasonPdfImageFormatUnavailableKey,
                "Overridden capability must report Unavailable with ReasonPdfImageFormatUnavailableKey.");
        }
        var restored = PlatformCapabilityCatalog.GetCapability(Pdf2ImgPngCommand, unixPlatform);
        Assert(restored.Availability == ActionAvailability.Available && restored.ReasonKey is null,
            "Restored capability must report Available after disposing override scope.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
