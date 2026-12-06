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

    $runStamp = "{0}-{1}" -f (Get-Date -Format "yyyyMMdd-HHmmss"), ([Guid]::NewGuid().ToString("N").Substring(0, 6))
    $runDir = Join-Path $resolvedOutput "run-$runStamp"
    New-Item -ItemType Directory -Force -Path $runDir | Out-Null

    if ($BuildMsix) {
        Write-Host "[1/4] Building local MSIX package (packaging check; headless runner executes UI smoke)..."
        & powershell -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "build_msix.ps1")
        if ($LASTEXITCODE -ne 0) { throw "build_msix.ps1 failed (exit $LASTEXITCODE)." }
    }

    if (-not $NoBuild) {
        Write-Host "[2/4] Building Clickra.Desktop and Clickra.Desktop.Tests ($Configuration)..."
        & dotnet build "tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj" -c $Configuration
        if ($LASTEXITCODE -ne 0) { throw "Clickra.Desktop.Tests build failed (exit $LASTEXITCODE)." }
    }

    Write-Host "[3/4] Capturing UI smoke screenshots (light & dark themes) into $runDir..."
    & dotnet run --no-build --project "tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj" -c $Configuration -- --ui-smoke $runDir
    if ($LASTEXITCODE -ne 0) {
        throw "UI smoke capture failed (exit $LASTEXITCODE)."
    }

    Write-Host "[4/4] Verifying screenshot artifacts..."
    $pngs = Get-ChildItem -Path $runDir -Recurse -Filter *.png
    if ($pngs.Count -lt 64) {
        throw "Expected at least 64 UI smoke screenshots (32 per theme), found $($pngs.Count)."
    }
    $empty = $pngs | Where-Object { $_.Length -le 0 }
    if ($empty.Count -gt 0) {
        throw "Empty UI smoke screenshot(s) found: $($empty.FullName -join ', ')"
    }

    Write-Host "UI smoke passed: $($pngs.Count) screenshots saved under $runDir"
}
finally {
    Pop-Location
}
