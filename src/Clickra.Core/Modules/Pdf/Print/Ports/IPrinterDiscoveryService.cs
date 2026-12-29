#if WINDOWS
using System.Drawing.Printing;
#endif

namespace Clickra.Core.Modules.Pdf.Print.Ports;

/// <summary>
/// Provides printer discovery and paper size query services.
/// </summary>
public interface IPrinterDiscoveryService
{
    /// <summary>
    /// Whether the printers are already known, so that a list can be shown without waiting.
    /// </summary>
    bool HasCache => true;

    /// <summary>
    /// Looks the printers up in the background, so that the first list appears at once.
    /// </summary>
    void WarmUp()
    {
    }

    /// <summary>
    /// Gets all installed printer names.
    /// </summary>
    IReadOnlyList<string> GetInstalledPrinters();

    /// <summary>
    /// Gets the name of the system default printer, or null if none is installed.
    /// </summary>
    string? GetDefaultPrinter();

    /// <summary>
    /// Checks whether the specified printer exists.
    /// </summary>
    bool IsPrinterInstalled(string printerName);

    /// <summary>
    /// Gets the supported paper size names for the specified printer (or default printer if null).
    /// </summary>
    IReadOnlyList<string> GetSupportedPaperSizes(string? printerName = null);

    /// <summary>
    /// Checks whether the specified printer (or default printer if null) supports duplex printing.
    /// </summary>
    bool CanDuplex(string? printerName = null);
}

/// <summary>
/// Default implementation of printer discovery backed by System.Drawing.Printing.PrinterSettings.
/// </summary>
public sealed class SystemPrinterDiscoveryService : IPrinterDiscoveryService
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<string>> PaperSizesCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> DuplexCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);

    private static class CacheHolder
    {
        private static volatile IReadOnlyList<string>? s_installedPrinters;
        private static volatile string? s_defaultPrinter;
        private static DateTime s_lastRefreshUtc = DateTime.MinValue;
        internal static readonly object SyncLock = new();

        internal static IReadOnlyList<string>? InstalledPrinters => s_installedPrinters;
        internal static string? DefaultPrinter => s_defaultPrinter;

        internal static bool IsCacheAvailable => s_installedPrinters != null && (DateTime.UtcNow - s_lastRefreshUtc) < CacheTtl;
        internal static bool IsCacheValid => s_installedPrinters != null && (DateTime.UtcNow - s_lastRefreshUtc) < CacheTtl;
        internal static bool IsDefaultCacheValid => s_defaultPrinter != null && (DateTime.UtcNow - s_lastRefreshUtc) < CacheTtl;

        internal static void SetInstalledPrinters(IReadOnlyList<string> list)
        {
            s_installedPrinters = list;
            s_lastRefreshUtc = DateTime.UtcNow;
        }

        internal static void SetDefaultPrinter(string? name)
        {
            s_defaultPrinter = name;
        }
    }

    public bool HasCache => CacheHolder.IsCacheAvailable;

    public void WarmUp()
    {
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                GetInstalledPrinters();
                var def = GetDefaultPrinter();
                if (!string.IsNullOrEmpty(def))
                {
                    CanDuplex(def);
                    GetSupportedPaperSizes(def);
                }
            }
            catch
            {
                // Best effort background warm-up
            }
        });
    }

    public IReadOnlyList<string> GetInstalledPrinters()
    {
        if (CacheHolder.IsCacheValid)
        {
            return CacheHolder.InstalledPrinters!;
        }

        lock (CacheHolder.SyncLock)
        {
            if (CacheHolder.IsCacheValid)
            {
                return CacheHolder.InstalledPrinters!;
            }

            var list = new List<string>();
#if WINDOWS
            foreach (string printer in PrinterSettings.InstalledPrinters)
            {
                if (!string.IsNullOrWhiteSpace(printer))
                {
                    list.Add(printer);
                }
            }
#else
            list.AddRange(CupsPrinterDiscoveryService.GetInstalledPrinters());
#endif
            CacheHolder.SetInstalledPrinters(list);
            return list;
        }
    }

    public string? GetDefaultPrinter()
    {
        if (CacheHolder.IsDefaultCacheValid)
        {
            return CacheHolder.DefaultPrinter;
        }

        try
        {
#if WINDOWS
            var settings = new PrinterSettings();
            string? name = settings.IsValid ? settings.PrinterName : null;
#else
            string? name = CupsPrinterDiscoveryService.GetDefaultPrinter();
#endif
            CacheHolder.SetDefaultPrinter(name);
            return name;
        }
        catch
        {
            return null;
        }
    }

    public bool IsPrinterInstalled(string printerName)
    {
        if (string.IsNullOrWhiteSpace(printerName)) return false;
        return GetInstalledPrinters().Any(p => string.Equals(p, printerName, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<string> GetSupportedPaperSizes(string? printerName = null)
    {
        string key = printerName?.Trim() ?? string.Empty;
        return PaperSizesCache.GetOrAdd(key, QuerySupportedPaperSizes);
    }

    public bool CanDuplex(string? printerName = null)
    {
        string key = printerName?.Trim() ?? string.Empty;
        return DuplexCache.GetOrAdd(key, QueryCanDuplex);
    }

    private static IReadOnlyList<string> QuerySupportedPaperSizes(string key)
    {
#if WINDOWS
        try
        {
            var settings = new PrinterSettings();
            if (!string.IsNullOrWhiteSpace(key))
            {
                settings.PrinterName = key;
            }

            if (!settings.IsValid) return Array.Empty<string>();

            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<string>();
            foreach (PaperSize paper in settings.PaperSizes)
            {
                if (!string.IsNullOrWhiteSpace(paper.PaperName) && set.Add(paper.PaperName))
                {
                    list.Add(paper.PaperName);
                }
            }
            return list;
        }
        catch
        {
            return Array.Empty<string>();
        }
#else
        return CupsPrinterDiscoveryService.GetSupportedPaperSizes(key);
#endif
    }

    private static bool QueryCanDuplex(string key)
    {
#if WINDOWS
        try
        {
            var settings = new PrinterSettings();
            if (!string.IsNullOrWhiteSpace(key))
            {
                settings.PrinterName = key;
            }
            return settings.IsValid && settings.CanDuplex;
        }
        catch
        {
            return false;
        }
#else
        return CupsPrinterDiscoveryService.CanDuplex(key);
#endif
    }
}
