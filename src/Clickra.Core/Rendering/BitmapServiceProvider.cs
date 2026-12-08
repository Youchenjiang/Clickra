namespace Clickra.Core.Rendering;

/// <summary>Selects the active <see cref="IBitmapService"/> implementation for the host OS.</summary>
public static class BitmapServiceProvider
{
    private static IBitmapService? _current;

    /// <summary>Active bitmap service for the current process.</summary>
    public static IBitmapService Current
    {
        get => _current ??= CreateDefault();
        internal set => _current = value;
    }

    private static IBitmapService CreateDefault()
    {
#if WINDOWS
        return WindowsBitmapService.Instance;
#else
        return OperatingSystem.IsWindows()
            ? WindowsBitmapService.Instance
            : SkiaBitmapService.Instance;
#endif
    }
}
