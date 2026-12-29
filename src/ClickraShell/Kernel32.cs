using System.Runtime.InteropServices;

namespace ClickraShell;

internal static class Kernel32
{
    /// <summary>GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS without taking a reference on the module.</summary>
    private const uint FindByAddress = 6;

    internal static bool TryFindModule(IntPtr addressInModule, out IntPtr module) =>
        GetModuleHandleExW(FindByAddress, addressInModule, out module);

    /// <summary>The path of a loaded module, or an empty string when Windows does not give one.</summary>
    internal static string GetModulePath(IntPtr module)
    {
        var buffer = new char[260];
        uint length = GetModuleFileNameW(module, buffer, (uint)buffer.Length);
        return new string(buffer, 0, (int)length);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetModuleHandleExW(uint dwFlags, IntPtr lpModuleName, out IntPtr phModule);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetModuleFileNameW(IntPtr hModule, [Out] char[] lpFilename, uint nSize);
}
