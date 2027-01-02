# Reports how large the files of a published app are, as they are and packed the way the Store package packs them,
# and how much memory the small window of the right-click menu takes while it waits for a choice.
# The figures go to the build page, so that a pull request shows what it does to them. Nothing fails because of them.
param(
    [Parameter(Mandatory = $true)]
    [string]$Folder,
    # A Markdown file. The window opens for turning it into a PDF and is closed again without converting.
    [string]$SmallWindowFile
)

$ErrorActionPreference = "Stop"

function Get-PackedLength([string]$Path) {
    $packed = [System.IO.MemoryStream]::new()
    $deflate = [System.IO.Compression.DeflateStream]::new($packed, [System.IO.Compression.CompressionLevel]::SmallestSize, $true)
    $source = [System.IO.File]::OpenRead($Path)
    try { $source.CopyTo($deflate) } finally { $source.Dispose(); $deflate.Dispose() }
    return $packed.Length
}

function Show-Figure([string]$Title, [string]$Text) {
    Write-Host "$Title`: $Text"
    if ($env:GITHUB_ACTIONS) { Write-Host "::notice title=$Title::$Text" }
}

$files = Get-ChildItem -Path $Folder -Recurse -File | Where-Object { $_.Extension -ne ".pdb" } |
    ForEach-Object { [pscustomobject]@{ Name = $_.Name; Raw = $_.Length; Packed = Get-PackedLength $_.FullName } } |
    Sort-Object Packed -Descending
$largest = $files | Select-Object -First 4 | ForEach-Object { "{0} {1:N2}/{2:N2}" -f $_.Name, ($_.Raw / 1MB), ($_.Packed / 1MB) }
$raw = ($files | Measure-Object Raw -Sum).Sum
$packed = ($files | Measure-Object Packed -Sum).Sum
Show-Figure "Size of $(Split-Path $Folder -Leaf)" ("{0:N2} MB, packed {1:N2} MB ({2})" -f ($raw / 1MB), ($packed / 1MB), ($largest -join ", "))

if (-not $SmallWindowFile) { return }

$env:CLICKRA_DATA_DIR = Join-Path ([System.IO.Path]::GetTempPath()) "clickra-footprint"
$exe = (Resolve-Path (Join-Path $Folder "Clickra.Desktop.exe")).Path
$app = Start-Process -FilePath $exe -ArgumentList "md2pdf", "`"$((Resolve-Path $SmallWindowFile).Path)`"" -PassThru
try {
    for ($i = 0; $i -lt 60 -and -not $app.HasExited -and $app.MainWindowHandle -eq 0; $i++) {
        Start-Sleep -Milliseconds 500
        $app.Refresh()
    }
    # The window goes on loading for a moment after it shows.
    Start-Sleep -Seconds 8
    $app.Refresh()
    if ($app.HasExited -or $app.MainWindowHandle -eq 0) {
        Show-Figure "Small window memory" "not measured, no window came up"
    }
    else {
        Show-Figure "Small window memory" ("{0:N1} MB of its own, {1:N1} MB in use" -f ($app.PrivateMemorySize64 / 1MB), ($app.WorkingSet64 / 1MB))
    }
}
finally {
    # It can close by itself between the two, which is fine too.
    try { if (-not $app.HasExited) { $app.Kill() } } catch [System.InvalidOperationException] { Write-Host "The window had closed already." }
    $app.Dispose()
}
