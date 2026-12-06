param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutputDir = "tmp/ui-smoke",
    [switch]$NoBuild,
    [switch]$BuildMsix
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Push-Location $repoRoot
try {
    $resolvedOutput = if ([System.IO.Path]::IsPathRooted($OutputDir)) {
        $OutputDir
    } else {
        Join-Path $repoRoot $OutputDir
    }

    if (Test-Path $resolvedOutput) {
        Remove-Item -Recurse -Force $resolvedOutput
    }
    New-Item -ItemType Directory -Force -Path $resolvedOutput | Out-Null

    if ($BuildMsix) {
        Write-Host "[1/3] Building local MSIX package..."
        & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "build_msix.ps1")
        if ($LASTEXITCODE -ne 0) { throw "build_msix.ps1 failed (exit $LASTEXITCODE)." }
    } elseif (-not $NoBuild) {
        Write-Host "[1/3] Building Clickra.Desktop and Clickra.Desktop.Tests ($Configuration)..."
        & dotnet build "tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj" -c $Configuration
        if ($LASTEXITCODE -ne 0) { throw "Clickra.Desktop.Tests build failed (exit $LASTEXITCODE)." }
    }

    Write-Host "[2/3] Capturing UI smoke screenshots (light & dark themes)..."
    & dotnet run --no-build --project "tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj" -c $Configuration -- --ui-smoke $resolvedOutput
    if ($LASTEXITCODE -ne 0) {
        throw "UI smoke capture failed (exit $LASTEXITCODE)."
    }

    Write-Host "[3/3] Verifying screenshot artifacts..."
    $pngs = Get-ChildItem -Path $resolvedOutput -Recurse -Filter *.png
    if ($pngs.Count -lt 60) {
        throw "Expected at least 60 UI smoke screenshots (30+ per theme), found $($pngs.Count)."
    }
    $empty = $pngs | Where-Object { $_.Length -le 0 }
    if ($empty.Count -gt 0) {
        throw "Empty UI smoke screenshot(s) found: $($empty.FullName -join ', ')"
    }

    Write-Host "UI smoke passed: $($pngs.Count) screenshots saved under $resolvedOutput"
}
finally {
    Pop-Location
}
