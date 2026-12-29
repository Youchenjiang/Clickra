using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace ClickraShell
{
    /// <summary>The two entry points the shell looks up by name in ClickraShell.dll.</summary>
    public static class Exporter
    {
        [UnmanagedCallersOnly(EntryPoint = "DllGetClassObject", CallConvs = new[] { typeof(CallConvStdcall) })]
        public static int DllGetClassObject(IntPtr rclsid, IntPtr riid, IntPtr ppv) =>
            ComMethods.CreateFactory(rclsid, riid, ppv);

        [SuppressMessage("SonarQube", "S3400", Justification = "COM looks this export up by name and calls it, so it has to stay a method")]
        [UnmanagedCallersOnly(EntryPoint = "DllCanUnloadNow", CallConvs = new[] { typeof(CallConvStdcall) })]
        public static int DllCanUnloadNow() => 0;
    }
}
