using System;
using Clickra.Core.Modules.Sys.Settings.Application;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterPlatformCapabilityTests(TestRunner runner)
    {
        runner.Run("Platform capability catalog covers all 18 actions per OS", PlatformCapabilityTests.Run);
    }
}

internal static class PlatformCapabilityTests
{
    public static void Run()
    {
        Assert(PlatformCapabilityCatalog.AllCatalogCommands.Count == 18,
            $"Expected 18 catalog commands, got {PlatformCapabilityCatalog.AllCatalogCommands.Count}");

        foreach (string cmd in PlatformCapabilityCatalog.AllCatalogCommands)
        {
            Assert(PlatformCapabilityCatalog.IsMapped(cmd),
                $"Catalog command '{cmd}' must be mapped in PlatformCapabilityCatalog.");

            var winCap = PlatformCapabilityCatalog.GetCapability(cmd, DesktopPlatform.Windows);
            Assert(winCap.Availability == ActionAvailability.Available && winCap.ReasonKey is null,
                $"Windows must support '{cmd}' without a disabled reason.");
        }

        const string pdf2ImgPngCmd = "pdf2img-png";
        string[] availableUnix =
        [
            "merge-pdf",
            "decrypt-pdf",
            "translate-pdf",
            "md2pdf",
            "md2word",
            "batch-rename",
            "split-pdf",
            "compress-pdf",
            "img2pdf",
            "img-merge",
            "img-stitch",
            "img-compress",
            "img-to-png",
            "img-to-jpg",
            "img-to-webp",
            "pdf2img",
            pdf2ImgPngCmd,
            "pdf2img-jpg",
            "pdf2img-webp",
            "print-pdf",
        ];
        string[] libreOfficeUnix = ["word2pdf", "excel2pdf", "ppt2pdf"];
        string[] unavailableUnix =
        [
            "img-to-gif",
            "img-to-heic",
        ];

        foreach (DesktopPlatform unixPlatform in new[] { DesktopPlatform.MacOS, DesktopPlatform.Linux })
        {
            Assert(!PlatformCapabilityCatalog.IsInputExtensionSupported(".tiff", unixPlatform),
                $"{unixPlatform} must reject .tiff input.");
            Assert(!PlatformCapabilityCatalog.IsInputExtensionSupported(".heic", unixPlatform),
                $"{unixPlatform} must reject .heic input.");
            Assert(PlatformCapabilityCatalog.IsInputExtensionSupported(".png", unixPlatform),
                $"{unixPlatform} must allow .png input.");
            foreach (string cmd in availableUnix)
            {
                var cap = PlatformCapabilityCatalog.GetCapability(cmd, unixPlatform);
                Assert(cap.Availability == ActionAvailability.Available && cap.ReasonKey is null,
                    $"{unixPlatform} expected Available for '{cmd}', got {cap.Availability} ({cap.ReasonKey}).");
            }

            foreach (string cmd in libreOfficeUnix)
            {
                var cap = PlatformCapabilityCatalog.GetCapability(cmd, unixPlatform);
                Assert(cap.Availability == ActionAvailability.RequiresLibreOffice &&
                       cap.ReasonKey == PlatformCapabilityCatalog.ReasonRequiresLibreOfficeKey,
                    $"{unixPlatform} expected RequiresLibreOffice for '{cmd}', got {cap.Availability} ({cap.ReasonKey}).");
            }

            foreach (string cmd in unavailableUnix)
            {
                var cap = PlatformCapabilityCatalog.GetCapability(cmd, unixPlatform);
                Assert(cap.Availability == ActionAvailability.Unavailable &&
                       cap.ReasonKey == PlatformCapabilityCatalog.ReasonWindowsOnlyKey,
                    $"{unixPlatform} expected Unavailable for '{cmd}', got {cap.Availability} ({cap.ReasonKey}).");
            }

            var unmappedPdfImgCap = PlatformCapabilityCatalog.GetCapability("pdf2img-tiff", unixPlatform);
            Assert(unmappedPdfImgCap.Availability == ActionAvailability.Unavailable &&
                   unmappedPdfImgCap.ReasonKey == PlatformCapabilityCatalog.ReasonPdfImageFormatUnavailableKey,
                $"{unixPlatform} expected ReasonPdfImageFormatUnavailableKey for 'pdf2img-tiff'.");

            using (PlatformCapabilityCatalog.SetTestOverride(pdf2ImgPngCmd, unixPlatform, ActionAvailability.Unavailable))
            {
                var overridden = PlatformCapabilityCatalog.GetCapability(pdf2ImgPngCmd, unixPlatform);
                Assert(overridden.Availability == ActionAvailability.Unavailable &&
                       overridden.ReasonKey == PlatformCapabilityCatalog.ReasonPdfImageFormatUnavailableKey,
                    "Overridden capability must report Unavailable with ReasonPdfImageFormatUnavailableKey.");
            }
            var restored = PlatformCapabilityCatalog.GetCapability(pdf2ImgPngCmd, unixPlatform);
            Assert(restored.Availability == ActionAvailability.Available && restored.ReasonKey is null,
                "Restored capability must report Available after disposing override scope.");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
