using System.Runtime.InteropServices;

namespace ClickraShell;

internal static class Kernel32
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern bool GetModuleHandleExW(uint dwFlags, IntPtr lpModuleName, out IntPtr phModule);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern uint GetModuleFileNameW(IntPtr hModule, [Out] char[] lpFilename, uint nSize);
}
