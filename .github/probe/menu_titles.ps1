# Temporary: asks the built right-click menu for its titles, with each language saved in Settings.
param([Parameter(Mandatory)][string]$Dll)
$ErrorActionPreference = 'Stop'
Add-Type -CompilerOptions '/unsafe' -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static unsafe class MenuProbe {
  public static string[] Titles(string dll) {
    IntPtr module = NativeLibrary.Load(dll);
    var getClass = (delegate* unmanaged[Stdcall]<Guid*, Guid*, IntPtr*, int>)NativeLibrary.GetExport(module, "DllGetClassObject");
    Guid clsid = new("B17A34D2-55E0-4D6F-8D1F-7A6E9C2B30A1"), factoryId = new("00000001-0000-0000-C000-000000000046"), commandId = new("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9");
    IntPtr factory, command, list, first;
    Marshal.ThrowExceptionForHR(getClass(&clsid, &factoryId, &factory));
    Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, IntPtr*, int>)(*(IntPtr**)factory)[3])(factory, IntPtr.Zero, &commandId, &command));
    Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)(*(IntPtr**)command)[10])(command, &list));
    uint got;
    Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, uint*, int>)(*(IntPtr**)list)[3])(list, 1, &first, &got));
    return new[] { Title(command), Title(first) };
  }
  static string Title(IntPtr command) {
    IntPtr text;
    Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)(*(IntPtr**)command)[3])(command, IntPtr.Zero, &text));
    return Marshal.PtrToStringUni(text);
  }
}
'@
$folder = Split-Path (Resolve-Path $Dll)
Copy-Item packaging/msix/Strings $folder -Recurse -Force
$expected = [ordered]@{ '' = 'Clickra'; 'zh-TW' = '搞定啦'; 'zh-CN' = '搞定啦'; 'en-US' = 'Clickra'; 'ja-JP' = 'Clickra'; 'ko-KR' = 'Clickra' }
$failed = $false
foreach ($language in $expected.Keys) {
    $data = Join-Path $PWD "tmp/menu-probe/$language-data"
    New-Item -ItemType Directory -Force $data | Out-Null
    Set-Content (Join-Path $data 'settings.conf') "Language=$language"
    $env:CLICKRA_DATA_DIR = $data
    $titles = [MenuProbe]::Titles((Resolve-Path $Dll))
    Write-Host "MENU [$language] $($titles -join ' | ')"
    if ($titles[0] -cne $expected[$language]) { $failed = $true }
}
if ($failed) { throw 'A menu title is not the expected name.' }
