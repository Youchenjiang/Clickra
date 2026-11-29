using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;

namespace Clickra.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
            Clickra.Core.Diagnostics.ClickraLog.Error("UIThreadException", "Avalonia UIThread unhandled exception", e.Exception);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            StartupArguments startup = StartupArguments.Parse(desktop.Args);
            if (startup.IsContextMenuMode && startup.Command is { } command)
            {
                Clickra.Core.Diagnostics.ClickraLog.Info("ContextMenuLaunch", $"command={command} files={startup.Files.Count} quiet={startup.Quiet}");
                var compactVm = new CompactProgressViewModel(command, startup.Files);
                var compactWindow = new CompactProgressWindow
                {
                    DataContext = compactVm,
                };
                if (startup.PreviewState is { } preview)
                {
                    compactVm.ApplyPreviewState(preview);
                }
                else
                {
                    compactWindow.Opened += (_, _) => _ = compactVm.StartAsync();
                }
                desktop.MainWindow = compactWindow;
            }
            else
            {
                Clickra.Core.Modules.Pdf.Print.Ports.SystemPrinterDiscoveryService.WarmUp();
                var vm = new MainWindowViewModel();
                if (startup.Files.Count > 0)
                {
                    vm.Convert.AddFiles(startup.Files);
                }
                desktop.MainWindow = new MainWindow
                {
                    DataContext = vm,
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
