using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Clickra.Launcher;

internal static class Program
{
    private const string DesktopExe = "Clickra.Desktop.exe";
    private const string LogAreaLauncher = "Launcher";
    private const string LangZhCn = "zh-CN";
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
            string logMsg = $"Could not find {DesktopExe} in \"{exeDir}\".";
            WriteLog("ERROR", LogAreaLauncher, logMsg);
            ShowMessageBox(GetLocalizedErrorMessage(isTransientAccessError: false, ReadPreferredLanguage()), MbIconError);
            return 1;
        }

        return LaunchDesktop(
            desktopExe,
            args,
            StartDesktopProcess,
            Thread.Sleep,
            ShowMessageBox,
            WriteLog);
    }

    private static readonly int[] RetryDelaysMs = { 200, 500, 1000, 1300 };

    private static bool StartDesktopProcess(ProcessStartInfo psi)
    {
        using Process? process = Process.Start(psi);
        return process is not null;
    }

    public static int LaunchDesktop(
        string desktopExe,
        string[] args,
        Func<ProcessStartInfo, bool> startProcess,
        Action<int> sleep,
        Action<string, uint> showMessageBox,
        Action<string, string, string> writeLog,
        string? languageOverride = null)
    {
        string workingDir = Path.GetDirectoryName(desktopExe) ?? string.Empty;
        var psi = new ProcessStartInfo(desktopExe)
        {
            UseShellExecute = false,
            WorkingDirectory = workingDir,
        };
        psi.Environment[RoutedEnvironmentVariable] = "1";
        foreach (string arg in args)
            psi.ArgumentList.Add(arg);

        int maxAttempts = 1 + RetryDelaysMs.Length;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                if (startProcess(psi))
                    return 0;

                string nullMsg = $"Failed to start {DesktopExe} (attempts={attempt}, workingDir=\"{workingDir}\"): process handle was null.";
                writeLog("ERROR", LogAreaLauncher, nullMsg);
                showMessageBox(GetLocalizedErrorMessage(isTransientAccessError: false, languageOverride ?? ReadPreferredLanguage()), MbIconError);
                return 1;
            }
            catch (Win32Exception ex) when (IsTransientAccessError(ex.NativeErrorCode) && attempt < maxAttempts)
            {
                sleep(RetryDelaysMs[attempt - 1]);
            }
            catch (Exception ex)
            {
                ReportLaunchException(ex, attempt, workingDir, languageOverride, showMessageBox, writeLog);
                return 1;
            }
        }

        return 1;
    }

    private static void ReportLaunchException(
        Exception ex,
        int attempt,
        string workingDir,
        string? languageOverride,
        Action<string, uint> showMessageBox,
        Action<string, string, string> writeLog)
    {
        int? nativeCode = ex is Win32Exception w32 ? w32.NativeErrorCode : null;
        bool isTransient = nativeCode.HasValue && IsTransientAccessError(nativeCode.Value);
        string nativeText = nativeCode.HasValue ? nativeCode.Value.ToString(CultureInfo.InvariantCulture) : "none";
        string logMsg = $"Failed to start {DesktopExe} (attempts={attempt}, retries={attempt - 1}, workingDir=\"{workingDir}\"): {ex.GetType().FullName} (HResult=0x{ex.HResult:X8}, NativeErrorCode={nativeText}): {ex.Message}";
        writeLog("ERROR", LogAreaLauncher, logMsg);
        showMessageBox(GetLocalizedErrorMessage(isTransient, languageOverride ?? ReadPreferredLanguage()), MbIconError);
    }

    private static bool IsTransientAccessError(int nativeErrorCode) =>
        nativeErrorCode is 5 or 32;

    internal static string GetLocalizedErrorMessage(bool isTransientAccessError, string language)
    {
        string lang = NormalizeLanguage(language);
        if (isTransientAccessError)
        {
            return lang switch
            {
                "zh-TW" => "Clickra 還沒準備好，可能剛更新完成。請稍等一分鐘再試一次。",
                LangZhCn => "Clickra 尚未准备就绪，可能刚刚更新完成。请稍等一分钟后再试一次。",
                "ja-JP" => "Clickra の準備がまだできていません。更新直後の可能性があります。1 分ほど待ってからもう一度お試しください。",
                "ko-KR" => "Clickra가 아직 준비되지 않았습니다. 업데이트가 막 끝났을 수 있습니다. 1분 정도 기다린 후 다시 시도해 주세요.",
                _ => "Clickra isn't ready yet—it may have just finished updating. Please wait a minute and try again.",
            };
        }

        return lang switch
        {
            "zh-TW" => "無法開啟 Clickra。請重新啟動電腦後再試一次；仍然不行的話，請重新安裝 Clickra。",
            LangZhCn => "无法打开 Clickra。请重启电脑后再试一次；如果仍然不行，请重新安装 Clickra。",
            "ja-JP" => "Clickra を開けません。パソコンを再起動してからもう一度お試しください。それでも解決しない場合は、Clickra を再インストールしてください。",
            "ko-KR" => "Clickra를 열 수 없습니다. 컴퓨터를 다시 시작한 후 다시 시도해 주세요. 그래도 되지 않으면 Clickra를 다시 설치해 주세요.",
            _ => "Could not open Clickra. Please restart your computer and try again; if it still doesn't work, reinstall Clickra.",
        };
    }

    private static string NormalizeLanguage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            raw = CultureInfo.CurrentUICulture.Name;
        if (raw.Equals(LangZhCn, StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase))
            return LangZhCn;
        if (raw.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
            return "zh-TW";
        if (raw.StartsWith("ja", StringComparison.OrdinalIgnoreCase))
            return "ja-JP";
        if (raw.StartsWith("ko", StringComparison.OrdinalIgnoreCase))
            return "ko-KR";
        return "en-US";
    }

    private static string ResolveDataDir()
    {
        string? overrideDir = Environment.GetEnvironmentVariable("CLICKRA_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDir))
            return overrideDir;
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(localAppData) ? string.Empty : Path.Combine(localAppData, "Clickra");
    }

    private static string ReadPreferredLanguage()
    {
        try
        {
            string dataDir = ResolveDataDir();
            if (string.IsNullOrEmpty(dataDir)) return string.Empty;
            string confPath = Path.Combine(dataDir, "settings.conf");
            if (!File.Exists(confPath)) return string.Empty;
            foreach (string line in System.Linq.Enumerable.Where(File.ReadLines(confPath), l => l.StartsWith("Language=", StringComparison.OrdinalIgnoreCase)))
            {
                string val = line["Language=".Length..].Trim();
                if (val.Length > 0) return val;
            }
        }
        catch
        {
            // Fall back to system UI culture.
        }

        return CultureInfo.CurrentUICulture.Name;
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
            string dataDir = ResolveDataDir();
            if (string.IsNullOrEmpty(dataDir)) return;

            string logsDir = Path.Combine(dataDir, "logs");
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
