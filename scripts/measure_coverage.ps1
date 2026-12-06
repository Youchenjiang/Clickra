param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$OutputDir = "tmp/coverage",
    [switch]$NoBuild,
    [switch]$SkipHtml,
    [switch]$CheckThresholds,
    [double]$MinCoreLine = 76.72,
    [double]$MinCoreBranch = 56.44,
    [double]$MinDesktopLine = 30.93,
    [double]$MinDesktopBranch = 32.15,
    [string]$CoverageTool = "dotnet-coverage"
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

    New-Item -ItemType Directory -Force -Path $resolvedOutput | Out-Null
    $stagingDir = Join-Path ([System.IO.Path]::GetTempPath()) "clickra-cov-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Force -Path $stagingDir | Out-Null
    $coreCoberturaPath = Join-Path $stagingDir "core.cobertura.xml"
    $desktopCoberturaPath = Join-Path $stagingDir "desktop.cobertura.xml"
    $htmlDir = Join-Path $stagingDir "html"
    $mergedCoberturaPath = Join-Path $htmlDir "Cobertura.xml"
    $csvPath = Join-Path $stagingDir "coverage_by_file.csv"
    $mdPath = Join-Path $stagingDir "coverage_by_file.md"

    $swTotal = [System.Diagnostics.Stopwatch]::StartNew()

    if (-not $NoBuild) {
        Write-Host "[1/4] Building Clickra.Desktop, Clickra.Core.Tests, and Clickra.Desktop.Tests ($Configuration)..."
        & dotnet build "src/Clickra.Desktop/Clickra.Desktop.csproj" -c $Configuration
        if ($LASTEXITCODE -ne 0) { throw "Clickra.Desktop build failed (exit $LASTEXITCODE)." }

        & dotnet build "tests/Clickra.Core.Tests/Clickra.Core.Tests.csproj" -c $Configuration
        if ($LASTEXITCODE -ne 0) { throw "Clickra.Core.Tests build failed (exit $LASTEXITCODE)." }

        & dotnet build "tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj" -c $Configuration
        if ($LASTEXITCODE -ne 0) { throw "Clickra.Desktop.Tests build failed (exit $LASTEXITCODE)." }
    }

    Write-Host "[2/4] Collecting coverage via dotnet-coverage (Core.Tests + Desktop.Tests)..."
    $env:DOTNET_COVERAGE_TELEMETRY_OPTOUT = "1"
    $env:DOTNET_COVERAGE_NOLOGO = "1"

    $swCollect = [System.Diagnostics.Stopwatch]::StartNew()
    & dotnet tool run $CoverageTool collect `
        -f cobertura `
        -o $coreCoberturaPath `
        -- dotnet run --no-build --project "tests/Clickra.Core.Tests/Clickra.Core.Tests.csproj" -c $Configuration
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $coreCoberturaPath)) {
        throw "Clickra.Core.Tests failed under $CoverageTool (exit $LASTEXITCODE)."
    }

    & dotnet tool run $CoverageTool collect `
        -f cobertura `
        -o $desktopCoberturaPath `
        -- dotnet run --no-build --project "tests/Clickra.Desktop.Tests/Clickra.Desktop.Tests.csproj" -c $Configuration
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $desktopCoberturaPath)) {
        throw "Clickra.Desktop.Tests failed under $CoverageTool (exit $LASTEXITCODE)."
    }
    $swCollect.Stop()

    $reportTypes = if ($SkipHtml) { "XmlSummary;Cobertura" } else { "Html;XmlSummary;Cobertura" }
    Write-Host "[3/4] Generating $reportTypes reports via ReportGenerator..."
    $assemblyFilters = "+Clickra.Core;+Clickra.Desktop"
    $fileFilters = @(
        "-**/obj/**",
        "-**/bin/**",
        "-**/*.g.cs",
        "-**/*.Designer.cs"
    ) -join ";"

    & dotnet tool run reportgenerator `
        "-reports:$coreCoberturaPath;$desktopCoberturaPath" `
        "-targetdir:$htmlDir" `
        "-reporttypes:$reportTypes" `
        "-assemblyfilters:$assemblyFilters" `
        "-filefilters:$fileFilters" `
        "-verbosity:Warning"
    if ($LASTEXITCODE -ne 0) {
        throw "ReportGenerator failed (exit $LASTEXITCODE)."
    }

    Write-Host "[4/4] Writing per-file CSV and Markdown sorted by uncovered lines..."
    $summaryXmlPath = Join-Path $htmlDir "Summary.xml"
    [xml]$summaryXml = Get-Content -Path $summaryXmlPath -Encoding UTF8

    $excludedPattern = '(^|[\\/])(obj|bin)[\\/]|(\.g\.cs|\.Designer\.cs)$'
    $targetAssemblies = @("Clickra.Core", "Clickra.Desktop")

    $assemblyRows = @()
    $fileRows = @()

    foreach ($asm in $summaryXml.CoverageReport.Coverage.Assembly) {
        if ($targetAssemblies -notcontains $asm.name) { continue }

        $asmCoveredLines = [int]$asm.coveredlines
        $asmCoverableLines = [int]$asm.coverablelines
        $asmUncoveredLines = $asmCoverableLines - $asmCoveredLines
        $asmLinePct = if ($asmCoverableLines -gt 0) { [math]::Round(100.0 * $asmCoveredLines / $asmCoverableLines, 2) } else { 0.0 }

        $asmCoveredBranches = [int]$asm.coveredbranches
        $asmTotalBranches = [int]$asm.totalbranches
        $asmBranchPct = if ($asmTotalBranches -gt 0) { [math]::Round(100.0 * $asmCoveredBranches / $asmTotalBranches, 2) } else { 0.0 }

        $assemblyRows += [pscustomobject]@{
            Assembly          = $asm.name
            CoveredLines      = $asmCoveredLines
            CoverableLines    = $asmCoverableLines
            UncoveredLines    = $asmUncoveredLines
            LineCoveragePct   = $asmLinePct
            CoveredBranches   = $asmCoveredBranches
            TotalBranches     = $asmTotalBranches
            BranchCoveragePct = $asmBranchPct
        }
    }

    [xml]$cob = Get-Content -Path $mergedCoberturaPath -Encoding UTF8
    $fileStats = @{}

    foreach ($pkg in $cob.coverage.packages.package) {
        $pkgName = $pkg.name
        if ($targetAssemblies -notcontains $pkgName) { continue }

        foreach ($cls in $pkg.classes.class) {
            $rawFile = $cls.filename
            if ([string]::IsNullOrWhiteSpace($rawFile)) { continue }
            if ($rawFile -match $excludedPattern) { continue }

            $relFile = $rawFile
            if ($relFile.StartsWith($repoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
                $relFile = $relFile.Substring($repoRoot.Length).TrimStart('\', '/')
            }
            $relFile = $relFile.Replace('\', '/')

            $key = "$pkgName|$relFile"
            if (-not $fileStats.ContainsKey($key)) {
                $fileStats[$key] = @{
                    Assembly = $pkgName
                    File     = $relFile
                    Lines    = @{}
                    Branches = @{}
                }
            }
            $entry = $fileStats[$key]

            $classBranches = @{}
            foreach ($line in $cls.lines.line) {
                if ($null -eq $line) { continue }
                $ln = [int]$line.number
                $hits = [int]$line.hits
                if (-not $entry.Lines.ContainsKey($ln) -or $hits -gt $entry.Lines[$ln]) {
                    $entry.Lines[$ln] = $hits
                }

                if ($line.branch -eq "True" -and $line.'condition-coverage' -match '\((\d+)/(\d+)\)') {
                    $covB = [int]$Matches[1]
                    $totB = [int]$Matches[2]
                    if (-not $classBranches.ContainsKey($ln)) {
                        $classBranches[$ln] = @{ Covered = $covB; Total = $totB }
                    } else {
                        if ($covB -gt $classBranches[$ln].Covered) { $classBranches[$ln].Covered = $covB }
                        if ($totB -gt $classBranches[$ln].Total) { $classBranches[$ln].Total = $totB }
                    }
                }
            }

            foreach ($ln in $classBranches.Keys) {
                $cb = $classBranches[$ln]
                if (-not $entry.Branches.ContainsKey($ln)) {
                    $entry.Branches[$ln] = @{ Covered = $cb.Covered; Total = $cb.Total }
                } else {
                    $entry.Branches[$ln].Covered += $cb.Covered
                    $entry.Branches[$ln].Total += $cb.Total
                }
            }
        }
    }

    foreach ($entry in $fileStats.Values) {
        $coverable = $entry.Lines.Count
        $covered = ($entry.Lines.Values | Where-Object { $_ -gt 0 }).Count
        $uncovered = $coverable - $covered
        $linePct = if ($coverable -gt 0) { [math]::Round(100.0 * $covered / $coverable, 2) } else { 0.0 }

        $totBr = 0
        $covBr = 0
        foreach ($b in $entry.Branches.Values) {
            $totBr += $b.Total
            $covBr += $b.Covered
        }
        $branchPct = if ($totBr -gt 0) { [math]::Round(100.0 * $covBr / $totBr, 2) } else { 0.0 }

        $fileRows += [pscustomobject]@{
            Assembly          = $entry.Assembly
            File              = $entry.File
            CoveredLines      = $covered
            CoverableLines    = $coverable
            UncoveredLines    = $uncovered
            LineCoveragePct   = $linePct
            CoveredBranches   = $covBr
            TotalBranches     = $totBr
            BranchCoveragePct = $branchPct
        }
    }

    $sortedFiles = $fileRows | Sort-Object -Property @{ Expression = "UncoveredLines"; Descending = $true }, @{ Expression = "LineCoveragePct"; Descending = $false }, @{ Expression = "File"; Descending = $false }

    $sortedFiles | Export-Csv -Path $csvPath -NoTypeInformation -Encoding UTF8

    $mdLines = New-Object System.Collections.Generic.List[string]
    $mdLines.Add("# Test Coverage Report")
    $mdLines.Add("")
    $mdLines.Add("## Assembly Summary")
    $mdLines.Add("")
    $mdLines.Add("| Assembly | Covered Lines | Coverable Lines | Uncovered Lines | Line Coverage | Covered Branches | Total Branches | Branch Coverage |")
    $mdLines.Add("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |")
    foreach ($row in $assemblyRows) {
        $mdLines.Add("| $($row.Assembly) | $($row.CoveredLines) | $($row.CoverableLines) | $($row.UncoveredLines) | $($row.LineCoveragePct)% | $($row.CoveredBranches) | $($row.TotalBranches) | $($row.BranchCoveragePct)% |")
    }
    $mdLines.Add("")
    $mdLines.Add("## Files (Sorted by Uncovered Lines)")
    $mdLines.Add("")
    $mdLines.Add("| Assembly | File | Uncovered Lines | Covered / Coverable | Line Coverage | Covered / Total Branches | Branch Coverage |")
    $mdLines.Add("| --- | --- | ---: | ---: | ---: | ---: | ---: |")
    foreach ($row in $sortedFiles) {
        $mdLines.Add("| $($row.Assembly) | ``$($row.File)`` | $($row.UncoveredLines) | $($row.CoveredLines) / $($row.CoverableLines) | $($row.LineCoveragePct)% | $($row.CoveredBranches) / $($row.TotalBranches) | $($row.BranchCoveragePct)% |")
    }
    [System.IO.File]::WriteAllLines($mdPath, $mdLines, [System.Text.UTF8Encoding]::new($false))

    $swTotal.Stop()

    # Publish staging artifacts into the target output directory after generation completes.
    $destHtmlDir = Join-Path $resolvedOutput "html"
    if (-not $SkipHtml) {
        if (Test-Path $destHtmlDir) { Remove-Item -Recurse -Force $destHtmlDir }
        Copy-Item -Recurse -Force $htmlDir $destHtmlDir
    }
    Copy-Item -Force $mergedCoberturaPath (Join-Path $resolvedOutput "Cobertura.xml")
    Copy-Item -Force $coreCoberturaPath (Join-Path $resolvedOutput "core.cobertura.xml")
    Copy-Item -Force $desktopCoberturaPath (Join-Path $resolvedOutput "desktop.cobertura.xml")
    Copy-Item -Force $csvPath (Join-Path $resolvedOutput "coverage_by_file.csv")
    Copy-Item -Force $mdPath (Join-Path $resolvedOutput "coverage_by_file.md")

    Write-Host ""
    Write-Host "=== Assembly Coverage Summary ==="
    $assemblyRows | Format-Table -AutoSize
    Write-Host ("Collection time: {0:N2}s | Total script time: {1:N2}s" -f $swCollect.Elapsed.TotalSeconds, $swTotal.Elapsed.TotalSeconds)
    if (-not $SkipHtml) {
        Write-Host "HTML report : $destHtmlDir\index.html"
    }
    Write-Host "Cobertura   : $(Join-Path $resolvedOutput 'Cobertura.xml')"
    Write-Host "CSV report  : $(Join-Path $resolvedOutput 'coverage_by_file.csv')"
    Write-Host "MD report   : $(Join-Path $resolvedOutput 'coverage_by_file.md')"

    if ($CheckThresholds) {
        $thresholds = @{
            "Clickra.Core"    = @{ Line = $MinCoreLine; Branch = $MinCoreBranch }
            "Clickra.Desktop" = @{ Line = $MinDesktopLine; Branch = $MinDesktopBranch }
        }
        $failures = New-Object System.Collections.Generic.List[string]
        foreach ($asmName in $thresholds.Keys) {
            $row = $assemblyRows | Where-Object { $_.Assembly -eq $asmName } | Select-Object -First 1
            if ($null -eq $row) {
                $failures.Add("$asmName missing from coverage summary.")
                continue
            }
            $req = $thresholds[$asmName]
            $exactLinePct = if ($row.CoverableLines -gt 0) { 100.0 * $row.CoveredLines / $row.CoverableLines } else { 0.0 }
            $exactBranchPct = if ($row.TotalBranches -gt 0) { 100.0 * $row.CoveredBranches / $row.TotalBranches } else { 0.0 }
            if ($exactLinePct -lt $req.Line) {
                $failures.Add(("{0} line coverage {1:F4}% is below threshold {2}%." -f $asmName, $exactLinePct, $req.Line))
            }
            if ($exactBranchPct -lt $req.Branch) {
                $failures.Add(("{0} branch coverage {1:F4}% is below threshold {2}%." -f $asmName, $exactBranchPct, $req.Branch))
            }
        }
        if ($failures.Count -gt 0) {
            throw ("Coverage gate failed:`n - " + ($failures -join "`n - "))
        }
        Write-Host ("Coverage gate passed (Core >= {0}%/{1}%, Desktop >= {2}%/{3}%)." -f $MinCoreLine, $MinCoreBranch, $MinDesktopLine, $MinDesktopBranch)
    }
}
finally {
    if ($stagingDir -and (Test-Path $stagingDir)) {
        Remove-Item -Recurse -Force $stagingDir -ErrorAction SilentlyContinue
    }
    Pop-Location
}
