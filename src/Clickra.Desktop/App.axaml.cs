using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Clickra.Core.Application;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Pdf.Print.Ports;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;

namespace Clickra.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S1075", Justification = "Avalonia avares:// embedded asset URI.")]
    public override void OnFrameworkInitializationCompleted()
    {
        if (!OperatingSystem.IsWindows())
        {
            Clickra.Core.Rendering.PdfiumFallbackFontProvider.Register(() =>
            {
                using var stream = Avalonia.Platform.AssetLoader.Open(
                    new System.Uri("avares://Clickra.Desktop/Assets/Fonts/NotoSansTC-Regular.ttf"));
                using var ms = new System.IO.MemoryStream();
                stream.CopyTo(ms);
                return ms.ToArray();
            });
        }

        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
            ClickraLog.Error("UIThreadException", "Avalonia UIThread unhandled exception", e.Exception);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            RequestedThemeVariant = Clickra.Core.Modules.Sys.Settings.Application.SettingsController.DesktopTheme switch
            {
                Clickra.Core.Storage.ClickraSettings.DesktopThemeDark => Avalonia.Styling.ThemeVariant.Dark,
                Clickra.Core.Storage.ClickraSettings.DesktopThemeSystem => Avalonia.Styling.ThemeVariant.Default,
                _ => Avalonia.Styling.ThemeVariant.Light,
            };
            StartupArguments startup = StartupArguments.Parse(desktop.Args);
            if (startup.IsContextMenuMode && startup.Command is { } command)
            {
                OpenContextMenuWindow(desktop, startup, command);
            }
            else
            {
                OpenNormalMainWindow(desktop, startup);
            }

            if (OperatingSystem.IsMacOS())
            {
                Clickra.Desktop.Platform.MacOsServicesProvider.Register();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void OpenContextMenuWindow(
        IClassicDesktopStyleApplicationLifetime desktop,
        StartupArguments startup,
        string command)
    {
        ClickraLog.Info("ContextMenuLaunch", $"command={command} files={startup.Files.Count} quiet={startup.Quiet}");
        bool isRename = string.Equals(command, "batch-rename", StringComparison.OrdinalIgnoreCase);
        bool isMarkdown = command.ToLowerInvariant() is "md2pdf" or "md2word" or "md-to-pdf" or "md-to-docx";
        bool isSplit = string.Equals(command, "split-pdf", StringComparison.OrdinalIgnoreCase);
        bool isPrint = string.Equals(command, "print-pdf", StringComparison.OrdinalIgnoreCase);
        bool isPdfToImage = string.Equals(command, "pdf2img", StringComparison.OrdinalIgnoreCase);
        bool useCompactOptions = startup.PreviewState is null && !startup.OpenFullWindow && (isRename || isMarkdown || isSplit || isPrint || isPdfToImage);

        if (startup.PreviewState is null &&
            !useCompactOptions &&
            (startup.OpenFullWindow || ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(command)))
        {
            OpenActionPageWindow(desktop, command, startup.Files);
            return;
        }

        var compactVm = new CompactProgressViewModel(command, startup.Files);
        if (useCompactOptions)
        {
            if (isRename) compactVm.PrepareBatchRenameOptions();
            else if (isMarkdown) compactVm.PrepareMarkdownOptions();
            else if (isSplit) compactVm.PrepareSplitOptions();
            else if (isPrint) compactVm.PreparePrintOptions();
            else if (isPdfToImage) compactVm.PreparePdfToImageOptions();
        }
        var compactWindow = new CompactProgressWindow { DataContext = compactVm };
        AttachOpenFullWindowHandler(desktop, compactVm, compactWindow, command);

        if (startup.PreviewState is { } preview)
        {
            compactVm.ApplyPreviewState(preview);
        }
        else if (!compactVm.IsOptions)
        {
            compactWindow.Opened += (_, _) => _ = compactVm.StartAsync();
        }

        desktop.MainWindow = compactWindow;
    }

    private static void OpenActionPageWindow(
        IClassicDesktopStyleApplicationLifetime desktop,
        string command,
        System.Collections.Generic.IReadOnlyList<string> files)
    {
        SystemPrinterDiscoveryService.WarmUp();
        var vm = new MainWindowViewModel();
        vm.Convert.PrepareRerun(command, files);
        desktop.MainWindow = new MainWindow { DataContext = vm };
    }

    private static void AttachOpenFullWindowHandler(
        IClassicDesktopStyleApplicationLifetime desktop,
        CompactProgressViewModel compactVm,
        CompactProgressWindow compactWindow,
        string command)
    {
        compactVm.OpenFullWindowRequested += (_, _) =>
        {
            SystemPrinterDiscoveryService.WarmUp();
            MainWindowViewModel fullVm = CreateFullViewModelFromCompact(compactVm, command);
            if (compactVm.Execution.IsRunning)
            {
                compactVm.HandedOffPasswordPrompt = fullVm.Convert.PromptPasswordResultAsync;
            }
            var mainWindow = new MainWindow { DataContext = fullVm };
            desktop.MainWindow = mainWindow;
            mainWindow.Show();
            compactWindow.CloseForHandoff();
        };
    }

    private static MainWindowViewModel CreateFullViewModelFromCompact(CompactProgressViewModel compactVm, string command)
    {
        if (compactVm.State == CompactWindowState.MissingOfficeTool)
        {
            var vm = new MainWindowViewModel();
            vm.Convert.PrepareRerun(command, compactVm.Files);
            return vm;
        }

        if (compactVm.State == CompactWindowState.HasSkipped)
        {
            var skipped = compactVm.Execution.ResultItems
                .Where(r => r.IsSkipped)
                .Select(r => r.FullPath)
                .Distinct()
                .ToList();
            var vm = new MainWindowViewModel();
            vm.Convert.PrepareRerun(command, skipped.Count > 0 ? skipped : compactVm.Files);
            return vm;
        }

        var sharedVm = new MainWindowViewModel(compactVm.Execution);
        sharedVm.Convert.AttachSharedExecution(command, compactVm.Files, compactVm.Execution.IsRunning);
        return sharedVm;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "Startup window initialization and action routing.")]
    private static void OpenNormalMainWindow(
        IClassicDesktopStyleApplicationLifetime desktop,
        StartupArguments startup)
    {
        SystemPrinterDiscoveryService.WarmUp();
        var vm = new MainWindowViewModel();
        if (startup.ShowTaskId is { Length: > 0 } taskId)
        {
            vm.History.ShowTask(taskId);
            vm.CurrentPage = MainPage.History;
        }
        else if (startup.Files.Count > 0)
        {
            vm.Convert.AddFiles(startup.Files);
            if (Environment.GetEnvironmentVariable("CLICKRA_PROBE_PAGE") is { } probePage)
            {
                string? targetCommand = probePage.ToLowerInvariant() switch
                {
                    "split" or "split-zoom" => "split-pdf",
                    "print" or "print-zoom" or "print-submit" or "print-duplex" => "print-pdf",
                    _ => null,
                };
                if (targetCommand is not null &&
                    vm.Convert.AvailableActions.FirstOrDefault(a => a.Command == targetCommand) is { } action)
                {
                    vm.Convert.SelectAction(action);
                    if (probePage.Equals("split-zoom", StringComparison.OrdinalIgnoreCase))
                    {
                        _ = System.Threading.Tasks.Task.Run(async () =>
                        {
                            for (int i = 0; i < 40; i++)
                            {
                                await System.Threading.Tasks.Task.Delay(100).ConfigureAwait(false);
                                bool opened = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                {
                                    if (desktop.MainWindow is not { } win) return false;
                                    var border = Avalonia.VisualTree.VisualExtensions
                                        .GetVisualDescendants(win)
                                        .OfType<Avalonia.Controls.Border>()
                                        .FirstOrDefault(b => b.DataContext is SplitPageViewModel);
                                    if (border is null) return false;
                                    var pointer = new Avalonia.Input.Pointer(1, Avalonia.Input.PointerType.Mouse, true);
                                    var pressedArgs = new Avalonia.Input.PointerPressedEventArgs(
                                        border, pointer, border, new Point(20, 20),
                                        (ulong)Environment.TickCount64,
                                        new Avalonia.Input.PointerPointProperties(Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PointerUpdateKind.LeftButtonPressed),
                                        Avalonia.Input.KeyModifiers.None,
                                        clickCount: 2);
                                    border.RaiseEvent(pressedArgs);
                                    border.RaiseEvent(new Avalonia.Input.TappedEventArgs(Avalonia.Input.InputElement.DoubleTappedEvent, pressedArgs));
                                    return vm.Convert.IsZoomPreviewOpen;
                                });
                                if (opened) break;
                            }
                        });
                    }
                    else if (probePage.Equals("print-zoom", StringComparison.OrdinalIgnoreCase))
                    {
                        _ = System.Threading.Tasks.Task.Run(async () =>
                        {
                            for (int i = 0; i < 40; i++)
                            {
                                await System.Threading.Tasks.Task.Delay(100).ConfigureAwait(false);
                                bool opened = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                {
                                    if (desktop.MainWindow is not { } win) return false;
                                    var sheetCtrl = Avalonia.VisualTree.VisualExtensions
                                        .GetVisualDescendants(win)
                                        .OfType<Controls.PrintSheetControl>()
                                        .FirstOrDefault();
                                    if (sheetCtrl is null || vm.Convert.PrintPreview.CurrentSheet is null) return false;
                                    var pointer = new Avalonia.Input.Pointer(1, Avalonia.Input.PointerType.Mouse, true);
                                    sheetCtrl.RaiseEvent(new Avalonia.Input.PointerPressedEventArgs(
                                        sheetCtrl, pointer, sheetCtrl, new Point(20, 20),
                                        (ulong)Environment.TickCount64,
                                        new Avalonia.Input.PointerPointProperties(Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PointerUpdateKind.LeftButtonPressed),
                                        Avalonia.Input.KeyModifiers.None,
                                        clickCount: 2));
                                    return vm.Convert.IsZoomPreviewOpen;
                                });
                                if (opened) break;
                            }
                        });
                    }
                    else if (probePage.Equals("print-submit", StringComparison.OrdinalIgnoreCase))
                    {
                        _ = System.Threading.Tasks.Task.Run(async () =>
                        {
                            await System.Threading.Tasks.Task.Delay(800).ConfigureAwait(false);
                            Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = vm.Convert.StartConversionAsync());
                        });
                    }
                    else if (probePage.Equals("print-duplex", StringComparison.OrdinalIgnoreCase))
                    {
                        _ = System.Threading.Tasks.Task.Run(async () =>
                        {
                            for (int i = 0; i < 30; i++)
                            {
                                bool done = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
                                {
                                    if (!vm.Convert.Options.HasPrinters) return false;
                                    if (vm.Convert.Options.CanDuplex)
                                        vm.Convert.Options.DuplexIndex = 1;
                                    if (desktop.MainWindow is { } mainWin)
                                    {
                                        var sv = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(mainWin)
                                            .OfType<Views.Controls.PrintOptionsView>()
                                            .SelectMany(v => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(v).OfType<Avalonia.Controls.ScrollViewer>())
                                            .FirstOrDefault();
                                        if (sv is not null)
                                            sv.Offset = new Avalonia.Vector(0, 140);
                                    }
                                    return true;
                                });
                                if (done) break;
                                await System.Threading.Tasks.Task.Delay(150).ConfigureAwait(false);
                            }
                        });
                    }
                }
            }
        }
        else if (Environment.GetEnvironmentVariable("CLICKRA_PROBE_PAGE") is { } probePage
            && probePage.StartsWith("settings", StringComparison.OrdinalIgnoreCase))
        {
            vm.CurrentPage = MainPage.Settings;
        }

        desktop.MainWindow = new MainWindow { DataContext = vm };

        if (OperatingSystem.IsLinux() && Environment.ProcessPath is { Length: > 0 } processPath)
        {
            try
            {
                Clickra.Core.Modules.Sys.Settings.Application.LinuxContextMenuService.RefreshExecutablePathIfInstalled(
                    processPath,
                    Clickra.Desktop.L10n.Strings.T("ui_context_menu_entry"));
            }
            catch
            {
                // Best-effort path refresh on Linux launch.
            }
        }
    }
}
