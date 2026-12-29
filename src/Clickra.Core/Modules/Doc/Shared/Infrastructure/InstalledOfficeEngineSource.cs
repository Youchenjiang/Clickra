using Clickra.Core.Modules.Doc.Shared.Application;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>The engines that are really installed on this computer.</summary>
internal sealed class InstalledOfficeEngineSource : IOfficeEngineSource
{
    public static InstalledOfficeEngineSource Instance { get; } = new();

    public bool IsMicrosoftOfficeReady(string appType) => OfficeEngineDetector.IsMicrosoftOfficeReady(appType);

    public bool IsLibreOfficeReady(bool removalPending, string configuredPath) =>
        OfficeEngineDetector.IsLibreOfficeReady(removalPending, configuredPath);
}
