using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Clickra.Launcher;

/// <summary>
/// Clickra Launcher — NativeAOT entry point, zero dependency.
/// COM activation via IApplicationActivationManager for packaged Fluent optional app.
/// Direct activation for unpackaged Fluent development.
/// Fallback — NativeAOT Dashboard.
/// </summary>
internal static class Program
{
    private const string AotExe = "Clickra.exe";
    private const int FluentTimeoutMs = 5000;
    internal const string RoutedEnvironmentVariable = "CLICKRA_LAUNCHER_ROUTED";

    private static int Main(string[] args)
    {
        string? exeDir = AppContext.BaseDirectory;
        if (string.IsNullOrEmpty(exeDir))
            exeDir = Path.GetDirectoryName(Environment.ProcessPath);

        // Explicit opt-in preview or non-packaged fallback for Clickra.Desktop
        bool forceDesktop = Environment.GetEnvironmentVariable("CLICKRA_DESKTOP") == "1" ||
                            args.Contains("--desktop", StringComparer.OrdinalIgnoreCase);
        string[] cleanArgs = args.Where(a => !string.Equals(a, "--desktop", StringComparison.OrdinalIgnoreCase)).ToArray();

        // Context-menu / argument-bearing invocations (except CLI-only --version / --deploy) go to Clickra.Desktop.exe
        // when present in the package, and fall back directly to Clickra.exe otherwise.
        if (cleanArgs.Length > 0 && !IsCliOnlyInvocation(cleanArgs[0]))
        {
            if (exeDir != null && TryLaunchDesktop(exeDir, cleanArgs, out _))
            {
                return 0;
            }
            return LaunchNativeFallback(exeDir, args);
        }

        if (forceDesktop && exeDir != null && TryLaunchDesktop(exeDir, cleanArgs, out uint forcePid) && IsFluentRunning(forcePid))
        {
            return 0;
        }

        // 1. Try COM activation for packaged Fluent optional package (default functional UI)
        bool launchedFluent = TryActivateFluent(args, out uint pid);

        // 2. Fallback to direct activation for unpackaged Fluent development
        if (!launchedFluent && exeDir != null)
        {
            launchedFluent = TryLaunchUnpackagedFluent(exeDir, args, out pid);
        }

        if (launchedFluent && IsFluentRunning(pid))
        {
            return 0;
        }

        // 3. Fallback to Clickra.Desktop if present (when Fluent is not available)
        if (exeDir != null && TryLaunchDesktop(exeDir, args, out uint desktopPid) && IsFluentRunning(desktopPid))
        {
            return 0;
        }

        return LaunchNativeFallback(exeDir, args);
    }

    private static bool IsCliOnlyInvocation(string firstArg) =>
        string.Equals(firstArg, "--version", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(firstArg, "-v", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(firstArg, "--deploy", StringComparison.OrdinalIgnoreCase);

    internal static string? ResolveContextMenuTargetExe(string? exeDir, string[] cleanArgs)
    {
        if (string.IsNullOrEmpty(exeDir)) return null;
        if (cleanArgs.Length > 0 && !IsCliOnlyInvocation(cleanArgs[0]))
        {
            string desktopExe = Path.Combine(exeDir, "Clickra.Desktop.exe");
            if (File.Exists(desktopExe)) return desktopExe;
        }
        return FindExe(exeDir, AotExe);
    }

    private static bool TryLaunchDesktop(string exeDir, string[] cleanArgs, out uint processId)
    {
        processId = 0;
        string desktopExe = Path.Combine(exeDir, "Clickra.Desktop.exe");
        if (!File.Exists(desktopExe))
            return false;

        try
        {
            var psi = new ProcessStartInfo(desktopExe)
            {
                UseShellExecute = false,
            };
            foreach (string arg in cleanArgs)
            {
                psi.ArgumentList.Add(arg);
            }
            psi.Environment[RoutedEnvironmentVariable] = "1";
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            processId = (uint)proc.Id;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool IsFluentRunning(uint pid)
    {
        try
        {
            var proc = Process.GetProcessById((int)pid);
            const int pollIntervalMs = 100;
            int elapsedMs = 0;
            while (elapsedMs < FluentTimeoutMs)
            {
                if (proc.HasExited)
                {
                    // Fluent exited or crashed early — immediately break to native fallback.
                    return false;
                }
                Thread.Sleep(pollIntervalMs);
                elapsedMs += pollIntervalMs;
            }
            return !proc.HasExited;
        }
        catch (ArgumentException)
        {
            // Process already exited or invalid PID — safe to fall back.
            return false;
        }
    }

    private static int LaunchNativeFallback(string? exeDir, string[] args)
    {
        if (exeDir == null) return 1;
        string? aotPath = FindExe(exeDir, AotExe);
        if (aotPath == null) return 1;

        var psi = new ProcessStartInfo(aotPath) { UseShellExecute = false };
        psi.Environment[RoutedEnvironmentVariable] = "1";
        foreach (string arg in args)
            psi.ArgumentList.Add(arg);
        Process.Start(psi)?.Dispose();
        return 0;
    }

    private static bool TryLaunchUnpackagedFluent(string exeDir, string[] args, out uint processId)
    {
        processId = 0;
        string fluentExe = Path.Combine(exeDir, "Clickra.Fluent.exe");
        if (!File.Exists(fluentExe))
            return false;

        try
        {
            var psi = new ProcessStartInfo(fluentExe)
            {
                UseShellExecute = false,
            };
            foreach (string arg in args)
                psi.ArgumentList.Add(arg);
            using var proc = Process.Start(psi);
            if (proc is null) return false;
            processId = (uint)proc.Id;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryActivateFluent(string[] args, out uint processId)
    {
        processId = 0;
        int hr = CoInitializeEx(IntPtr.Zero, 0x2);
        // RPC_E_CHANGED_MODE means COM is already initialized with another apartment model, which
        // is fine for activation. The literal needs an unchecked cast: 0x80010106 does not fit in
        // int, so comparing against it directly caused a compile-time type/constant-conversion error.
        const int RpcChangedMode = unchecked((int)0x80010106);
        if (hr != 0 && hr != 1 && hr != RpcChangedMode) return false;
        bool coInitSuccess = hr == 0 || hr == 1;

        try
        {
            Guid clsid = new(0x45ba127d, 0x10a8, 0x46ea, 0x8a, 0xb7, 0x56, 0xea, 0x90, 0x78, 0x94, 0x3c);
            Guid iid = new(0x2e941141, 0x7f97, 0x4756, 0xba, 0x1d, 0x9d, 0xec, 0xde, 0x89, 0x4a, 0x3d);

            hr = CoCreateInstance(ref clsid, IntPtr.Zero, 0x1, ref iid, out IntPtr pMgr);
            if (hr < 0 || pMgr == IntPtr.Zero) return false;

            try
            {
                string? familyName = GetPackageFamilyName();
                if (string.IsNullOrEmpty(familyName)) return false;

                string aumid = familyName + "!FluentApp";
                string activationArgs = args.Length > 0
                    ? string.Join(" ", args.Select(QuoteArgument))
                    : string.Empty;
                hr = ActivateApplication(pMgr, aumid, activationArgs, 0, out processId);
                return hr == 0 && processId != 0;
            }
            finally { Marshal.Release(pMgr); }
        }
        finally
        {
            if (coInitSuccess)
            {
                CoUninitialize();
            }
        }
    }

    private static string? GetPackageFamilyName()
    {
        try
        {
            uint len = 0;
            int r = GetCurrentPackageFamilyName(ref len, null);
            if (r != 120 || len == 0) return null;
            Span<char> name = stackalloc char[(int)len];
            r = GetCurrentPackageFamilyName(ref len, name);
            return r == 0 ? name.ToString() : null;
        }
        catch { return null; }
    }

    [SuppressMessage("SonarQube", "S6640", Justification = "NativeAOT COM vtable interop requires unsafe code")]
    private static unsafe int ActivateApplication(IntPtr p, string a, string? b, uint c, out uint d)
    {
        d = 0;
        IntPtr vt = Marshal.ReadIntPtr(p);
        IntPtr fn = Marshal.ReadIntPtr(vt, 3 * IntPtr.Size);
        delegate* unmanaged[Stdcall]<IntPtr, char*, char*, uint, out uint, int> act =
            (delegate* unmanaged[Stdcall]<IntPtr, char*, char*, uint, out uint, int>)fn;
        fixed (char* pa = a) fixed (char* pb = b ?? "")
            return act(p, pa, pb, c, out d);
    }

    private static string? FindExe(string dir, string name)
    {
        string p = Path.Combine(dir, name);
        if (File.Exists(p)) return p;
        string? pd = Path.GetDirectoryName(Environment.ProcessPath);
        if (pd != null) { p = Path.Combine(pd, name); if (File.Exists(p)) return p; }
        return null;
    }

    internal static string QuoteArgument(string arg)
    {
        if (string.IsNullOrEmpty(arg)) return "\"\"";
        if (!arg.Contains(' ') && !arg.Contains('\t') && !arg.Contains('"')) return arg;

        var sb = new System.Text.StringBuilder();
        sb.Append('"');
        int backslashes = 0;
        for (int i = 0; i < arg.Length; i++)
        {
            char c = arg[i];
            if (c == '\\')
            {
                backslashes++;
            }
            else if (c == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }
                sb.Append(c);
            }
        }
        if (backslashes > 0)
        {
            sb.Append('\\', backslashes * 2);
        }
        sb.Append('"');
        return sb.ToString();
    }

    // skipcq: CS-R1138
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern int CoInitializeEx(IntPtr r, uint m);
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern void CoUninitialize();
    // skipcq: CS-R1138
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);
    // skipcq: CS-R1138
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetCurrentPackageFamilyName(ref uint l, Span<char> n);
}
