namespace Clickra.Core.Modules.Doc.Shared.Application;

/// <summary>Tells which Office conversion engines this computer has. Tests replace it with a fixed answer.</summary>
public interface IOfficeEngineSource
{
    /// <summary>Whether Microsoft Word, Excel or PowerPoint is installed.</summary>
    bool IsMicrosoftOfficeReady(string appType);

    /// <summary>Whether a usable LibreOffice is installed.</summary>
    bool IsLibreOfficeReady(bool removalPending, string configuredPath);
}
