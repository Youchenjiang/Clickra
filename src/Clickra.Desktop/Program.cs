using System;
using System.Threading.Tasks;
using Avalonia;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Updates.Application;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        bool isContextMenu = StartupArguments.IsContextMenuInvocation(args);
        ClickraLog.Source = isContextMenu ? "context-menu" : "desktop";
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            ClickraLog.Error("UnhandledException", "AppDomain unhandled exception", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
            ClickraLog.Error("UnobservedTaskException", "TaskScheduler unobserved exception", e.Exception);

        ClickraLog.Info("Startup", $"mode={(isContextMenu ? "context-menu" : "desktop")} version={ExternalOpen.AppVersion} os={Environment.OSVersion} lang={SettingsController.Language}");
        NewFeatureMarks.NoteFirstStart(ExternalOpen.AppVersion);
        StartupArguments startup = StartupArguments.Parse(args);
        if (QuietContextMenuRunner.ShouldRunHeadless(startup, SettingsController.QuietMode))
        {
            int quietExit = QuietContextMenuRunner.Run(startup);
            ClickraLog.Info("Shutdown", $"exitCode={quietExit}");
            return quietExit;
        }

        int exitCode = BuildAvaloniaApp(isContextMenu).StartWithClassicDesktopLifetime(args);
        if (OperatingSystem.IsWindows()) ClickraShellProcess.KillSurrogateHosts();
        ClickraLog.Info("Shutdown", $"exitCode={exitCode}");
        return exitCode;
    }

    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(softwareRendering: false);

    public static AppBuilder BuildAvaloniaApp(bool softwareRendering)
    {
        var builder = AppBuilder.Configure<App>()
#if WINDOWS
            .UseHarfBuzz()
            .UseWin32()
            .UseSkia()
#else
            .UsePlatformDetect()
#endif
            .LogToTrace();

        if (softwareRendering && OperatingSystem.IsWindows())
        {
            builder = builder.With(new Win32PlatformOptions
            {
                RenderingMode = new[] { Win32RenderingMode.Software },
            });
        }

        return builder;
    }
}
