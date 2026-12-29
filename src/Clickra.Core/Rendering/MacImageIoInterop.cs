#if !WINDOWS
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Clickra.Core.Rendering;

/// <summary>
/// Private P/Invoke wrapper for macOS ImageIO (HEIC input/output and TIFF input).
/// All native calls are guarded by <see cref="OperatingSystem.IsMacOS"/>.
/// </summary>
internal static class MacImageIoInterop
{
    private const string ImageIoFramework = "/System/Library/Frameworks/ImageIO.framework/ImageIO";
    private const string CoreFoundationFramework = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphicsFramework = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private const uint KcfStringEncodingUtf8 = 0x08000100;
    private const int KcfNumberDoubleType = 13;
    private const int KcfNumberSInt32Type = 3;
    private const uint KcgImageAlphaPremultipliedLast = 1;
    private const uint KcgBitmapByteOrder32Big = 4 << 12;

    public const string UtiHeic = "public.heic";
    public const string UtiTiff = "public.tiff";

    public static bool IsSupported => OperatingSystem.IsMacOS();

    [DllImport(CoreFoundationFramework)]
    private static extern void CFRelease(IntPtr cf);

    [DllImport(CoreFoundationFramework)]
    private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, string cStr, uint encoding);

    [DllImport(CoreFoundationFramework)]
    private static extern nint CFArrayGetCount(IntPtr theArray);

    [DllImport(CoreFoundationFramework)]
    private static extern IntPtr CFArrayGetValueAtIndex(IntPtr theArray, nint idx);

    [DllImport(CoreFoundationFramework)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CFEqual(IntPtr cf1, IntPtr cf2);

    [DllImport(CoreFoundationFramework)]
    private static extern IntPtr CFURLCreateFromFileSystemRepresentation(
        IntPtr allocator, byte[] buffer, nint bufLen, [MarshalAs(UnmanagedType.I1)] bool isDirectory);

    [DllImport(CoreFoundationFramework)]
    private static extern IntPtr CFDictionaryCreate(
        IntPtr allocator, IntPtr[] keys, IntPtr[] values, nint numValues, IntPtr keyCallBacks, IntPtr valueCallBacks);

    [DllImport(CoreFoundationFramework)]
    private static extern IntPtr CFNumberCreate(IntPtr allocator, int theType, ref int valuePtr);

    [DllImport(CoreFoundationFramework)]
    private static extern IntPtr CFNumberCreate(IntPtr allocator, int theType, ref double valuePtr);

    [DllImport(ImageIoFramework)]
    private static extern IntPtr CGImageSourceCreateWithURL(IntPtr url, IntPtr options);

    [DllImport(ImageIoFramework)]
    private static extern nuint CGImageSourceGetCount(IntPtr isrc);

    [DllImport(ImageIoFramework)]
    private static extern IntPtr CGImageSourceCreateImageAtIndex(IntPtr isrc, nuint index, IntPtr options);

    [DllImport(ImageIoFramework)]
    private static extern IntPtr CGImageSourceCreateThumbnailAtIndex(IntPtr isrc, nuint index, IntPtr options);

    [DllImport(ImageIoFramework)]
    private static extern IntPtr CGImageDestinationCopyTypeIdentifiers();

    [DllImport(ImageIoFramework)]
    private static extern IntPtr CGImageSourceCopyTypeIdentifiers();

    [DllImport(ImageIoFramework)]
    private static extern IntPtr CGImageDestinationCreateWithURL(IntPtr url, IntPtr type, nuint count, IntPtr options);

    [DllImport(ImageIoFramework)]
    private static extern void CGImageDestinationAddImage(IntPtr idst, IntPtr image, IntPtr properties);

    [DllImport(ImageIoFramework)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGImageDestinationFinalize(IntPtr idst);

    [DllImport(CoreGraphicsFramework)]
    private static extern nuint CGImageGetWidth(IntPtr image);

    [DllImport(CoreGraphicsFramework)]
    private static extern nuint CGImageGetHeight(IntPtr image);

    [DllImport(CoreGraphicsFramework)]
    private static extern void CGImageRelease(IntPtr image);

    [DllImport(CoreGraphicsFramework)]
    private static extern IntPtr CGColorSpaceCreateWithName(IntPtr name);

    [DllImport(CoreGraphicsFramework)]
    private static extern void CGColorSpaceRelease(IntPtr space);

    [DllImport(CoreGraphicsFramework)]
    private static extern IntPtr CGBitmapContextCreate(
        IntPtr data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow,
        IntPtr space, uint bitmapInfo);

    [DllImport(CoreGraphicsFramework)]
    private static extern void CGContextDrawImage(IntPtr c, CGRect rect, IntPtr image);

    [DllImport(CoreGraphicsFramework)]
    private static extern void CGContextRelease(IntPtr c);

    [DllImport(CoreGraphicsFramework)]
    private static extern IntPtr CGDataProviderCreateWithData(
        IntPtr info, IntPtr data, nuint size, IntPtr releaseData);

    [DllImport(CoreGraphicsFramework)]
    private static extern void CGDataProviderRelease(IntPtr provider);

    [DllImport(CoreGraphicsFramework)]
    private static extern IntPtr CGImageCreate(
        nuint width, nuint height, nuint bitsPerComponent, nuint bitsPerPixel, nuint bytesPerRow,
        IntPtr space, uint bitmapInfo, IntPtr provider, IntPtr decode,
        [MarshalAs(UnmanagedType.I1)] bool shouldInterpolate, int intent);

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint { public double X; public double Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGSize { public double Width; public double Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CGRect { public CGPoint Origin; public CGSize Size; }

    private static IntPtr GetSymbolPtr(string libraryPath, string symbolName)
    {
        if (NativeLibrary.TryLoad(libraryPath, out IntPtr lib) &&
            NativeLibrary.TryGetExport(lib, symbolName, out IntPtr sym))
        {
            return Marshal.ReadIntPtr(sym);
        }
        return IntPtr.Zero;
    }

    private static bool TypeListContains(IntPtr cfArray, string uti)
    {
        if (cfArray == IntPtr.Zero)
            return false;
        IntPtr target = CFStringCreateWithCString(IntPtr.Zero, uti, KcfStringEncodingUtf8);
        if (target == IntPtr.Zero)
            return false;
        try
        {
            nint count = CFArrayGetCount(cfArray);
            for (nint i = 0; i < count; i++)
            {
                IntPtr item = CFArrayGetValueAtIndex(cfArray, i);
                if (item != IntPtr.Zero && CFEqual(item, target))
                    return true;
            }
            return false;
        }
        finally
        {
            CFRelease(target);
        }
    }

    internal static bool CanDecodeUti(string uti)
    {
        if (!IsSupported)
            return false;
        IntPtr list = CGImageSourceCopyTypeIdentifiers();
        try
        {
            return TypeListContains(list, uti);
        }
        finally
        {
            if (list != IntPtr.Zero) CFRelease(list);
        }
    }

    internal static bool CanEncodeUti(string uti)
    {
        if (!IsSupported)
            return false;
        IntPtr list = CGImageDestinationCopyTypeIdentifiers();
        try
        {
            return TypeListContains(list, uti);
        }
        finally
        {
            if (list != IntPtr.Zero) CFRelease(list);
        }
    }

    internal static bool CanDecodeHeic() => CanDecodeUti(UtiHeic);
    internal static bool CanEncodeHeic() => CanEncodeUti(UtiHeic);

    private static void SafeCfRelease(IntPtr cf)
    {
        if (cf != IntPtr.Zero) CFRelease(cf);
    }

    private static IntPtr CreateSrgbColorSpace()
    {
        IntPtr srgbName = GetSymbolPtr(CoreGraphicsFramework, "kCGColorSpaceSRGB");
        return srgbName != IntPtr.Zero ? CGColorSpaceCreateWithName(srgbName) : IntPtr.Zero;
    }

    private static byte[] RenderImageToUnpremulBgra(IntPtr cgImage, out int width, out int height)
    {
        width = checked((int)CGImageGetWidth(cgImage));
        height = checked((int)CGImageGetHeight(cgImage));
        if (width <= 0 || height <= 0)
            throw new InvalidDataException($"Decoded image has invalid dimensions: {width}x{height}");

        IntPtr srgb = CreateSrgbColorSpace();
        if (srgb == IntPtr.Zero)
            throw new InvalidOperationException("Unable to create sRGB CGColorSpace.");

        IntPtr ctx = IntPtr.Zero;
        GCHandle buffer = default;
        try
        {
            int stride = checked(width * 4);
            byte[] rgba = new byte[checked(stride * height)];
            // CoreGraphics retains the pointer beyond CGBitmapContextCreate.
            buffer = GCHandle.Alloc(rgba, GCHandleType.Pinned);
            ctx = CGBitmapContextCreate(buffer.AddrOfPinnedObject(), (nuint)width, (nuint)height, 8, (nuint)stride, srgb,
                KcgImageAlphaPremultipliedLast | KcgBitmapByteOrder32Big);
            if (ctx == IntPtr.Zero)
                throw new InvalidOperationException("Unable to create CGBitmapContext.");

            var rect = new CGRect { Origin = default, Size = new CGSize { Width = width, Height = height } };
            CGContextDrawImage(ctx, rect, cgImage);
            return ConvertPremulRgbaToUnpremulBgra(rgba, width, height);
        }
        finally
        {
            if (ctx != IntPtr.Zero) CGContextRelease(ctx);
            if (buffer.IsAllocated) buffer.Free();
            CGColorSpaceRelease(srgb);
        }
    }

    internal static byte[] DecodeFileToBgra32(string filePath, out int width, out int height)
    {
        if (!IsSupported)
            throw new PlatformNotSupportedException("ImageIO is only available on macOS.");
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Image file not found.", filePath);

        byte[] pathBytes = Encoding.UTF8.GetBytes(filePath);
        IntPtr cfUrl = CFURLCreateFromFileSystemRepresentation(IntPtr.Zero, pathBytes, pathBytes.Length, false);
        if (cfUrl == IntPtr.Zero)
            throw new InvalidDataException($"Unable to create CFURL for {filePath}");

        IntPtr source = IntPtr.Zero;
        IntPtr cgImage = IntPtr.Zero;
        IntPtr cfOpts = IntPtr.Zero;
        try
        {
            source = CGImageSourceCreateWithURL(cfUrl, IntPtr.Zero);
            if (source == IntPtr.Zero || CGImageSourceGetCount(source) == 0)
                throw new InvalidDataException($"Unable to decode image source: {filePath}");

            cgImage = CreateOrientedImage(source, out cfOpts);
            if (cgImage == IntPtr.Zero)
                throw new InvalidDataException($"Unable to create CGImage from source: {filePath}");

            return RenderImageToUnpremulBgra(cgImage, out width, out height);
        }
        finally
        {
            if (cgImage != IntPtr.Zero) CGImageRelease(cgImage);
            SafeCfRelease(cfOpts);
            SafeCfRelease(source);
            CFRelease(cfUrl);
        }
    }

    private static IntPtr CreateOrientedImage(IntPtr source, out IntPtr cfOpts)
    {
        cfOpts = IntPtr.Zero;
        IntPtr baseImage = CGImageSourceCreateImageAtIndex(source, 0, IntPtr.Zero);
        if (baseImage == IntPtr.Zero)
            return IntPtr.Zero;

        int maxDim = (int)Math.Max(CGImageGetWidth(baseImage), CGImageGetHeight(baseImage));
        CGImageRelease(baseImage);

        IntPtr kAlways = GetSymbolPtr(ImageIoFramework, "kCGImageSourceCreateThumbnailFromImageAlways");
        IntPtr kTransform = GetSymbolPtr(ImageIoFramework, "kCGImageSourceCreateThumbnailWithTransform");
        IntPtr kMaxSize = GetSymbolPtr(ImageIoFramework, "kCGImageSourceThumbnailMaxPixelSize");
        IntPtr kTrue = GetSymbolPtr(CoreFoundationFramework, "kCFBooleanTrue");

        if (kAlways == IntPtr.Zero || kTransform == IntPtr.Zero || kMaxSize == IntPtr.Zero || kTrue == IntPtr.Zero || maxDim <= 0)
            return CGImageSourceCreateImageAtIndex(source, 0, IntPtr.Zero);

        IntPtr cfMax = CFNumberCreate(IntPtr.Zero, KcfNumberSInt32Type, ref maxDim);
        if (cfMax == IntPtr.Zero)
            return CGImageSourceCreateImageAtIndex(source, 0, IntPtr.Zero);

        try
        {
            IntPtr[] keys = [kAlways, kTransform, kMaxSize];
            IntPtr[] vals = [kTrue, kTrue, cfMax];
            cfOpts = CFDictionaryCreate(IntPtr.Zero, keys, vals, 3, IntPtr.Zero, IntPtr.Zero);
            IntPtr thumb = cfOpts != IntPtr.Zero ? CGImageSourceCreateThumbnailAtIndex(source, 0, cfOpts) : IntPtr.Zero;
            return thumb != IntPtr.Zero ? thumb : CGImageSourceCreateImageAtIndex(source, 0, IntPtr.Zero);
        }
        finally
        {
            CFRelease(cfMax);
        }
    }

    private static byte[] ConvertPremulRgbaToUnpremulBgra(byte[] rgba, int width, int height)
    {
        byte[] bgra = new byte[rgba.Length];
        int pixels = width * height;
        for (int i = 0; i < pixels; i++)
        {
            int off = i * 4;
            byte r = rgba[off];
            byte g = rgba[off + 1];
            byte b = rgba[off + 2];
            byte a = rgba[off + 3];
            if (a is > 0 and < 255)
            {
                r = (byte)Math.Min(255, (r * 255 + (a / 2)) / a);
                g = (byte)Math.Min(255, (g * 255 + (a / 2)) / a);
                b = (byte)Math.Min(255, (b * 255 + (a / 2)) / a);
            }
            bgra[off] = b;
            bgra[off + 1] = g;
            bgra[off + 2] = r;
            bgra[off + 3] = a;
        }
        return bgra;
    }

    private static IntPtr CreateQualityProperties(int quality, out IntPtr cfQuality)
    {
        cfQuality = IntPtr.Zero;
        double q = Math.Clamp(quality > 0 ? quality / 100.0 : 0.9, 0.01, 1.0);
        IntPtr kQuality = GetSymbolPtr(ImageIoFramework, "kCGImageDestinationLossyCompressionQuality");
        if (kQuality == IntPtr.Zero)
            return IntPtr.Zero;
        cfQuality = CFNumberCreate(IntPtr.Zero, KcfNumberDoubleType, ref q);
        return CFDictionaryCreate(IntPtr.Zero, [kQuality], [cfQuality], 1, IntPtr.Zero, IntPtr.Zero);
    }

    internal static void EncodeBgra32ToHeicFile(
        string outputPath, ReadOnlySpan<byte> bgra, int width, int height, int stride, int quality)
    {
        if (!IsSupported)
            throw new PlatformNotSupportedException("ImageIO is only available on macOS.");
        if (!CanEncodeHeic())
            throw new NotSupportedException("This macOS environment does not report HEIC encoding support via ImageIO.");

        byte[] pathBytes = Encoding.UTF8.GetBytes(outputPath);
        IntPtr cfUrl = CFURLCreateFromFileSystemRepresentation(IntPtr.Zero, pathBytes, pathBytes.Length, false);
        IntPtr cfUti = CFStringCreateWithCString(IntPtr.Zero, UtiHeic, KcfStringEncodingUtf8);
        if (cfUrl == IntPtr.Zero || cfUti == IntPtr.Zero)
        {
            SafeCfRelease(cfUrl);
            SafeCfRelease(cfUti);
            throw new InvalidOperationException("Unable to prepare CoreFoundation destination parameters.");
        }

        byte[] rgba = ConvertUnpremulBgraToPremulRgba(bgra, width, height, stride);
        GCHandle handle = GCHandle.Alloc(rgba, GCHandleType.Pinned);
        IntPtr provider = IntPtr.Zero;
        IntPtr srgb = IntPtr.Zero;
        IntPtr cgImage = IntPtr.Zero;
        IntPtr dest = IntPtr.Zero;
        IntPtr props = IntPtr.Zero;
        IntPtr cfQuality = IntPtr.Zero;

        try
        {
            provider = CGDataProviderCreateWithData(IntPtr.Zero, handle.AddrOfPinnedObject(), (nuint)rgba.Length, IntPtr.Zero);
            srgb = CreateSrgbColorSpace();
            cgImage = CGImageCreate((nuint)width, (nuint)height, 8, 32, (nuint)(width * 4), srgb,
                KcgImageAlphaPremultipliedLast | KcgBitmapByteOrder32Big, provider, IntPtr.Zero, false, 0);
            dest = CGImageDestinationCreateWithURL(cfUrl, cfUti, 1, IntPtr.Zero);
            if (cgImage == IntPtr.Zero || dest == IntPtr.Zero)
                throw new InvalidOperationException("Unable to initialize ImageIO HEIC destination.");

            props = CreateQualityProperties(quality, out cfQuality);
            CGImageDestinationAddImage(dest, cgImage, props);
            if (!CGImageDestinationFinalize(dest))
                throw new IOException($"ImageIO failed to finalize HEIC output: {outputPath}");
        }
        finally
        {
            SafeCfRelease(props);
            SafeCfRelease(cfQuality);
            SafeCfRelease(dest);
            if (cgImage != IntPtr.Zero) CGImageRelease(cgImage);
            if (srgb != IntPtr.Zero) CGColorSpaceRelease(srgb);
            if (provider != IntPtr.Zero) CGDataProviderRelease(provider);
            handle.Free();
            CFRelease(cfUti);
            CFRelease(cfUrl);
        }
    }

    private static byte[] ConvertUnpremulBgraToPremulRgba(ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        int dstStride = width * 4;
        byte[] rgba = new byte[dstStride * height];
        for (int y = 0; y < height; y++)
        {
            int srcRow = y * stride;
            int dstRow = y * dstStride;
            for (int x = 0; x < width; x++)
            {
                int s = srcRow + x * 4;
                int d = dstRow + x * 4;
                byte b = bgra[s];
                byte g = bgra[s + 1];
                byte r = bgra[s + 2];
                byte a = bgra[s + 3];
                if (a < 255)
                {
                    r = (byte)((r * a + 127) / 255);
                    g = (byte)((g * a + 127) / 255);
                    b = (byte)((b * a + 127) / 255);
                }
                rgba[d] = r;
                rgba[d + 1] = g;
                rgba[d + 2] = b;
                rgba[d + 3] = a;
            }
        }
        return rgba;
    }
}
#endif
