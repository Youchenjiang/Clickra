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
                if (startup.PreviewState is null &&
                    (startup.OpenFullWindow || Clickra.Core.Application.ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(command)))
                {
                    Clickra.Core.Modules.Pdf.Print.Ports.SystemPrinterDiscoveryService.WarmUp();
                    var vm = new MainWindowViewModel();
                    vm.Convert.PrepareRerun(command, startup.Files);
                    desktop.MainWindow = new MainWindow
                    {
                        DataContext = vm,
                    };
                }
                else
                {
                    var compactVm = new CompactProgressViewModel(command, startup.Files);
                    var compactWindow = new CompactProgressWindow
                    {
                        DataContext = compactVm,
                    };
                    compactVm.OpenFullWindowRequested += (_, _) =>
                    {
                        Clickra.Core.Modules.Pdf.Print.Ports.SystemPrinterDiscoveryService.WarmUp();
                        MainWindowViewModel fullVm;
                        if (compactVm.State == CompactWindowState.MissingOfficeTool)
                        {
                            fullVm = new MainWindowViewModel();
                            fullVm.Convert.PrepareRerun(command, compactVm.Files);
                        }
                        else if (compactVm.State == CompactWindowState.HasSkipped)
                        {
                            var skipped = compactVm.Execution.ResultItems
                                .Where(r => r.IsSkipped)
                                .Select(r => r.FullPath)
                                .Distinct()
                                .ToList();
                            fullVm = new MainWindowViewModel();
                            fullVm.Convert.PrepareRerun(command, skipped.Count > 0 ? skipped : compactVm.Files);
                        }
                        else
                        {
                            fullVm = new MainWindowViewModel(compactVm.Execution);
                            fullVm.Convert.AttachSharedExecution(command, compactVm.Files, compactVm.Execution.IsRunning);
                        }

                        var mainWindow = new MainWindow { DataContext = fullVm };
                        desktop.MainWindow = mainWindow;
                        mainWindow.Show();
                        compactWindow.Close();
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
