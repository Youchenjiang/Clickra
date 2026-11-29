# Clickra Store Submission Build
# Produces two MSIX files ready for Microsoft Store upload:
#   1. Clickra_Main.msix    — NativeAOT with bundled image codec runtime
#   2. Clickra_Fluent.msix   — WinUI 3 optional, carries Windows App Runtime
#
# Both packages share the same Publisher and are designed for related-set deployment.
$ErrorActionPreference = "Stop"
. "$PSScriptRoot/build_common.ps1"
$root = $script:Root; $packagingDir = $script:PackagingDir; $publishDir = $script:PublishDir

Add-WindowsSdkToolsToPath
Add-VsInstallerToPath

Write-Host "`n========================================" -ForegroundColor Cyan
Write-Host " Clickra Store Submission Build" -ForegroundColor Cyan
Write-Host " Main (AOT) + Optional (Fluent)" -ForegroundColor Cyan
Write-Host "========================================`n" -ForegroundColor Cyan

# 1. Clean
Write-Host "[1/6] Cleaning..." -ForegroundColor Gray
Clear-BuildArtifacts -Root $root

# 2. Build AOT binaries
Write-Host "[2/6] Building NativeAOT (CLI + Shell + Launcher + Desktop)..." -ForegroundColor Gray
Invoke-NativePublish "src/Clickra.CLI/Clickra.csproj" "$publishDir/cli"
Invoke-NativePublish "src/ClickraShell/ClickraShell.csproj" "$publishDir/shell"
Invoke-LauncherPublish -OutputDir "$publishDir/launcher"
& "$PSScriptRoot/build_desktop.ps1"

# 3. Build Fluent
Write-Host "[3/6] Building Fluent GUI (framework-dependent)..." -ForegroundColor Gray
Invoke-NativePublish "src/Clickra.Fluent/Clickra.Fluent.csproj" "$publishDir/fluent"

# 4. Assemble Main Layout (AOT only)
Write-Host "[4/6] Assembling Main layout..." -ForegroundColor Gray
$mainLayout = "$packagingDir/Layout/StoreMain"
if (Test-Path $mainLayout) { Remove-Item -Recurse -Force $mainLayout }
New-Item -ItemType Directory -Path $mainLayout -Force | Out-Null

Copy-Item "$packagingDir/AppxManifest.xml" "$mainLayout/AppxManifest.xml"
Copy-Item -Recurse "$packagingDir/Assets" "$mainLayout/"
Copy-Item -Recurse "$packagingDir/Strings" "$mainLayout/"
Copy-Item "$publishDir/cli/Clickra.exe" "$mainLayout/"
foreach ($runtimeFile in $script:WebpRuntimeFiles) {
    Copy-Item "$publishDir/cli/$runtimeFile" "$mainLayout/"
}
Copy-Item "$publishDir/launcher/ClickraLauncher.exe" "$mainLayout/"
Copy-Item "$publishDir/shell/ClickraShell.dll" "$mainLayout/"
Copy-Item "$publishDir/desktop/Clickra.Desktop.exe" "$mainLayout/"
Get-ChildItem "$publishDir/desktop" -Filter "*.dll" | ForEach-Object {
    Copy-Item $_.FullName "$mainLayout/"
}
if (Test-Path "$root/src/Clickra.Desktop/Assets/Fonts/OFL.txt") {
    New-Item -ItemType Directory -Force -Path "$mainLayout/Assets/Fonts" | Out-Null
    Copy-Item "$root/src/Clickra.Desktop/Assets/Fonts/OFL.txt" "$mainLayout/Assets/Fonts/OFL.txt"
}
Copy-Item "$root/$($script:ThirdPartyNoticesFile)" "$mainLayout/"
Copy-IconAssets -PackagingDir $packagingDir -LayoutDir $mainLayout
New-PriResources -LayoutDir $mainLayout

$mainRequired = @("Clickra.exe", "Clickra.Desktop.exe", "libSkiaSharp.dll", "av_libglesv2.dll", "libHarfBuzzSharp.dll", "ClickraLauncher.exe", "ClickraShell.dll", "AppxManifest.xml", "resources.pri", "app.ico", "app.png", $script:ThirdPartyNoticesFile) + $script:WebpRuntimeFiles
$mainMissing = $mainRequired | Where-Object { -not (Test-Path "$mainLayout/$_") }
if ($mainMissing) { throw "Main layout incomplete: $($mainMissing -join ', ')" }
$mainMenuIcons = Get-ChildItem -Path $mainLayout -Filter "menu-*.ico" -ErrorAction SilentlyContinue
if (($null -eq $mainMenuIcons) -or ($mainMenuIcons.Count -lt 20)) {
    throw "Main layout incomplete: Expected at least 20 menu-*.ico files, found $(if ($mainMenuIcons) { $mainMenuIcons.Count } else { 0 })"
}

# 5. Assemble Optional Layout (Fluent only)
Write-Host "[5/6] Assembling Optional layout..." -ForegroundColor Gray
$optionalLayout = "$packagingDir/Layout/StoreOptional"
if (Test-Path $optionalLayout) { Remove-Item -Recurse -Force $optionalLayout }
New-Item -ItemType Directory -Path $optionalLayout -Force | Out-Null

Copy-Item "$packagingDir/AppxManifest.Fluent.xml" "$optionalLayout/AppxManifest.xml"
Copy-Item -Recurse "$packagingDir/Assets" "$optionalLayout/"

$fluentSource = "$publishDir/fluent"
$fluentExclude = @("*.pdb", "DirectML.dll", "onnxruntime.dll",
    "Microsoft.Windows.AI.MachineLearning.dll",
    "Microsoft.Windows.ApplicationModel.Background.UniversalBGTask.dll")
Get-ChildItem $fluentSource -File |
    Where-Object {
        $name = $_.Name
        -not ($fluentExclude | Where-Object { $name -like $_ })
    } |
    ForEach-Object { Copy-Item $_.FullName "$optionalLayout/" }

$appPngSource = "$root/obj/icons/app.png"
if (-not (Test-Path $appPngSource)) {
    & dotnet run --project "$PSScriptRoot/tools/IconGen/IconGen.csproj"
    Assert-NativeSuccess
}
New-Item -ItemType Directory -Path "$optionalLayout/Assets" -Force | Out-Null
Copy-Item $appPngSource "$optionalLayout/Assets/AppIcon.png"
if (-not (Test-Path "$optionalLayout/Assets/AppIcon.png")) {
    throw "Optional layout incomplete: Assets/AppIcon.png is missing."
}
Copy-Item "$root/$($script:ThirdPartyNoticesFile)" "$optionalLayout/"

$optionalRequired = @("Clickra.Fluent.exe", "AppxManifest.xml", $script:ThirdPartyNoticesFile) + $script:WebpRuntimeFiles
$optionalMissing = $optionalRequired | Where-Object { -not (Test-Path "$optionalLayout/$_") }
if ($optionalMissing) { throw "Optional layout incomplete: $($optionalMissing -join ', ')" }

# 6. Package and Sign
Write-Host "[6/6] Creating and signing MSIX packages..." -ForegroundColor Gray

# Main MSIX
$mainMsix = "$root/Clickra_Main.msix"
if (Test-Path $mainMsix) { Remove-Item $mainMsix }
& "makeappx.exe" pack /d "$mainLayout" /p $mainMsix /o
Assert-NativeSuccess

# Optional MSIX
$optionalMsix = "$root/Clickra_Fluent.msix"
if (Test-Path $optionalMsix) { Remove-Item $optionalMsix }
& "makeappx.exe" pack /d "$optionalLayout" /p $optionalMsix /o
Assert-NativeSuccess

# Sign both
Invoke-SignMsixPackage `
    -ManifestPath "$mainLayout/AppxManifest.xml" `
    -MsixPath $mainMsix `
    -PfxPath "$packagingDir/ClickraDev.pfx" `
    -DevCertScriptPath "$PSScriptRoot/setup/create_dev_cert.ps1"

Invoke-SignMsixPackage `
    -ManifestPath "$optionalLayout/AppxManifest.xml" `
    -MsixPath $optionalMsix `
    -PfxPath "$packagingDir/ClickraDev.pfx" `
    -DevCertScriptPath "$PSScriptRoot/setup/create_dev_cert.ps1"

# Report
$mainSizeMB = [math]::Round((Get-Item $mainMsix).Length / 1MB, 1)
$optionalSizeMB = [math]::Round((Get-Item $optionalMsix).Length / 1MB, 1)
$totalSizeMB = [math]::Round($mainSizeMB + $optionalSizeMB, 1)

Write-Host "`n========================================" -ForegroundColor Green
Write-Host " Store Build Complete!" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green
Write-Host " Main MSIX:    $mainMsix ($mainSizeMB MB)" -ForegroundColor White
Write-Host " Optional MSIX: $optionalMsix ($optionalSizeMB MB)" -ForegroundColor White
Write-Host " Total:         $totalSizeMB MB" -ForegroundColor White
Write-MsixSizeReport -MsixPath $mainMsix
Write-Host "`n Main package:" -ForegroundColor Cyan
Write-Host "   - ClickraLauncher.exe (entry point)" -ForegroundColor White
Write-Host "   - Clickra.Desktop.exe (Avalonia Desktop UI)" -ForegroundColor White
Write-Host "   - Clickra.exe (AOT Dashboard)" -ForegroundColor White
Write-Host "   - ClickraShell.dll (Explorer integration)" -ForegroundColor White
Write-Host "   - No Windows App Runtime dependency" -ForegroundColor White
Write-Host "`n Optional package:" -ForegroundColor Cyan
Write-Host "   - Clickra.Fluent.exe (WinUI 3)" -ForegroundColor White
Write-Host "   - Windows App Runtime 2.x dependency" -ForegroundColor White
Write-Host "   - MainPackageDependency → g1014308.Clickra" -ForegroundColor White
Write-Host "`n Store submission:" -ForegroundColor Cyan
Write-Host "   1. Upload Clickra_Main.msix as primary package" -ForegroundColor White
Write-Host "   2. Create optional package product in Partner Center" -ForegroundColor White
Write-Host "   3. Upload Clickra_Fluent.msix as optional/DLC" -ForegroundColor White
Write-Host "   4. Configure related set in Partner Center" -ForegroundColor White
