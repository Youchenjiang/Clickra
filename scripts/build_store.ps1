# Clickra Store Submission Build
# Produces Clickra_Main.msix containing Clickra.Desktop.exe (Avalonia NativeAOT),
# ClickraLauncher.exe, and ClickraShell.dll with no optional Fluent package.
$ErrorActionPreference = "Stop"
. "$PSScriptRoot/build_common.ps1"
$root = $script:Root; $packagingDir = $script:PackagingDir; $publishDir = $script:PublishDir

Add-WindowsSdkToolsToPath
Add-VsInstallerToPath

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host " Clickra Store Submission Build" -ForegroundColor Cyan
Write-Host " Main MSIX (Desktop NativeAOT)" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan

# 1. Clean
Write-Host "[1/4] Cleaning..." -ForegroundColor Gray
Clear-BuildArtifacts -Root $root

# 2. Build AOT binaries
Write-Host "[2/4] Building NativeAOT (Shell + Launcher + Desktop)..." -ForegroundColor Gray
Invoke-NativePublish "src/ClickraShell/ClickraShell.csproj" "$publishDir/shell"
Invoke-LauncherPublish -OutputDir "$publishDir/launcher"
& "$PSScriptRoot/build_desktop.ps1"

# 3. Assemble Main Layout
Write-Host "[3/4] Assembling Main layout..." -ForegroundColor Gray
$mainLayout = "$packagingDir/Layout/StoreMain"
if (Test-Path $mainLayout) { Remove-Item -Recurse -Force $mainLayout }
New-Item -ItemType Directory -Path $mainLayout -Force | Out-Null

Copy-AssemblyLayout -Root $root -PackagingDir $packagingDir -LayoutDir $mainLayout -PublishDir $publishDir
New-PriResources -LayoutDir $mainLayout
Test-LayoutComplete -LayoutDir $mainLayout

# 4. Package, Sign, and Enforce 50 MB Limit
Write-Host "[4/4] Creating and signing Main MSIX package..." -ForegroundColor Gray
$mainMsix = "$root/Clickra_Main.msix"
if (Test-Path $mainMsix) { Remove-Item $mainMsix }
& "makeappx.exe" pack /d "$mainLayout" /p $mainMsix /o
Assert-NativeSuccess

Invoke-SignMsixPackage `
    -ManifestPath "$mainLayout/AppxManifest.xml" `
    -MsixPath $mainMsix `
    -PfxPath "$packagingDir/ClickraDev.pfx" `
    -DevCertScriptPath "$PSScriptRoot/setup/create_dev_cert.ps1"

Write-MsixSizeReport -MsixPath $mainMsix

$maxBytes = 50 * 1MB
$actualBytes = (Get-Item $mainMsix).Length
$mainSizeMB = [math]::Round($actualBytes / 1MB, 2)
if ($actualBytes -gt $maxBytes) {
    throw "Main MSIX exceeds 50 MB limit: $mainSizeMB MB ($actualBytes bytes > $maxBytes bytes)"
}

Write-Host "`n========================================" -ForegroundColor Green
Write-Host " Store Build Complete!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host " Main MSIX: $mainMsix ($mainSizeMB MB, limit <= 50 MB)" -ForegroundColor White
Write-Host "   - ClickraLauncher.exe (entry point)" -ForegroundColor White
Write-Host "   - Clickra.Desktop.exe (Avalonia Desktop UI)" -ForegroundColor White
Write-Host "   - ClickraShell.dll (Explorer integration)" -ForegroundColor White
