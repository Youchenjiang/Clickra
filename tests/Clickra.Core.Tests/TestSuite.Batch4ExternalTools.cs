using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterBatch4ExternalToolsTests(TestRunner runner)
    {
        runner.Run("Batch 4 tools: PowerShellHelper classifies COM, timeout, and ProgIDs", TestPowerShellHelperClassificationAndProgIds);
        runner.Run("Batch 4 tools: LibreOfficeHelper validates executable names and paths", TestLibreOfficeHelperPathsAndValidation);
        runner.Run("Batch 4 tools: LibreOfficeEngineInstaller validates paths, product codes, and SHA256", TestLibreOfficeEngineInstallerPureHelpers);
    }

    private static void TestPowerShellHelperClassificationAndProgIds()
    {
        Assert.Equal("Word.Application", PowerShellHelper.GetMicrosoftOfficeProgId("Word") ?? "");
        Assert.Equal("Excel.Application", PowerShellHelper.GetMicrosoftOfficeProgId("Excel") ?? "");
        Assert.Equal("PowerPoint.Application", PowerShellHelper.GetMicrosoftOfficeProgId("PowerPoint") ?? "");
        Assert.True(PowerShellHelper.GetMicrosoftOfficeProgId("unknown") is null, "Unknown appType must return null ProgID.");

        var comEx = new COMException("COM failure", unchecked((int)0x800706BA));
        Assert.True(PowerShellHelper.ShouldFallBackToLibreOffice("auto", "PowerPoint", CancellationToken.None),
            "Auto engine should allow LibreOffice fallback for PowerPoint when not cancelled.");
        Assert.True(!PowerShellHelper.ShouldFallBackToLibreOffice("microsoft", "PowerPoint", CancellationToken.None),
            "Strict microsoft engine must not fall back to LibreOffice.");
        using var cancelledCts = new CancellationTokenSource();
        cancelledCts.Cancel();
        Assert.True(!PowerShellHelper.ShouldFallBackToLibreOffice("auto", "PowerPoint", cancelledCts.Token),
            "Cancelled token must never fall back to LibreOffice.");
        Assert.True(PowerShellHelper.IsRecoverableMicrosoftOfficeFailure(new TimeoutException("timeout")),
            "TimeoutException should be treated as recoverable Office failure.");

        InvalidOperationException wrapped = PowerShellHelper.CreateOfficeInteropException(1, "boom", "ppt", "en-US");
        Assert.True(wrapped.Message.Length > 0, "CreateOfficeInteropException must produce a non-empty message.");
    }

    private static void TestLibreOfficeHelperPathsAndValidation()
    {
        Assert.True(LibreOfficeHelper.DefaultLibreOfficeExecutableName.Length > 0,
            "DefaultLibreOfficeExecutableName must be non-empty.");
        Assert.True(LibreOfficeHelper.CanConvert("Word") && LibreOfficeHelper.CanConvert("Excel") && LibreOfficeHelper.CanConvert("PowerPoint"),
            "LibreOfficeHelper must support Word, Excel, and PowerPoint.");
        Assert.True(!LibreOfficeHelper.CanConvert("unknown"), "Unknown appType must not be convertible.");

        Assert.True(!LibreOfficeHelper.LooksLikeLibreOfficeExecutable(@"C:\Windows\System32\notepad.exe"),
            "notepad.exe must not look like LibreOffice executable.");
        Assert.True(!LibreOfficeHelper.LooksLikeLibreOfficeExecutable(Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}", "soffice.exe")),
            "Non-existent soffice.exe must return false.");

        Assert.Equal("", LibreOfficeHelper.GetResolvedExecutablePath(removalPending: true, @"C:\Program Files\LibreOffice\program\soffice.exe"));
        Assert.True(!LibreOfficeHelper.TryResolveExecutable(Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}", "soffice.exe"), out _),
            "Missing LibreOffice path must fail TryResolveExecutable.");
    }

    private static void TestLibreOfficeEngineInstallerPureHelpers()
    {
        Assert.True(LibreOfficeEngineInstaller.BuiltInManifest.LibreOffice.Version.Length > 0, "BuiltInManifest must contain LibreOffice package.");
        Assert.True(LibreOfficeEngineInstaller.RecommendedPackage.Version.Length > 0, "RecommendedPackage must have a version.");

        Assert.True(LibreOfficeEngineInstaller.IsAsciiPath(@"C:\Clickra\Tools\LibreOffice"),
            "ASCII path must return true.");
        Assert.True(!LibreOfficeEngineInstaller.IsAsciiPath(@"C:\使用者\Clickra\LibreOffice"),
            "Non-ASCII path must return false.");

        Assert.True(LibreOfficeEngineInstaller.LooksLikeProductCode("{12345678-1234-1234-1234-1234567890AB}"),
            "GUID brace format must be recognized as MSI product code.");
        Assert.True(!LibreOfficeEngineInstaller.LooksLikeProductCode("not-a-product-code"),
            "Plain string must not be recognized as MSI product code.");

        Assert.True(LibreOfficeEngineInstaller.PathsReferToSameInstallation(
            @"C:\Program Files\LibreOffice\program\soffice.exe",
            @"C:\Program Files\LibreOffice\program\soffice.exe"),
            "Identical paths must refer to same installation.");

        Assert.Equal("{11111111-1111-1111-1111-111111111111}",
            LibreOfficeEngineInstaller.SelectUniqueProductCode(
                [new LibreOfficeRegistryProduct("{11111111-1111-1111-1111-111111111111}", "LibreOffice", @"C:\Program Files\LibreOffice")],
                [@"C:\Program Files\LibreOffice\program\soffice.exe"]) ?? "");
        Assert.True(LibreOfficeEngineInstaller.SelectUniqueProductCode(
            [
                new LibreOfficeRegistryProduct("a", "LibreOffice A", @"C:\A"),
                new LibreOfficeRegistryProduct("b", "LibreOffice B", @"C:\B")
            ],
            []) is null,
            "Multiple product codes must return null (ambiguous).");

        string tempFile = Path.Combine(Path.GetTempPath(), $"clickra_sha_{Guid.NewGuid():N}.bin");
        try
        {
            File.WriteAllText(tempFile, "clickra-sha-test");
            string sha = LibreOfficeEngineInstaller.ComputeSha256(tempFile);
            Assert.True(sha.Length == 64, "SHA256 hex digest must be 64 characters.");
            Assert.True(LibreOfficeEngineInstaller.VerifySha256(tempFile, sha), "VerifySha256 must pass for matching digest.");
            Assert.True(!LibreOfficeEngineInstaller.VerifySha256(tempFile, new string('0', 64)), "VerifySha256 must fail for mismatching digest.");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
