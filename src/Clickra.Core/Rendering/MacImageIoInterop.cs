#if !WINDOWS
using System;
using System.Runtime.InteropServices;

namespace Clickra.Core.Rendering;

/// <summary>
/// Private P/Invoke wrapper for macOS ImageIO (HEIC input/output and TIFF input).
/// Only active when <see cref="OperatingSystem.IsMacOS"/> is true.
/// </summary>
internal static class MacImageIoInterop
{
    private const string ImageIoFramework = "/System/Library/Frameworks/ImageIO.framework/ImageIO";
    private const string CoreFoundationFramework = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public const string UtiHeic = "public.heic";
    public const string UtiTiff = "public.tiff";

    public static bool IsSupported => OperatingSystem.IsMacOS();

    [DllImport(CoreFoundationFramework, EntryPoint = "CFRelease")]
    private static extern void CFRelease(IntPtr cf);

    [DllImport(CoreFoundationFramework, EntryPoint = "CFStringCreateWithCString")]
    private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, string cStr, uint encoding);

    [DllImport(ImageIoFramework, EntryPoint = "CGImageSourceCreateWithURL")]
    private static extern IntPtr CGImageSourceCreateWithURL(IntPtr url, IntPtr options);

    [DllImport(ImageIoFramework, EntryPoint = "CGImageSourceGetCount")]
    private static extern nuint CGImageSourceGetCount(IntPtr isrc);

    [DllImport(ImageIoFramework, EntryPoint = "CGImageDestinationCreateWithURL")]
    private static extern IntPtr CGImageDestinationCreateWithURL(IntPtr url, IntPtr type, nuint count, IntPtr options);

    [DllImport(ImageIoFramework, EntryPoint = "CGImageDestinationFinalize")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGImageDestinationFinalize(IntPtr idst);

    /// <summary>
    /// Creates a UTF-8 CFString reference on macOS; caller must release with <see cref="Release"/>.
    /// </summary>
    internal static IntPtr CreateUtf8String(string value)
    {
        if (!IsSupported)
            throw new PlatformNotSupportedException("ImageIO is only available on macOS.");
        const uint kCFStringEncodingUTF8 = 0x08000100;
        return CFStringCreateWithCString(IntPtr.Zero, value, kCFStringEncodingUTF8);
    }

    internal static void Release(IntPtr cf)
    {
        if (IsSupported && cf != IntPtr.Zero)
            CFRelease(cf);
    }

    internal static nuint GetFrameCount(IntPtr imageSource) =>
        IsSupported && imageSource != IntPtr.Zero ? CGImageSourceGetCount(imageSource) : 0;

    internal static IntPtr OpenImageSource(IntPtr cfUrl) =>
        IsSupported && cfUrl != IntPtr.Zero ? CGImageSourceCreateWithURL(cfUrl, IntPtr.Zero) : IntPtr.Zero;

    internal static IntPtr CreateDestination(IntPtr cfUrl, IntPtr cfUti, nuint count = 1) =>
        IsSupported && cfUrl != IntPtr.Zero && cfUti != IntPtr.Zero
            ? CGImageDestinationCreateWithURL(cfUrl, cfUti, count, IntPtr.Zero)
            : IntPtr.Zero;

    internal static bool FinalizeDestination(IntPtr dest) =>
        IsSupported && dest != IntPtr.Zero && CGImageDestinationFinalize(dest);
}
#endif
