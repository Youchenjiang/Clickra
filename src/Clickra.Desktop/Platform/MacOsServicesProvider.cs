using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Clickra.Core.Diagnostics;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;

namespace Clickra.Desktop.Platform;

/// <summary>
/// Registers an Objective-C <c>NSServices</c> provider on macOS via NativeAOT-safe
/// libobjc P/Invoke so Finder and <c>NSPerformService</c> can send files to Clickra.
/// </summary>
[SupportedOSPlatform("macos")]
internal static partial class MacOsServicesProvider
{
    private const string ObjCLib = "/usr/lib/libobjc.A.dylib";
    private const string AppKitLib = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string FoundationLib = "/System/Library/Frameworks/Foundation.framework/Foundation";
    private const string LogCategory = "MacOsServices";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ProcessFilesCallback(IntPtr self, IntPtr cmd, IntPtr pboard, IntPtr userData, IntPtr errorOut);

    private static readonly ProcessFilesCallback ProcessFilesDelegate = OnProcessFiles;
    private static IntPtr _providerInstance;
    private static bool _registered;

    [LibraryImport(ObjCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_getClass(string name);

    [LibraryImport(ObjCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr sel_registerName(string name);

    [LibraryImport(ObjCLib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr objc_allocateClassPair(IntPtr superclass, string name, nuint extraBytes);

    [LibraryImport(ObjCLib)]
    private static partial void objc_registerClassPair(IntPtr cls);

    [LibraryImport(ObjCLib, StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool class_addMethod(IntPtr cls, IntPtr sel, IntPtr imp, string types);

    [LibraryImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendIntPtr(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendIntPtr_IntPtr(IntPtr receiver, IntPtr selector, IntPtr arg1);

    [LibraryImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static partial void SendVoid_IntPtr(IntPtr receiver, IntPtr selector, IntPtr arg1);

    [LibraryImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static partial void SendVoid_Bool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool arg1);

    [LibraryImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static partial nuint SendNUInt(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjCLib, EntryPoint = "objc_msgSend")]
    private static partial IntPtr SendIntPtr_NUInt(IntPtr receiver, IntPtr selector, nuint index);

    [LibraryImport(AppKitLib)]
    private static partial void NSUpdateDynamicServices();

    [LibraryImport(FoundationLib)]
    private static partial IntPtr NSStringFromClass(IntPtr cls);

    public static void Register()
    {
        if (!OperatingSystem.IsMacOS() || _registered)
            return;

        try
        {
            IntPtr nsObject = objc_getClass("NSObject");
            IntPtr nsAppCls = objc_getClass("NSApplication");
            if (nsObject == IntPtr.Zero || nsAppCls == IntPtr.Zero)
                return;

            IntPtr providerCls = objc_getClass("ClickraServicesProvider");
            if (providerCls == IntPtr.Zero)
            {
                providerCls = objc_allocateClassPair(nsObject, "ClickraServicesProvider", 0);
                if (providerCls == IntPtr.Zero)
                    return;

                IntPtr selProcess = sel_registerName("processFiles:userData:error:");
                IntPtr fp = Marshal.GetFunctionPointerForDelegate(ProcessFilesDelegate);
                class_addMethod(providerCls, selProcess, fp, "v@:@@^@");
                objc_registerClassPair(providerCls);
            }

            IntPtr alloc = SendIntPtr(providerCls, sel_registerName("alloc"));
            _providerInstance = SendIntPtr(alloc, sel_registerName("init"));
            if (_providerInstance == IntPtr.Zero)
                return;

            IntPtr sharedApp = SendIntPtr(nsAppCls, sel_registerName("sharedApplication"));
            if (sharedApp != IntPtr.Zero)
            {
                SendVoid_IntPtr(sharedApp, sel_registerName("setServicesProvider:"), _providerInstance);
                NSUpdateDynamicServices();
                _registered = true;
                ClickraLog.Info(LogCategory, "Registered NSServices provider (processFiles:userData:error:)");
            }
        }
        catch (Exception ex)
        {
            ClickraLog.Error(LogCategory, "Failed to register NSServices provider", ex);
        }
    }

    private static void OnProcessFiles(IntPtr self, IntPtr cmd, IntPtr pboard, IntPtr userData, IntPtr errorOut)
    {
        try
        {
            List<string> paths = ExtractPathsFromPasteboard(pboard);
            ClickraLog.Info(LogCategory, $"Received NSServices call with {paths.Count} file(s)");
            if (paths.Count == 0)
                return;

            Dispatcher.UIThread.Post(() =>
            {
                if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
                    return;

                if (desktop.MainWindow is not MainWindow mainWin || mainWin.DataContext is not MainWindowViewModel vm)
                {
                    vm = new MainWindowViewModel();
                    mainWin = new MainWindow { DataContext = vm };
                    desktop.MainWindow = mainWin;
                }

                vm.CurrentPage = MainPage.Convert;
                vm.Convert.AddFiles(paths);
                mainWin.Show();
                mainWin.Activate();
                ActivateMacApp();
            });
        }
        catch (Exception ex)
        {
            ClickraLog.Error(LogCategory, "Error handling NSServices pasteboard", ex);
        }
    }

    private static void ActivateMacApp()
    {
        IntPtr nsAppCls = objc_getClass("NSApplication");
        IntPtr sharedApp = SendIntPtr(nsAppCls, sel_registerName("sharedApplication"));
        if (sharedApp != IntPtr.Zero)
            SendVoid_Bool(sharedApp, sel_registerName("activateIgnoringOtherApps:"), true);
    }

    private static List<string> ExtractPathsFromPasteboard(IntPtr pboard)
    {
        var result = new List<string>();
        if (pboard == IntPtr.Zero)
            return result;

        // 1. Classic NSFilenamesPboardType -> NSArray of POSIX path strings
        IntPtr filenamesType = CreateNsString("NSFilenamesPboardType");
        IntPtr propList = SendIntPtr_IntPtr(pboard, sel_registerName("propertyListForType:"), filenamesType);
        if (propList != IntPtr.Zero)
        {
            nuint count = SendNUInt(propList, sel_registerName("count"));
            IntPtr selObjectAtIndex = sel_registerName("objectAtIndex:");
            for (nuint i = 0; i < count; i++)
            {
                IntPtr nsStr = SendIntPtr_NUInt(propList, selObjectAtIndex, i);
                string? path = ReadNsString(nsStr);
                if (!string.IsNullOrWhiteSpace(path))
                    result.Add(path);
            }
        }

        if (result.Count > 0)
            return result;

        // 2. Modern pasteboardItems -> public.file-url -> NSURL.path
        ExtractFileUrlPaths(pboard, result);
        return result;
    }

    private static void ExtractFileUrlPaths(IntPtr pboard, List<string> result)
    {
        IntPtr items = SendIntPtr(pboard, sel_registerName("pasteboardItems"));
        if (items == IntPtr.Zero)
            return;

        nuint count = SendNUInt(items, sel_registerName("count"));
        IntPtr selObjectAtIndex = sel_registerName("objectAtIndex:");
        IntPtr selStringForType = sel_registerName("stringForType:");
        IntPtr fileUrlType = CreateNsString("public.file-url");
        IntPtr nsUrlCls = objc_getClass("NSURL");
        IntPtr selUrlWithString = sel_registerName("URLWithString:");
        IntPtr selPath = sel_registerName("path");

        for (nuint i = 0; i < count; i++)
        {
            IntPtr item = SendIntPtr_NUInt(items, selObjectAtIndex, i);
            IntPtr urlNsStr = SendIntPtr_IntPtr(item, selStringForType, fileUrlType);
            IntPtr nsUrl = urlNsStr != IntPtr.Zero ? SendIntPtr_IntPtr(nsUrlCls, selUrlWithString, urlNsStr) : IntPtr.Zero;
            IntPtr pathNsStr = nsUrl != IntPtr.Zero ? SendIntPtr(nsUrl, selPath) : IntPtr.Zero;
            string? path = ReadNsString(pathNsStr);
            if (!string.IsNullOrWhiteSpace(path))
                result.Add(path);
        }
    }

    private static IntPtr CreateNsString(string value)
    {
        IntPtr nsStringCls = objc_getClass("NSString");
        IntPtr utf8 = Marshal.StringToCoTaskMemUTF8(value);
        try
        {
            return SendIntPtr_IntPtr(nsStringCls, sel_registerName("stringWithUTF8String:"), utf8);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }

    private static string? ReadNsString(IntPtr nsStr)
    {
        if (nsStr == IntPtr.Zero)
            return null;
        IntPtr utf8Ptr = SendIntPtr(nsStr, sel_registerName("UTF8String"));
        return utf8Ptr == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(utf8Ptr);
    }
}
