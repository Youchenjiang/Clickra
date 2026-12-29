using Clickra.Core.Modules.Pdf.Print.Ports;

namespace Clickra.Desktop.ViewModels;

/// <summary>
/// What the view models ask this computer for. The app uses <see cref="Default"/>; tests pass stand-ins to
/// reach states that depend on the computer, such as one without a printer.
/// </summary>
public sealed record DesktopServices
{
    public static DesktopServices Default { get; } = new();

    public IPrinterDiscoveryService Printers { get; init; } = new SystemPrinterDiscoveryService();

    public IExternalOpener External { get; init; } = new ExternalOpener();
}
