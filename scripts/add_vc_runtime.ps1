# Adds the Visual C++ runtime to a folder with published Windows files, and checks that it is needed and enough.
# libwebp.dll needs vcruntime140.dll. Windows does not come with it, but most computers got it from another
# program, so a forgotten copy goes unnoticed until someone without it opens a WebP picture.
param(
    [Parameter(Mandatory = $true)]
    [string]$Folder
)

. "$PSScriptRoot/build_common.ps1"

Add-Type -Namespace Clickra -Name Library -MemberDefinition @"
[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern IntPtr LoadLibraryExW(string fileName, IntPtr reserved, uint flags);
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
public static extern IntPtr GetModuleHandleW(string moduleName);
"@

# Loads a library while Windows may look for what it needs only next to it, as on a computer without the runtime.
function Test-LibraryLoadsFromItsFolder {
    param([string]$Path)
    $searchOnlyItsFolder = 0x100 # LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR
    $handle = [Clickra.Library]::LoadLibraryExW($Path, [IntPtr]::Zero, $searchOnlyItsFolder)
    $script:LoadError = [System.Runtime.InteropServices.Marshal]::GetLastWin32Error()
    return $handle -ne [IntPtr]::Zero
}

$directory = (Resolve-Path $Folder).Path
$library = Join-Path $directory "libwebp.dll"
if ([Clickra.Library]::GetModuleHandleW($script:VcRuntimeFile) -ne [IntPtr]::Zero) {
    throw "This process already uses $($script:VcRuntimeFile), so the check would prove nothing."
}
if (Test-Path (Join-Path $directory $script:VcRuntimeFile)) {
    throw "$($script:VcRuntimeFile) is already in $directory."
}
if (Test-LibraryLoadsFromItsFolder $library) {
    throw "libwebp.dll loads without $($script:VcRuntimeFile). Check whether the packages still need that file."
}
Write-Host "[Runtime] libwebp.dll does not load on its own (error $($script:LoadError))."

Copy-Item (Get-VcRuntimeFile) $directory
if (-not (Test-LibraryLoadsFromItsFolder $library)) {
    throw "libwebp.dll does not load with $($script:VcRuntimeFile) next to it (error $($script:LoadError))."
}
Write-Host "[Runtime] libwebp.dll loads with $($script:VcRuntimeFile) next to it."
