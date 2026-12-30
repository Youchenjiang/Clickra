# Packages the Windows command-line tool with every file it needs next to it.
# Used by ci.yml and release.yml, so CI tests the same file that is released.
param(
    [Parameter(Mandatory = $true)]
    [string]$SourceDir,
    [Parameter(Mandatory = $true)]
    [string]$OutDir
)

# Not named PublishDir: build_common.ps1 sets a variable of that name in this script.
. "$PSScriptRoot/build_common.ps1"

$stageDir = Join-Path ([System.IO.Path]::GetTempPath()) "clickra-cli-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $stageDir -Force | Out-Null
try {
    Copy-Item "$SourceDir/Clickra.exe" $stageDir
    Get-ChildItem $SourceDir -Filter "*.dll" | ForEach-Object { Copy-Item $_.FullName $stageDir }
    Get-VcRuntimeFiles | Copy-Item -Destination $stageDir
    Copy-Item (Join-Path (Split-Path $PSScriptRoot -Parent) $script:ThirdPartyNoticesFile) $stageDir

    $required = @("Clickra.exe", $script:TextRecognitionFile, $script:ThirdPartyNoticesFile) + $script:VcRuntimeFiles + $script:WebpRuntimeFiles
    $missing = $required | Where-Object { -not (Test-Path (Join-Path $stageDir $_)) }
    if ($missing) {
        throw "Windows CLI package incomplete, missing: $($missing -join ', ')"
    }

    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
    $archive = Join-Path $OutDir "clickra-cli-win-x64.zip"
    Compress-Archive -Path "$stageDir/*" -DestinationPath $archive -Force
    Write-Host "[Package] $archive ($((Get-Item $archive).Length) bytes)"
    Get-ChildItem $stageDir | ForEach-Object { Write-Host ("  {0,12:N0}  {1}" -f $_.Length, $_.Name) }
}
finally {
    Remove-Item $stageDir -Recurse -Force
}
