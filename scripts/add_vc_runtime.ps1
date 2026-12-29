# Adds the Visual C++ runtime to a folder with published Windows files, and checks that it is needed and enough.
# libwebp.dll and onnxruntime.dll need it. Windows does not come with it, but most computers got it from another
# program, so a forgotten copy goes unnoticed until someone without it opens a WebP picture or a scanned page.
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

# LoadLibraryEx flags: where Windows may look for the libraries that a library needs.
$itsFolder = 0x100 # LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR
$systemFolder = 0x800 # LOAD_LIBRARY_SEARCH_SYSTEM32

function Test-LibraryLoads {
    param([string]$Path, [uint32]$SearchIn)
    $handle = [Clickra.Library]::LoadLibraryExW($Path, [IntPtr]::Zero, $SearchIn)
    $script:LoadError = [System.Runtime.InteropServices.Marshal]::GetLastWin32Error()
    return $handle -ne [IntPtr]::Zero
}

$directory = (Resolve-Path $Folder).Path
$library = Join-Path $directory "libwebp.dll"
foreach ($file in $script:VcRuntimeFiles) {
    if (Test-Path (Join-Path $directory $file)) {
        throw "$file is already in $directory."
    }
}
if ([Clickra.Library]::GetModuleHandleW("vcruntime140.dll") -ne [IntPtr]::Zero) {
    throw "This process already uses vcruntime140.dll, so the check would prove nothing."
}
# Only its own folder, as on a computer without the runtime.
if (Test-LibraryLoads $library $itsFolder) {
    throw "libwebp.dll loads without the Visual C++ runtime. Check whether the packages still need it."
}
Write-Host "[Runtime] libwebp.dll does not load on its own (error $($script:LoadError))."

Get-VcRuntimeFiles | Copy-Item -Destination $directory
if (-not (Test-LibraryLoads $library $itsFolder)) {
    throw "libwebp.dll does not load with the Visual C++ runtime next to it (error $($script:LoadError))."
}
Write-Host "[Runtime] libwebp.dll loads with the Visual C++ runtime next to it."

# This one also needs parts of Windows, so check_windows_imports.py tells whether the runtime files are complete.
if (-not (Test-LibraryLoads (Join-Path $directory $script:TextRecognitionFile) ($itsFolder -bor $systemFolder))) {
    throw "$($script:TextRecognitionFile) does not load (error $($script:LoadError))."
}
Write-Host "[Runtime] $($script:TextRecognitionFile) loads."
