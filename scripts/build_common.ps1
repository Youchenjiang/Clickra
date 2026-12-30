# Shared helpers for Clickra MSIX build scripts.
# Dot-sourced by build_msix.ps1 and build_store.ps1
# so all build tracks keep a single copy of environment setup, build steps, and signing.
$ErrorActionPreference = "Stop"

# ------------------------------------------------------------------
# Shared build environment setup
# ------------------------------------------------------------------
$script:Root = Get-Location
$script:PackagingDir = "$($script:Root)/packaging/msix"
$script:LayoutDir = "$($script:PackagingDir)/Layout"
$script:PublishDir = "$($script:Root)/publish"
$script:WebpRuntimeFiles = @(
    "libsharpyuv.dll",
    "libwebp.dll",
    "libwebpdemux.dll",
    "libwebpmux.dll"
)
$script:TextRecognitionFile = "onnxruntime.dll"
$script:VcRuntimeFiles = @(
    "msvcp140.dll",
    "msvcp140_1.dll",
    "vcruntime140.dll",
    "vcruntime140_1.dll"
)
$script:ThirdPartyNoticesFile = "THIRD-PARTY-NOTICES.txt"

# ------------------------------------------------------------------
# Shared build functions
# ------------------------------------------------------------------

function Invoke-NativePublish {
    param(
        [string]$Project,
        [string]$OutputDir,
        [string]$ExtraArgs = ""
    )
    Write-Host "[Build] Publishing $Project..." -ForegroundColor Gray
    & dotnet publish $Project -c Release -r win-x64 -o $OutputDir --self-contained true $ExtraArgs
    Assert-NativeSuccess
}

function Invoke-LauncherPublish {
    param(
        [string]$OutputDir
    )
    Write-Host "[Build] Publishing ClickraLauncher (NativeAOT)..." -ForegroundColor Gray
    dotnet publish src/ClickraLauncher/ClickraLauncher.csproj -c Release -r win-x64 --self-contained true -o "$OutputDir"
    Assert-NativeSuccess
}
function Copy-IconAssets {
    param(
        [string]$PackagingDir,
        [string]$LayoutDir
    )
    $repoRoot = if ($script:Root) { $script:Root } else { Split-Path $PSScriptRoot -Parent }
    $iconDir = Join-Path $repoRoot "obj/icons"
    $appIco = Join-Path $iconDir "app.ico"
    $appPng = Join-Path $iconDir "app.png"
    $menuIcons = Get-ChildItem -Path $iconDir -Filter "menu-*.ico" -ErrorAction SilentlyContinue

    # Ensure icon assets are generated via IconGen if missing or incomplete
    if (-not (Test-Path $appIco) -or -not (Test-Path $appPng) -or ($null -eq $menuIcons) -or ($menuIcons.Count -lt 20)) {
        Write-Host "[Build] Compiling icon assets via IconGen..." -ForegroundColor Gray
        $iconGenProj = Join-Path $repoRoot "scripts/tools/IconGen/IconGen.csproj"
        & dotnet run --project "$iconGenProj"
        Assert-NativeSuccess
    }

    if (Test-Path "obj/icons/app.png") {
        Copy-Item "obj/icons/app.png" "$LayoutDir/app.png"
    }
    if (Test-Path "obj/icons/app.ico") {
        Copy-Item "obj/icons/app.ico" "$LayoutDir/"
    }
    if (Test-Path "obj/icons/menu-*.ico") {
        Copy-Item "obj/icons/menu-*.ico" "$LayoutDir/"
    }

    # Strict Fail-Fast Validation: package must never be assembled with missing icons
    if (-not (Test-Path "$LayoutDir/app.ico")) {
        throw "Packaging layout failure: app.ico is missing from '$LayoutDir'."
    }
    if (-not (Test-Path "$LayoutDir/app.png")) {
        throw "Packaging layout failure: app.png is missing from '$LayoutDir'."
    }
    $layoutMenuIcons = Get-ChildItem -Path $LayoutDir -Filter "menu-*.ico"
    if ($layoutMenuIcons.Count -lt 20) {
        throw "Packaging layout failure: Expected at least 20 menu-*.ico in '$LayoutDir', found $($layoutMenuIcons.Count)."
    }
    Write-Host "[Build] Icon assets successfully copied and verified in layout ($($layoutMenuIcons.Count) context menu icons)." -ForegroundColor Gray
}
function Remove-ForceDir {
    param([string]$Path, [switch]$TolerateLocks)
    if (Test-Path $Path) {
        $ea = if ($TolerateLocks) { 'SilentlyContinue' } else { 'Stop' }
        Remove-Item -Recurse -Force $Path -ErrorAction $ea
    }
}

function Clear-BuildArtifacts {
    param([string]$Root, [switch]$TolerateLocks)
    Remove-ForceDir "$Root/packaging/msix/Layout" -TolerateLocks:$TolerateLocks
    Remove-ForceDir "$Root/publish" -TolerateLocks:$TolerateLocks
    New-Item -ItemType Directory -Path "$Root/packaging/msix/Layout" -Force | Out-Null
}

function Copy-AssemblyLayout {
    param(
        [string]$Root,
        [string]$PackagingDir,
        [string]$LayoutDir,
        [string]$PublishDir,
        [string[]]$ExtraBinaries = @()
    )
    Copy-Item "$PackagingDir/AppxManifest.xml" "$LayoutDir/AppxManifest.xml"
    Copy-Item -Recurse "$PackagingDir/Assets" "$LayoutDir/"
    Copy-Item -Recurse "$PackagingDir/Strings" "$LayoutDir/"
    Copy-Item "$PublishDir/launcher/ClickraLauncher.exe" "$LayoutDir/"
    Copy-Item "$PublishDir/shell/ClickraShell.dll" "$LayoutDir/"
    if (Test-Path "$PublishDir/desktop/Clickra.Desktop.exe") {
        Copy-Item "$PublishDir/desktop/Clickra.Desktop.exe" "$LayoutDir/"
        Get-ChildItem "$PublishDir/desktop" -Filter "*.dll" | ForEach-Object {
            Copy-Item $_.FullName "$LayoutDir/"
        }
        if (Test-Path "$Root/src/Clickra.Desktop/Assets/Fonts/OFL.txt") {
            New-Item -ItemType Directory -Force -Path "$LayoutDir/Assets/Fonts" | Out-Null
            Copy-Item "$Root/src/Clickra.Desktop/Assets/Fonts/OFL.txt" "$LayoutDir/Assets/Fonts/OFL.txt"
        }
    }
    Get-VcRuntimeFiles | Copy-Item -Destination "$LayoutDir/"
    Copy-Item "$Root/$($script:ThirdPartyNoticesFile)" "$LayoutDir/"
    foreach ($bin in $ExtraBinaries) {
        Copy-Item "$PublishDir/$bin" "$LayoutDir/"
    }
    Copy-IconAssets -PackagingDir $PackagingDir -LayoutDir $LayoutDir
}

function Write-MsixSizeReport {
    param(
        [Parameter(Mandatory = $true)]
        [string]$MsixPath
    )
    if (-not (Test-Path $MsixPath)) { return }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $totalBytes = (Get-Item $MsixPath).Length
    $totalMb = [math]::Round($totalBytes / 1MB, 2)
    Write-Host "`n[Size] $MsixPath : $totalMb MB ($totalBytes bytes)" -ForegroundColor Cyan
    $zip = [System.IO.Compression.ZipFile]::OpenRead($MsixPath)
    try {
        $zip.Entries |
            Sort-Object CompressedLength -Descending |
            ForEach-Object {
                $compKb = [math]::Round($_.CompressedLength / 1KB, 1)
                $rawKb = [math]::Round($_.Length / 1KB, 1)
                Write-Host ("  {0,8:N1} KB compressed  ({1,8:N1} KB raw)  {2}" -f $compKb, $rawKb, $_.FullName) -ForegroundColor Gray
            }
    }
    finally {
        $zip.Dispose()
    }
}

function New-PriResources {
    param(
        [string]$LayoutDir
    )
    if (-not (Get-Command "makepri.exe" -ErrorAction SilentlyContinue)) {
        Add-WindowsSdkToolsToPath
    }
    if (-not (Get-Command "makepri.exe" -ErrorAction SilentlyContinue)) {
        throw "makepri.exe could not be found in PATH. Ensure Windows SDK is installed."
    }
    Write-Host "[Build] Generating resources.pri with makepri..." -ForegroundColor Gray
    $configFile = Join-Path $LayoutDir "priconfig.xml"
    & "makepri.exe" createconfig /cf "$configFile" /dq "en-US" /pv 10.0.0 /o
    Assert-NativeSuccess
    & "makepri.exe" new /pr "$LayoutDir" /cf "$configFile" /of (Join-Path $LayoutDir "resources.pri") /o
    Assert-NativeSuccess
    if (Test-Path $configFile) {
        Remove-Item $configFile -Force
    }
}

function Test-LayoutComplete {
    param([string]$LayoutDir)
    $required = @(
        "Clickra.Desktop.exe",
        "libSkiaSharp.dll",
        "av_libglesv2.dll",
        "libHarfBuzzSharp.dll",
        "ClickraLauncher.exe",
        "ClickraShell.dll",
        "AppxManifest.xml",
        "resources.pri",
        "app.ico",
        "app.png",
        $script:TextRecognitionFile,
        $script:ThirdPartyNoticesFile
    ) + $script:VcRuntimeFiles + $script:WebpRuntimeFiles
    $missing = $required | Where-Object { -not (Test-Path "$LayoutDir/$_") }
    if ($missing) {
        throw "Layout incomplete — missing required files: $($missing -join ', ')"
    }
    $menuIcons = Get-ChildItem -Path $LayoutDir -Filter "menu-*.ico" -ErrorAction SilentlyContinue
    if (($null -eq $menuIcons) -or ($menuIcons.Count -lt 20)) {
        throw "Layout incomplete — expected at least 20 menu-*.ico files in '$LayoutDir', found $(if ($menuIcons) { $menuIcons.Count } else { 0 })"
    }
    Write-Host "[Build] Layout verified — all required files and $($menuIcons.Count) menu icons present." -ForegroundColor Gray
}

function New-AndSignMsix {
    param(
        [string]$Root,
        [string]$PackagingDir,
        [string]$LayoutDir,
        [switch]$SkipSigning
    )
    New-PriResources -LayoutDir $LayoutDir
    Test-LayoutComplete -LayoutDir $LayoutDir
    Write-Host "[Build] Creating MSIX Package..." -ForegroundColor Gray
    $msixPath = "$Root/Clickra.msix"
    if (Test-Path $msixPath) { Remove-Item $msixPath }
    & "makeappx.exe" pack /d "$LayoutDir" /p $msixPath /o
    Assert-NativeSuccess

    if ($SkipSigning) {
        Write-Host "[Sign] Signing skipped for post-build production signing." -ForegroundColor Gray
        return $msixPath
    }

    Invoke-SignMsixPackage `
        -ManifestPath "$PackagingDir/AppxManifest.xml" `
        -MsixPath $msixPath `
        -PfxPath "$PackagingDir/ClickraDev.pfx" `
        -DevCertScriptPath "$PSScriptRoot/setup/create_dev_cert.ps1"
    return $msixPath
}

function Assert-NativeSuccess {
    if ($LASTEXITCODE -ne 0) {
        throw "Native command failed with exit code $LASTEXITCODE"
    }
}

# Add Windows SDK tools to PATH.
function Add-WindowsSdkToolsToPath {
    $kitsRoots = @(
        "C:\Program Files (x86)\Windows Kits\10\bin",
        "C:\Windows Kits\10\bin"
    )
    $foundSdk = $false
    foreach ($rootPath in $kitsRoots) {
        if (Test-Path $rootPath) {
            $sortedDirs = Get-ChildItem -Path $rootPath -Directory |
                          Where-Object { $_.Name -like "10.*" } |
                          Sort-Object { [version]$_.Name } -Descending

            foreach ($dir in $sortedDirs) {
                $candidatePath = Join-Path $dir.FullName "x64"
                if (Test-Path "$candidatePath\makepri.exe") {
                    $env:Path = "$candidatePath;$env:Path"
                    Write-Host "[SDK] Found Windows SDK: $candidatePath" -ForegroundColor Gray
                    $foundSdk = $true
                    break
                }
            }
        }
        if ($foundSdk) { break }
    }
    if (-not $foundSdk) {
        Write-Warning "[SDK] Could not locate Windows SDK tools path."
    }
}

# Ensure the Visual Studio Installer directory is on PATH so vcvarsall.bat can
# find vswhere.exe. When it is missing (e.g. building from Git Bash), the
# 'vswhere.exe not recognized' error text leaks into .NET NativeAOT's
# findvcvarsall.bat output and produces a broken link.exe command (MSB3073,
# exit code 123).
function Add-VsInstallerToPath {
    $pfx86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
    if ([string]::IsNullOrEmpty($pfx86)) { $pfx86 = 'C:\Program Files (x86)' }
    $vsInstallerDir = Join-Path $pfx86 'Microsoft Visual Studio\Installer'
    if ((Test-Path "$vsInstallerDir\vswhere.exe") -and ($env:Path -notlike "*$vsInstallerDir*")) {
        $env:Path = "$vsInstallerDir;$env:Path"
        Write-Host "[SDK] Added VS Installer to PATH for vswhere.exe" -ForegroundColor Gray
    }
}

# libwebp and ONNX Runtime need the Visual C++ runtime, which Windows does not include. Visual Studio
# has a copy that may be shipped next to a program.
function Get-VcRuntimeFiles {
    Add-VsInstallerToPath
    $candidates = & vswhere.exe -latest -products * -find "VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT\$($script:VcRuntimeFiles[0])"
    Assert-NativeSuccess
    $newest = $candidates |
        Where-Object { $_ } |
        ForEach-Object { Get-Item $_ } |
        Sort-Object { $_.VersionInfo.FileVersionRaw } -Descending |
        Select-Object -First 1
    if (-not $newest) {
        throw "Could not find the x64 $($script:VcRuntimeFiles[0]) in Visual Studio. Install the C++ workload."
    }
    return $script:VcRuntimeFiles | ForEach-Object { Join-Path $newest.DirectoryName $_ }
}

# Sign an MSIX package with the dev certificate, generating it when missing.
function Invoke-SignMsixPackage {
    param(
        [string]$ManifestPath,
        [string]$MsixPath,
        [string]$PfxPath,
        [string]$DevCertScriptPath
    )

    # Read publisher from AppxManifest.xml
    [xml]$manifest = Get-Content $ManifestPath
    $publisher = $manifest.Package.Identity.Publisher

    $cert = $null
    if (Test-Path $PfxPath) {
        try {
            $certObj = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($PfxPath, "1234")
            $pfxSubject = $certObj.Subject
            $certObj.Dispose()

            if ($pfxSubject -ne $publisher) {
                Write-Host "[Sign] PFX subject mismatch, regenerating certificate..." -ForegroundColor Yellow
                & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $DevCertScriptPath
                Assert-NativeSuccess
            }
        } catch {
            Write-Warning "[Sign] Failed to validate PFX: $_"
        }
    } else {
        $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object Subject -like "*$publisher*" | Select-Object -First 1
        if (-not $cert) {
            Write-Host "[Sign] No certificate found, generating..." -ForegroundColor Gray
            & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $DevCertScriptPath
            Assert-NativeSuccess
        }
    }

    if (Test-Path $PfxPath) {
        Write-Host "[Sign] Signing with PFX..." -ForegroundColor Gray
        & "signtool.exe" sign /fd SHA256 /a /f $PfxPath /p "1234" $MsixPath
        Assert-NativeSuccess
    } else {
        if ($cert) {
            Write-Host "[Sign] Signing with certificate from store..." -ForegroundColor Gray
            & "signtool.exe" sign /fd SHA256 /a /sha1 $cert.Thumbprint $MsixPath
            Assert-NativeSuccess
        } else {
            throw "[Sign] No certificate found after certificate generation. Refusing to produce an unsigned package."
        }
    }

    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot/verify_msix_signature.ps1" `
        -MsixPath $MsixPath `
        -AllowUntrustedDevelopmentCertificate
    Assert-NativeSuccess
}
