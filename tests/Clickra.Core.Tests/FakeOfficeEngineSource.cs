namespace Clickra.Core.Tests;

/// <summary>A computer with exactly the Office engines that a test names.</summary>
internal sealed class FakeOfficeEngineSource(bool libreOffice, params string[] microsoftApps) : IOfficeEngineSource
{
    public bool IsMicrosoftOfficeReady(string appType) => microsoftApps.Contains(appType, StringComparer.Ordinal);

    public bool IsLibreOfficeReady(bool removalPending, string configuredPath) => libreOffice && !removalPending;
}
