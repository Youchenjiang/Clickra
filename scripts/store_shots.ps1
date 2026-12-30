# Draws the Microsoft Store screenshots of the main window in all five languages.
# The files are named after packaging/store_assets/screenshots; look at them before copying them there.
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutputDir = "tmp/store-shots",
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"

$languages = @("zh-TW", "en-US", "ja-JP", "ko-KR", "zh-CN")
$shotsPerLanguage = 4
$project = "tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Push-Location $repoRoot
try {
    $runDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $repoRoot $OutputDir }
    New-Item -ItemType Directory -Force -Path $runDir | Out-Null
    Get-ChildItem -Path $runDir -Filter *.png | Remove-Item

    if (-not $NoBuild) {
        & dotnet build $project -c $Configuration
        if ($LASTEXITCODE -ne 0) { throw "Clickra.Desktop.Tests build failed (exit $LASTEXITCODE)." }
    }

    foreach ($language in $languages) {
        & dotnet run --no-build --project $project -c $Configuration -- --store-shots $runDir $language
        if ($LASTEXITCODE -ne 0) { throw "Store screenshots for $language failed (exit $LASTEXITCODE)." }
    }

    $pngs = @(Get-ChildItem -Path $runDir -Filter *.png)
    $expected = $languages.Count * $shotsPerLanguage
    if ($pngs.Count -ne $expected) { throw "Expected $expected Store screenshots, found $($pngs.Count)." }
    Write-Host "Saved $($pngs.Count) Store screenshots under $runDir"
}
finally {
    Pop-Location
}
