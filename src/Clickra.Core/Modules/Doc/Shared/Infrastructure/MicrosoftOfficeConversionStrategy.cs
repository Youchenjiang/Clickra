using System;
using System.Threading;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// Windows-only Microsoft Office COM interop conversion strategy.
/// </summary>
internal sealed class MicrosoftOfficeConversionStrategy : IOfficeConversionStrategy
{
    private readonly OfficeExportRunner _runner;
    private readonly Func<string, bool> _isInstalled;
    private readonly bool _isSupportedPlatform;

    public MicrosoftOfficeConversionStrategy()
        : this(OfficeExportRunner.Default, OfficeEngineDetector.IsMicrosoftOfficeReady, OperatingSystem.IsWindows())
    {
    }

    internal MicrosoftOfficeConversionStrategy(
        OfficeExportRunner runner,
        Func<string, bool> isInstalled,
        bool isSupportedPlatform)
    {
        _runner = runner;
        _isInstalled = isInstalled;
        _isSupportedPlatform = isSupportedPlatform;
    }

    public string EngineName => ClickraSettings.OfficeEngineMicrosoft;

    public bool CanConvert(string appType) =>
        _isSupportedPlatform && (appType is "Word" or "PowerPoint" or "Excel");

    public bool IsReady(string appType, OfficeConversionSettings settings) =>
        _isSupportedPlatform && _isInstalled(appType);

    public void ConvertToPdf(
        OfficeConversionRequest request,
        OfficeConversionSettings settings,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        if (!_isSupportedPlatform)
        {
            throw new PlatformNotSupportedException("Microsoft Office COM conversion is only supported on Windows.");
        }

        if (string.Equals(request.AppType, "PowerPoint", StringComparison.OrdinalIgnoreCase))
        {
            using (OfficeEngineLock.AcquirePowerPoint(
                request,
                settings.Language,
                onProgress,
                cancellationToken))
            {
                PowerShellHelper.ExportMicrosoftOfficeToPdf(request, settings.Language, onProgress, cancellationToken);
            }
            return;
        }

        if (string.Equals(request.AppType, "Excel", StringComparison.OrdinalIgnoreCase))
        {
            PowerShellHelper.ExportMicrosoftOfficeToPdf(request, settings.Language, onProgress, cancellationToken);
            return;
        }

        _runner.Run(request, settings.Language, onProgress, cancellationToken);
    }
}
