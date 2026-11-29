using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Clickra.Launcher;

internal static class Program
{
    private const string DesktopExe = "Clickra.Desktop.exe";
    private const string LogMutexName = "Local\\ClickraLogMutex_v1";
    private const uint AttachParentProcess = 0xFFFFFFFF;
    private const uint MbOk = 0x00000000;
    private const uint MbIconError = 0x00000010;
    private const uint MbIconWarning = 0x00000030;
    private const uint MbIconInformation = 0x00000040;

    internal const string RoutedEnvironmentVariable = "CLICKRA_LAUNCHER_ROUTED";

    private static int Main(string[] args)
    {
        if (args.Length > 0 && IsVersionFlag(args[0]))
        {
            HandleVersion();
            return 0;
        }

        if (args.Length > 0 && IsDeployFlag(args[0]))
        {
            HandleUnsupportedDeploy();
            return 1;
        }

        string? exeDir = AppContext.BaseDirectory;
        if (string.IsNullOrEmpty(exeDir))
            exeDir = Path.GetDirectoryName(Environment.ProcessPath);

        string? desktopExe = ResolveTargetExe(exeDir, args);
        if (desktopExe is null)
        {
            string msg = $"Could not find {DesktopExe} in \"{exeDir}\". Please reinstall Clickra.";
            WriteLog("ERROR", "Launcher", msg);
            ShowMessageBox(msg, MbIconError);
            return 1;
        }

        try
        {
            var psi = new ProcessStartInfo(desktopExe)
            {
                UseShellExecute = false,
            };
            psi.Environment[RoutedEnvironmentVariable] = "1";
            foreach (string arg in args)
                psi.ArgumentList.Add(arg);

            using Process? process = Process.Start(psi);
            if (process is null)
            {
                string msg = $"Failed to start {DesktopExe} (process handle was null).";
                WriteLog("ERROR", "Launcher", msg);
                ShowMessageBox(msg, MbIconError);
                return 1;
            }

            return 0;
        }
        catch (Exception ex)
        {
            string msg = $"Failed to start {DesktopExe}: {ex.Message}";
            WriteLog("ERROR", "Launcher", msg);
            ShowMessageBox(msg, MbIconError);
            return 1;
        }
    }

    public static bool IsVersionFlag(string arg) =>
        string.Equals(arg, "--version", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(arg, "-v", StringComparison.OrdinalIgnoreCase);

    public static bool IsDeployFlag(string arg) =>
        string.Equals(arg, "--deploy", StringComparison.OrdinalIgnoreCase);

    public static string? ResolveTargetExe(string? exeDir, string[] args)
    {
        if (args.Length > 0 && (IsVersionFlag(args[0]) || IsDeployFlag(args[0])))
            return null;

        return FindExe(exeDir, DesktopExe);
    }

    private static void HandleVersion()
    {
        string versionText = $"Clickra v{ReadLauncherVersion()}";
        if (TryWriteToConsole(versionText))
            return;

        ShowMessageBox(versionText, MbIconInformation);
    }

    private static void HandleUnsupportedDeploy()
    {
        const string message =
            "Clickra --deploy is only supported in the standalone clickra-cli package, not the MSIX desktop launcher.";
        WriteLog("WARN", "Launcher", message);
        if (TryWriteToConsole(message))
            return;

        ShowMessageBox(message, MbIconWarning);
    }

    private static string ReadLauncherVersion()
    {
        Assembly asm = typeof(Program).Assembly;
        string? info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plusIdx = info.IndexOf('+');
            return plusIdx > 0 ? info[..plusIdx] : info;
        }

        return asm.GetName().Version?.ToString(3) ?? "Unknown";
    }

    private static bool TryWriteToConsole(string text)
    {
        try
        {
            if (Console.IsOutputRedirected || AttachConsole(AttachParentProcess))
            {
                Console.WriteLine(text);
                return true;
            }
        }
        catch
        {
            // Fall back to MessageBox when no console is available.
        }

        return false;
    }

    private static string? FindExe(string? dir, string name)
    {
        if (!string.IsNullOrEmpty(dir))
        {
            string p = Path.Combine(dir, name);
            if (File.Exists(p)) return p;
        }

        string? pd = Path.GetDirectoryName(Environment.ProcessPath);
        if (!string.IsNullOrEmpty(pd))
        {
            string p = Path.Combine(pd, name);
            if (File.Exists(p)) return p;
        }

        return null;
    }

    private static void WriteLog(string level, string area, string message)
    {
        try
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(localAppData)) return;

            string logsDir = Path.Combine(localAppData, "Clickra", "logs");
            Directory.CreateDirectory(logsDir);

            DateTimeOffset now = DateTimeOffset.Now;
            string logPath = Path.Combine(logsDir, $"clickra-{now.LocalDateTime:yyyy-MM-dd}.log");
            string line = $"{now:yyyy-MM-dd HH:mm:ss.fff zzz} [{level}] [launcher] [{area}] {message}{Environment.NewLine}";

            using var mutex = new Mutex(false, LogMutexName);
            bool acquired = false;
            try
            {
                acquired = mutex.WaitOne(500);
            }
            catch (AbandonedMutexException)
            {
                acquired = true;
            }

            try
            {
                using var stream = new FileStream(logPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(line);
            }
            finally
            {
                if (acquired) mutex.ReleaseMutex();
            }
        }
        catch
        {
            // Best-effort diagnostics; never block error reporting.
        }
    }

    private static void ShowMessageBox(string message, uint iconFlag)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            _ = MessageBoxW(IntPtr.Zero, message, "Clickra", MbOk | iconFlag);
        }
        catch
        {
            // Best-effort UI notification.
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr hWnd, string lpText, string lpCaption, uint uType);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool AttachConsole(uint dwProcessId);
}
