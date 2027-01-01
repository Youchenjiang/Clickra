using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Pdf.Print.Ports;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Updates.Application;

namespace Clickra.Desktop.ViewModels;

/// <summary>
/// What the view models ask this computer for. The app uses <see cref="Default"/>; tests pass stand-ins to
/// reach states that depend on the computer, such as one without a printer.
/// </summary>
public sealed record DesktopServices
{
    public static DesktopServices Default { get; } = new();

    public IPrinterDiscoveryService Printers { get; init; } = new SystemPrinterDiscoveryService();

    /// <summary>The Office engines to count on; null means the ones installed on this computer.</summary>
    public IOfficeEngineSource? OfficeEngines { get; init; }

    public IExternalOpener External { get; init; } = new ExternalOpener();

    /// <summary>The system this window runs on; tests pass another one to see its settings.</summary>
    public DesktopPlatform Platform { get; init; } = PlatformCapabilityCatalog.GetCurrentPlatform();

    public NewFeatureMarks NewFeatures { get; init; } = NewFeatureMarks.Default;

    public IReleaseCheck Releases { get; init; } = new ReleaseCheck();
}
