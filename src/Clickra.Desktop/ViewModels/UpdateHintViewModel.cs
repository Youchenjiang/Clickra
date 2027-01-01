using System.Threading.Tasks;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Updates.Application;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

/// <summary>
/// The quiet line in the top row that says a newer version can be downloaded. Only on macOS and Linux: on Windows
/// the Microsoft Store updates Clickra by itself.
/// </summary>
public sealed class UpdateHintViewModel(DesktopServices services) : ViewModelBase
{
    private string? _newVersion;
    private int _newestCheck;

    /// <summary>Whether this system needs the hint, and the setting that turns it off.</summary>
    public static bool IsNeededOn(DesktopPlatform platform) => platform is DesktopPlatform.MacOS or DesktopPlatform.Linux;

    public bool IsVisible => _newVersion is not null;

    public string Text => _newVersion is null ? "" : Strings.F("ui_update_available", ("version", _newVersion));

    /// <summary>Asks once whether there is a newer version. Goes online only where it is needed and allowed.</summary>
    public async Task CheckAsync()
    {
        int check = ++_newestCheck;
        string? found = IsAllowed ? await services.Releases.FindNewerAsync(ExternalOpen.AppVersion) : null;
        if (check != _newestCheck) return; // a later check has the answer
        _newVersion = IsAllowed ? found : null; // it may have been turned off while waiting
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsVisible));
    }

    public void OpenDownloadPage() => services.External.Open(ReleaseCheck.LatestReleaseUrl);

    private bool IsAllowed => IsNeededOn(services.Platform) && SettingsController.CheckForUpdates;
}
