using System;
using System.Threading;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// Headless LibreOffice CLI conversion strategy for every platform.
/// </summary>
internal sealed class LibreOfficeConversionStrategy : IOfficeConversionStrategy
{
    public string EngineName => ClickraSettings.OfficeEngineLibreOffice;

    public bool CanConvert(string appType) => LibreOfficeHelper.CanConvert(appType);

    public bool IsReady(string appType, OfficeConversionSettings settings) =>
        !string.IsNullOrWhiteSpace(LibreOfficeHelper.GetResolvedExecutablePath(
            settings.LibreOfficeRemovalPendingRestart,
            settings.LibreOfficePath));

    public void Convert(
        OfficeConversionRequest request,
        OfficeConversionSettings settings,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        using (OfficeEngineLock.AcquireLibreOffice(
            request,
            settings.Language,
            onProgress,
            cancellationToken))
        {
            LibreOfficeHelper.Convert(request, settings, onProgress, cancellationToken);
        }
    }
}
