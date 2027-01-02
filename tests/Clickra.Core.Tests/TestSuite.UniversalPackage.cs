using System;
using System.IO;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string CoreProjectDir = "Clickra.Core";
    private const string ScriptsDir = "scripts";
    private const string CiWorkflow = "ci.yml";
    private const string ReleaseWorkflow = "release.yml";

    public static void RegisterUniversalPackageTests(TestRunner runner)
    {
        runner.RunGuard("Universal package: project contracts enforce multi-targeting and .NET tool specifications", () =>
        {
            string? root = FindRepoRoot();
            if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

            // 1. Verify Core project multi-targeting
            string coreProjPath = Path.Combine(root, "src", CoreProjectDir, "Clickra.Core.csproj");
            string coreProjText = File.ReadAllText(coreProjPath);

            Assert.True(coreProjText.Contains("<TargetFrameworks>net8.0;net8.0-windows10.0.19041.0</TargetFrameworks>", StringComparison.Ordinal),
                "Clickra.Core must multi-target net8.0 and net8.0-windows10.0.19041.0.");
            Assert.True(coreProjText.Contains("<EnableWindowsTargeting>true</EnableWindowsTargeting>", StringComparison.Ordinal),
                "Clickra.Core must enable Windows targeting for cross-platform restore.");
            Assert.True(coreProjText.Contains("<NoWarn>$(NoWarn);CA1416</NoWarn>", StringComparison.Ordinal),
                "Clickra.Core must suppress CA1416 on net8.0 for guarded platform calls.");

            // 2. Verify CLI project multi-targeting and .NET tool properties
            string cliProjPath = Path.Combine(root, "src", CliProjectDirectory, "Clickra.csproj");
            string cliProjText = File.ReadAllText(cliProjPath);

            Assert.True(cliProjText.Contains("<TargetFramework>net8.0</TargetFramework>", StringComparison.Ordinal),
                "Clickra.CLI must target universal net8.0 for tool packaging and standalone NativeAOT compilation.");
            int baseTfmIndex = cliProjText.IndexOf("<TargetFramework>net8.0</TargetFramework>", StringComparison.Ordinal);
            int winTfmIndex = cliProjText.IndexOf("<TargetFramework Condition=\"$(RuntimeIdentifier.StartsWith('win'))\">net8.0-windows10.0.19041.0</TargetFramework>", StringComparison.Ordinal);
            Assert.True(baseTfmIndex >= 0 && winTfmIndex > baseTfmIndex,
                "Clickra.CLI must declare the Windows TargetFramework override after the universal net8.0 target so MSBuild evaluates it correctly.");
            Assert.True(cliProjText.Contains("<PackAsTool>true</PackAsTool>", StringComparison.Ordinal),
                "Clickra.CLI must configure PackAsTool for net8.0 tool creation.");
            Assert.True(cliProjText.Contains("<ToolCommandName>clickra</ToolCommandName>", StringComparison.Ordinal),
                "Clickra.CLI must set ToolCommandName to clickra.");
            Assert.True(cliProjText.Contains("<PackageId>Clickra</PackageId>", StringComparison.Ordinal),
                "Clickra.CLI must set PackageId to Clickra.");
            Assert.True(cliProjText.Contains("<PackageLicenseExpression>MIT</PackageLicenseExpression>", StringComparison.Ordinal),
                "Clickra.CLI must specify MIT license expression for universal distribution.");
            Assert.True(cliProjText.Contains("<PackageReadmeFile>README.md</PackageReadmeFile>", StringComparison.Ordinal),
                "Clickra.CLI must bundle README.md as package documentation.");

            // 3. Verify Directory.Build.targets icongen guard
            string targetsPath = Path.Combine(root, "Directory.Build.targets");
            string targetsText = File.ReadAllText(targetsPath);
            Assert.True(targetsText.Contains("IsOSPlatform('windows')", StringComparison.Ordinal) &&
                        targetsText.Contains("!Exists", StringComparison.Ordinal),
                "Directory.Build.targets must guard icon generation to prevent concurrent build collisions.");
        });

        runner.RunGuard("Universal package: CI and release workflows declare multi-platform NativeAOT and package targets", () =>
        {
            // 1. Verify CI workflow cross-platform jobs
            string ciText = ReadWorkflow(CiWorkflow);

            Assert.True(ciText.Contains("cross-platform:", StringComparison.Ordinal),
                "ci.yml must define a cross-platform matrix job.");
            Assert.True(ciText.Contains("linux-x64", StringComparison.Ordinal) &&
                        ciText.Contains("osx-arm64", StringComparison.Ordinal),
                "ci.yml must validate NativeAOT builds for linux-x64 and osx-arm64.");
            Assert.True(ciText.Contains("Pack .NET Global Tool", StringComparison.Ordinal),
                "ci.yml must validate .NET tool packaging.");
            Assert.True(ciText.Contains("needs: [build-components, cross-platform]", StringComparison.Ordinal),
                "ci.yml build gate must require both component builds and cross-platform verification.");
            Assert.True(ciText.Contains("Build Clickra.Desktop (Windows target)", StringComparison.Ordinal) &&
                        ciText.Contains("dotnet build \"${{ matrix.project }}\" -c Release -f net8.0-windows10.0.19041.0 -r win-x64", StringComparison.Ordinal),
                "ci.yml must validate Clickra.Desktop build with Windows target (-r win-x64).");

            // 2. Verify Release workflow distribution channels
            string releaseText = ReadWorkflow(ReleaseWorkflow);

            Assert.True(releaseText.Contains("cross-cli-publish:", StringComparison.Ordinal),
                "release.yml must publish cross-platform NativeAOT CLI binaries.");
            Assert.True(releaseText.Contains("pack-tool:", StringComparison.Ordinal),
                "release.yml must pack .NET global tool package.");
            Assert.True(releaseText.Contains("clickra-cli-linux-x64.tar.gz", StringComparison.Ordinal) &&
                        releaseText.Contains("clickra-cli-osx-arm64.tar.gz", StringComparison.Ordinal) &&
                        releaseText.Contains("clickra-cli-win-x64.zip", StringComparison.Ordinal),
                "release.yml must attach multi-platform NativeAOT archives to GitHub Release Assets.");
            Assert.True(releaseText.Contains("nuget.pkg.github.com", StringComparison.Ordinal),
                "release.yml must publish NuGet package to GitHub Packages.");
            Assert.True(releaseText.Contains("uses: ./.github/workflows/publish-dotnet-tool.yml", StringComparison.Ordinal),
                "release.yml must publish the .NET tool to nuget.org.");

            // The step that checks the published assets reads them from the folder the archives were downloaded to.
            int downloaded = releaseText.Split("path: release-assets").Length - 1;
            Assert.True(releaseText.Contains("--expected-assets-dir release-assets", StringComparison.Ordinal) && downloaded > 0,
                "release.yml must check the published assets against the downloaded archives.");
            Assert.Equal(downloaded, releaseText.Split(" release-assets/clickra-").Length - 1);
        });

        runner.RunGuard("Universal package: macOS and Linux desktop downloads are a dmg and an AppImage",
            TestUnixDesktopPackages);

        runner.RunGuard("Universal package: Linux downloads are built for the oldest supported system",
            TestLinuxBuildsUseThePinnedImage);

        runner.RunGuard("Universal package: the Windows CLI archive is tested with every file it needs",
            TestWindowsCliArchive);
        runner.RunGuard("Universal package: Windows packages bring the Visual C++ runtime that WebP needs",
            TestPackagesBringTheVisualCppRuntime);

        runner.RunGuard("Universal package: the .NET tool can be republished without touching the Release or the Store",
            TestToolPackageCanBeRepublishedAlone);

        runner.RunGuard("Universal package: every .NET tool package has the Windows build and the right license", () =>
        {
            string project = ReadRepoFile("src", "Clickra.CLI", "Clickra.csproj");
            Assert.True(project.Contains("<PackageLicenseExpression>Apache-2.0<", StringComparison.Ordinal),
                "The package must name the license of the repository.");
            foreach (string name in new[] { CiWorkflow, ReleaseWorkflow, "publish-dotnet-tool.yml" })
            {
                string workflow = ReadWorkflow(name);
                Assert.True(workflow.Contains("bash scripts/pack_dotnet_tool.sh", StringComparison.Ordinal) &&
                            !workflow.Contains("dotnet pack ", StringComparison.Ordinal),
                    $"{name} must pack the tool with pack_dotnet_tool.sh, which adds the Windows build.");
            }
        });

        runner.RunGuard("Universal package: platform preprocessor guards isolate Windows-specific rendering and WIC APIs", () =>
        {
            string? root = FindRepoRoot();
            if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

            string wicPath = Path.Combine(root, "src", CoreProjectDir, "Modules", "Img", "Shared", "Infrastructure", "WicImageHelper.cs");
            string wicText = File.ReadAllText(wicPath);
            Assert.True(wicText.Contains("#if WINDOWS", StringComparison.Ordinal) &&
                        wicText.Contains("Windows.Graphics.Imaging", StringComparison.Ordinal),
                "WicImageHelper must enclose WinRT WIC namespaces and codecs in #if WINDOWS.");

            string winPdfRendererPath = Path.Combine(root, "src", CoreProjectDir, "Rendering", "WindowsPdfPageRenderer.cs");
            string winPdfRendererText = File.ReadAllText(winPdfRendererPath);
            Assert.True(winPdfRendererText.Contains("#if WINDOWS", StringComparison.Ordinal) &&
                        winPdfRendererText.Contains("Windows.Data.Pdf.PdfDocument", StringComparison.Ordinal),
                "WindowsPdfPageRenderer must enclose Windows.Data.Pdf in #if WINDOWS.");

            string pdfThumbPath = Path.Combine(root, "src", CoreProjectDir, "Rendering", "PdfPageThumbnailRenderer.cs");
            string pdfThumbText = File.ReadAllText(pdfThumbPath);
            Assert.False(pdfThumbText.Contains("Windows.Data.Pdf", StringComparison.Ordinal),
                "PdfPageThumbnailRenderer must delegate through IPdfPageRenderer without direct Windows.Data.Pdf calls.");

            string pdfToImgPath = Path.Combine(root, "src", CoreProjectDir, "Modules", "Pdf", "ToImage", "Processing", "PdfToImageProcessor.cs");
            string pdfToImgText = File.ReadAllText(pdfToImgPath);
            Assert.False(pdfToImgText.Contains("Windows.Data.Pdf", StringComparison.Ordinal),
                "PdfToImageProcessor must delegate through IPdfPageRenderer without direct Windows.Data.Pdf calls.");
        });
    }

    private static string ReadRepoFile(params string[] parts)
    {
        string root = FindRepoRoot() ?? throw new TestSkippedException(RepositoryRootMissingMessage);
        return File.ReadAllText(Path.Combine([root, .. parts]));
    }

    private static string ReadWorkflow(string name) => ReadRepoFile(".github", "workflows", name);

    private static void TestUnixDesktopPackages()
    {
        string release = ReadWorkflow(ReleaseWorkflow);
        string script = ReadRepoFile(ScriptsDir, "package_unix_desktop.sh");

        foreach (string package in new[]
                 {
                     "clickra-desktop-osx-arm64.dmg", "clickra-desktop-osx-x64.dmg",
                     "clickra-desktop-linux-x64.AppImage", "clickra-desktop-linux-arm64.AppImage",
                 })
        {
            Assert.True(release.Contains($"package: {package}", StringComparison.Ordinal), $"release.yml must build {package}.");
            Assert.True(release.Contains($" release-assets/{package}", StringComparison.Ordinal), $"release.yml must publish {package}.");
        }

        Assert.True(script.Contains("ln -s /Applications", StringComparison.Ordinal),
            "The disk image must hold a link to Applications, so installing is one drag.");
        Assert.True(script.Contains("sha256sum --check", StringComparison.Ordinal) &&
                    script.Contains("releases/download/$APPIMAGE_RUNTIME_VERSION/", StringComparison.Ordinal),
            "The AppImage runtime must come from a pinned version and match its checksum.");
    }

    private static void TestLinuxBuildsUseThePinnedImage()
    {
        foreach (string workflow in new[] { CiWorkflow, ReleaseWorkflow })
        {
            string[] lines = ReadWorkflow(workflow).ReplaceLineEndings("\n").Split('\n');
            int packaged = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                // The PDFium probe lists the system first and packages nothing.
                if (lines[i].Trim() != "rid: linux-x64" || lines[i - 1].TrimStart().StartsWith("- os:", StringComparison.Ordinal)) continue;
                string legText = string.Join('\n', lines[Math.Max(0, i - 3)..i]);
                Assert.True(legText.Contains("os: ubuntu-24.04", StringComparison.Ordinal),
                    $"{workflow} line {i + 1}: a Linux download must be built on ubuntu-24.04, or it needs a newer glibc than users have.");
                packaged++;
            }

            Assert.Equal(2, packaged);
        }

        foreach (string script in new[] { "package_unix_cli.sh", "package_unix_desktop.sh" })
        {
            Assert.True(ReadRepoFile(ScriptsDir, script).Contains("check_glibc_floor.sh", StringComparison.Ordinal),
                $"{script} must check which glibc the binaries need.");
        }
    }

    private static void TestWindowsCliArchive()
    {
        const string PackageScript = "scripts/package_windows_cli.ps1";
        string ci = ReadWorkflow(CiWorkflow);
        string script = ReadRepoFile(ScriptsDir, "package_windows_cli.ps1");

        Assert.True(ReadWorkflow(ReleaseWorkflow).Contains(PackageScript, StringComparison.Ordinal) &&
                    ci.Contains(PackageScript, StringComparison.Ordinal),
            "CI and the release must build the Windows CLI archive with the same script.");
        Assert.True(ci.Contains("verify_cli_parity.py --cli tmp/win-cli-extracted/Clickra.exe", StringComparison.Ordinal),
            "CI must run the Windows checks from the extracted archive, not from the publish folder.");
        Assert.True(script.Contains("$script:WebpRuntimeFiles", StringComparison.Ordinal) &&
                    script.Contains("$script:VcRuntimeFiles", StringComparison.Ordinal),
            "The Windows CLI archive must hold libwebp and the Visual C++ runtime.");
    }

    private static void TestPackagesBringTheVisualCppRuntime()
    {
        string buildCommon = ReadRepoFile(ScriptsDir, "build_common.ps1");
        string layout = FunctionBody(buildCommon, "Copy-AssemblyLayout");
        string check = FunctionBody(buildCommon, "Test-LayoutComplete");
        Assert.True(layout.Contains("Get-VcRuntimeFiles | Copy-Item", StringComparison.Ordinal),
            "The Store package must hold the Visual C++ runtime, or WebP and text recognition do not work on a clean Windows.");
        Assert.True(check.Contains("$script:VcRuntimeFiles", StringComparison.Ordinal),
            "A package without the Visual C++ runtime must not be built.");

        const string ImportCheck = "check_windows_imports.py";
        string ci = ReadWorkflow(CiWorkflow);
        Assert.True(ci.Contains($"{ImportCheck} publish/ci/desktop", StringComparison.Ordinal) &&
                    ci.Contains($"{ImportCheck} tmp/win-cli-extracted", StringComparison.Ordinal),
            "CI must check that the Windows files need nothing that a clean Windows does not have.");
        Assert.True(ReadWorkflow(ReleaseWorkflow).Contains($"{ImportCheck} $script:LayoutDir", StringComparison.Ordinal),
            "The release must check the files that go into the Store package.");
    }

    private static string FunctionBody(string script, string name)
    {
        int start = script.IndexOf($"function {name} ", StringComparison.Ordinal);
        Assert.True(start >= 0, $"{name} must exist.");
        int next = script.IndexOf("\nfunction ", start + 1, StringComparison.Ordinal);
        return next < 0 ? script[start..] : script[start..next];
    }

    private static void TestToolPackageCanBeRepublishedAlone()
    {
        string workflow = ReadWorkflow("publish-dotnet-tool.yml");

        Assert.True(workflow.Contains("ref: refs/tags/${{ inputs.tag }}", StringComparison.Ordinal),
            "The package must be built from the release tag.");
        Assert.True(workflow.Contains("--skip-duplicate", StringComparison.Ordinal),
            "Publishing a version that is already there must change nothing.");
        Assert.True(workflow.Contains("id-token: write", StringComparison.Ordinal) && !workflow.Contains("secrets.NUGET", StringComparison.Ordinal),
            "nuget.org must trust the workflow itself, without a stored key.");
        foreach (string forbidden in new[] { "contents: write", "gh release", "publish_store", "STORE_", "push:" })
            Assert.False(workflow.Contains(forbidden, StringComparison.Ordinal), $"publish-dotnet-tool.yml must not contain '{forbidden}'.");
    }
}
