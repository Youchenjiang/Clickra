namespace Clickra.Core.Rendering;

/// <summary>Selects the active <see cref="IPdfPageRenderer"/> implementation for the host OS.</summary>
public static class PdfPageRendererProvider
{
    private static IPdfPageRenderer? _current;

    /// <summary>Active PDF page renderer for the current process.</summary>
    public static IPdfPageRenderer Current
    {
        get => _current ??= CreateDefault();
        internal set => _current = value;
    }

    private static IPdfPageRenderer CreateDefault() =>
#if WINDOWS
        WindowsPdfPageRenderer.Instance;
#else
        OperatingSystem.IsWindows() ? WindowsPdfPageRenderer.Instance : PdfiumPdfPageRenderer.Instance;
#endif
}
