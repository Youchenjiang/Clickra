#if WINDOWS
using System;
using System.Runtime.InteropServices;

namespace Clickra.Core.Rendering;

/// <summary>
/// NativeAOT-safe WIC COM vtable encoder for 1-channel Grayscale JPEG (<c>GUID_WICPixelFormat8bppGray</c>).
/// Neither GDI+ nor WinRT <c>Windows.Graphics.Imaging.BitmapEncoder</c> emits 1-channel Grayscale JPEGs.
/// </summary>
internal static class WicGrayscaleJpegEncoder
{
    private static readonly Guid ClsidWicImagingFactory = new("CACAF262-9370-4615-A13B-9F5539DA4C0A");
    private static readonly Guid IidWicImagingFactory = new("EC5EC8A9-C395-4314-9C77-54D7A935FF70");
    private static readonly Guid ContainerFormatJpeg = new("19E4A5AA-5662-4FC5-A0C0-1758028E1057");
    private static readonly Guid PixelFormat8bppGray = new("6FDDC324-4E03-4BFE-B185-3D77768DC908");

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseFn(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateEncoderFn(IntPtr self, ref Guid containerFormat, IntPtr vendor, out IntPtr encoder);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EncoderInitializeFn(IntPtr self, IntPtr stream, uint cacheOption);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateNewFrameFn(IntPtr self, out IntPtr frame, IntPtr encoderOptions);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FrameInitializeFn(IntPtr self, IntPtr encoderOptions);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetSizeFn(IntPtr self, uint width, uint height);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetPixelFormatFn(IntPtr self, ref Guid pixelFormat);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int WritePixelsFn(IntPtr self, uint lineCount, uint stride, uint bufferSize, byte[] pixels);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CommitFn(IntPtr self);

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(
        ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);

    [DllImport("ole32.dll")]
    private static extern int CreateStreamOnHGlobal(IntPtr hGlobal, [MarshalAs(UnmanagedType.Bool)] bool fDeleteOnRelease, out IntPtr ppstm);

    [DllImport("ole32.dll")]
    private static extern int GetHGlobalFromStream(IntPtr pstm, out IntPtr phglobal);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr hMem);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    public static byte[] Encode(int width, int height, byte[] grayPixels)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        int expected = checked(width * height);
        if (grayPixels == null || grayPixels.Length < expected)
            throw new ArgumentException($"Expected at least {expected} grayscale pixel bytes.", nameof(grayPixels));

        IntPtr factory = IntPtr.Zero;
        IntPtr stream = IntPtr.Zero;
        IntPtr encoder = IntPtr.Zero;
        IntPtr frame = IntPtr.Zero;

        try
        {
            Guid clsid = ClsidWicImagingFactory;
            Guid iid = IidWicImagingFactory;
            Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out factory));
            Marshal.ThrowExceptionForHR(CreateStreamOnHGlobal(IntPtr.Zero, true, out stream));

            Guid fmt = ContainerFormatJpeg;
            Marshal.ThrowExceptionForHR(Vtable<CreateEncoderFn>(factory, 8)(factory, ref fmt, IntPtr.Zero, out encoder));
            Marshal.ThrowExceptionForHR(Vtable<EncoderInitializeFn>(encoder, 3)(encoder, stream, 2));
            Marshal.ThrowExceptionForHR(Vtable<CreateNewFrameFn>(encoder, 10)(encoder, out frame, IntPtr.Zero));
            Marshal.ThrowExceptionForHR(Vtable<FrameInitializeFn>(frame, 3)(frame, IntPtr.Zero));
            Marshal.ThrowExceptionForHR(Vtable<SetSizeFn>(frame, 4)(frame, (uint)width, (uint)height));

            Guid pf = PixelFormat8bppGray;
            Marshal.ThrowExceptionForHR(Vtable<SetPixelFormatFn>(frame, 6)(frame, ref pf));
            Marshal.ThrowExceptionForHR(Vtable<WritePixelsFn>(frame, 10)(frame, (uint)height, (uint)width, (uint)(width * height), grayPixels));
            Marshal.ThrowExceptionForHR(Vtable<CommitFn>(frame, 12)(frame));
            Marshal.ThrowExceptionForHR(Vtable<CommitFn>(encoder, 11)(encoder));

            Marshal.ThrowExceptionForHR(GetHGlobalFromStream(stream, out IntPtr hGlobal));
            int size = checked((int)GlobalSize(hGlobal));
            IntPtr locked = GlobalLock(hGlobal);
            try
            {
                byte[] result = new byte[size];
                Marshal.Copy(locked, result, 0, size);
                return result;
            }
            finally
            {
                GlobalUnlock(hGlobal);
            }
        }
        finally
        {
            Release(frame);
            Release(encoder);
            Release(stream);
            Release(factory);
        }
    }

    private static T Vtable<T>(IntPtr comPtr, int slot) where T : Delegate
    {
        IntPtr vtbl = Marshal.ReadIntPtr(comPtr);
        IntPtr fnPtr = Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
    }

    private static void Release(IntPtr comPtr)
    {
        if (comPtr != IntPtr.Zero)
            Vtable<ReleaseFn>(comPtr, 2)(comPtr);
    }
}
#endif
