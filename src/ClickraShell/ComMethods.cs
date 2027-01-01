using System;
using System.IO;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using Clickra.Shared;

namespace ClickraShell;

    internal enum ComObjectType { Factory, Command, Enum }

    [StructLayout(LayoutKind.Sequential)]
    internal struct UniversalObject
    {
        // Windows reads the two method tables by position, so the order of the fields must stay.
        private readonly IntPtr _primaryVTable;
        private readonly IntPtr _selectionVTable;
        public int RefCount;
        public ComObjectType Type;
        public int Data;
        private IntPtr _shellItems;

        internal UniversalObject(IntPtr primaryVTable, IntPtr selectionVTable, ComObjectType type, int data)
        {
            _primaryVTable = primaryVTable;
            _selectionVTable = selectionVTable;
            RefCount = 1;
            Type = type;
            Data = data;
            _shellItems = IntPtr.Zero;
        }

        internal readonly IntPtr PrimaryVTable => _primaryVTable;
        internal readonly IntPtr SelectionVTable => _selectionVTable;

        internal IntPtr ShellItems
        {
            readonly get => _shellItems;
            set => _shellItems = value;
        }
    }

    [SuppressMessage("SonarQube", "S6640", Justification = "NativeAOT COM vtable interop requires unsafe code")]
    internal static class ComMethods
    {
        private const int E_NOTIMPL = -2_147_467_263;
        private const int E_NOINTERFACE = -2_147_467_262;
        private const int E_FAIL = -2_147_467_259;
        private const int CLASS_E_CLASSNOTAVAILABLE = -2_147_221_231;
        private const uint SIGDN_FILESYSPATH = 0x8005_8000;
        private const uint SFGAO_STREAM = 0x0040_0000;
        private const uint SFGAO_FOLDER = 0x2000_0000;

        private static readonly string[] MenuKeys = { "Menu_Ppt2Pdf", "Menu_Word2Pdf", "Menu_Excel2Pdf", "Menu_MergePdf", "Menu_CompressPdf", "Menu_Img2Pdf", "Menu_ImgMerge", "Menu_ImgStitch", "Menu_ImgCompress", "Menu_RotateRight", "Menu_RotateLeft", "Menu_Rotate180", "Menu_FlipHorizontal", "Menu_FlipVertical", "Menu_ImgCrop", "Menu_TranslatePdf", "Menu_DecryptPdf", "Menu_SplitPdf", "Menu_PrintPdf", "Menu_ImgToPng", "Menu_ImgToJpg", "Menu_ImgToWebp", "Menu_ImgToGif", "Menu_ImgToHeic", "Menu_Md2Pdf", "Menu_Md2Word", "Menu_Word2Md", "Menu_ToTraditional", "Menu_ToSimplified", "Menu_Pdf2Img", "Menu_Pdf2Pptx", "Menu_Pdf2Md", "Menu_BatchRename" };

        /// <summary>Resource key of the root (parent) submenu label, so the app's own name comes from
        /// the same resw as every entry under it instead of a hardcoded literal.</summary>
        private const string RootTitleKey = "AppName";
        private static readonly string[] SubArgs = { "ppt2pdf", "word2pdf", "excel2pdf", "merge-pdf", "compress-pdf", "img2pdf", "img-merge", "img-stitch", "img-compress", "rotate-right", "rotate-left", "rotate-180", "flip-horizontal", "flip-vertical", "img-crop", "translate-pdf", "decrypt-pdf", "split-pdf", "print-pdf", "img-to-png", "img-to-jpg", "img-to-webp", "img-to-gif", "img-to-heic", "md2pdf", "md2word", "word2md", "to-traditional", "to-simplified", "pdf2img", "pdf2pptx", "pdf2md", "batch-rename" };
        /// <summary>Per-command icon files, positionally aligned with SubArgs. The root command (-1) uses app.ico.</summary>
        private static readonly string[] IconFiles = {
            "menu-ppt2pdf.ico", "menu-word2pdf.ico", "menu-excel2pdf.ico", "menu-merge-pdf.ico",
            "menu-compress-pdf.ico", "menu-img2pdf.ico", "menu-img-merge.ico", "menu-img-stitch.ico",
            "menu-img-compress.ico", "menu-rotate-right.ico", "menu-rotate-left.ico", "menu-rotate-180.ico",
            "menu-flip-horizontal.ico", "menu-flip-vertical.ico", "menu-img-crop.ico", "menu-translate-pdf.ico", "menu-decrypt-pdf.ico", "menu-split-pdf.ico", "menu-print-pdf.ico",
            "menu-img-to-png.ico", "menu-img-to-jpg.ico", "menu-img-to-webp.ico", "menu-img-to-gif.ico", "menu-img-to-heic.ico",
            "menu-md2pdf.ico", "menu-md2word.ico", "menu-word2md.ico", "menu-to-traditional.ico", "menu-to-simplified.ico", "menu-pdf2img.ico", "menu-pdf2pptx.ico", "menu-pdf2md.ico", "menu-batch-rename.ico"
        };

        /// <summary>Allocates a COM object with the given vtable and type, then performs a
        /// QueryInterface and releases the temporary reference.</summary>
        internal static unsafe int CreateObject(IntPtr vt, Guid* riid, IntPtr* ppv, ComObjectType type, int data = -1)
        {
            IntPtr instance = Marshal.AllocCoTaskMem(Marshal.SizeOf<UniversalObject>());
            var obj = new UniversalObject(vt, ComVTables.Selection, type, data);
            Marshal.StructureToPtr(obj, instance, false);
            int hr = QIInternal(instance, riid, ppv);
            ReleaseInternal(instance);
            return hr;
        }

        /// <summary>DllGetClassObject: creates the class factory when the shell asks for Clickra's class.</summary>
        internal static unsafe int CreateFactory(IntPtr rclsid, IntPtr riid, IntPtr ppv)
        {
            *(IntPtr*)ppv = IntPtr.Zero;
            if (*(Guid*)rclsid != Guids.Clsid) return CLASS_E_CLASSNOTAVAILABLE;
            return CreateObject(ComVTables.Factory, (Guid*)riid, (IntPtr*)ppv, ComObjectType.Factory);
        }

        /// <summary>Implements IUnknown QueryInterface for the primary or selection vtable,
        /// returning E_NOINTERFACE for unsupported interfaces.</summary>
        internal static unsafe int QIInternal(IntPtr basePtr, Guid* riid, IntPtr* ppv)
        {
            var p = (UniversalObject*)basePtr;
            Guid req = *riid;
            *ppv = IntPtr.Zero;
            bool primary = false;
            if (req == Guids.IID_IUnknown) primary = true;
            else if (p->Type == ComObjectType.Factory && req == Guids.IID_IClassFactory) primary = true;
            else if (p->Type == ComObjectType.Command && (req == Guids.IID_IExplorerCommand || req == Guids.IID_IExplorerCommand_Compat)) primary = true;
            else if (p->Type == ComObjectType.Enum && (req == Guids.IID_IEnumExplorerCommand || req == Guids.IID_IEnumExplorerCommand_Compat)) primary = true;

            if (primary) { *ppv = basePtr; AddRefInternal(basePtr); return 0; }
            if (req == Guids.IID_IObjectWithSelection && (p->Type == ComObjectType.Command || p->Type == ComObjectType.Enum)) {
                *ppv = basePtr + IntPtr.Size; AddRefInternal(basePtr); return 0;
            }
            return E_NOINTERFACE;
        }

        /// <summary>QueryInterface entry point for the primary vtable.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int PrimaryQI(IntPtr _this, Guid* riid, IntPtr* ppv) => QIInternal(_this, riid, ppv);
        /// <summary>QueryInterface entry point for the IObjectWithSelection vtable.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int SelectionQI(IntPtr _this, Guid* riid, IntPtr* ppv) => QIInternal(_this - IntPtr.Size, riid, ppv);

        /// <summary>AddRef entry point for the primary vtable.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe uint PrimaryAddRef(IntPtr _this) => AddRefInternal(_this);
        /// <summary>AddRef entry point for the IObjectWithSelection vtable.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe uint SelectionAddRef(IntPtr _this) => AddRefInternal(_this - IntPtr.Size);
        /// <summary>Atomically increments the object reference count.</summary>
        internal static unsafe uint AddRefInternal(IntPtr basePtr) => (uint)Interlocked.Increment(ref ((UniversalObject*)basePtr)->RefCount);

        /// <summary>Release entry point for the primary vtable.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe uint PrimaryRelease(IntPtr _this) => ReleaseInternal(_this);
        /// <summary>Release entry point for the IObjectWithSelection vtable.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe uint SelectionRelease(IntPtr _this) => ReleaseInternal(_this - IntPtr.Size);
        /// <summary>Decrements the reference count and frees the object when it reaches zero.</summary>
        [SuppressMessage("SonarQube", "S6640", Justification = "NativeAOT COM vtable interop requires unsafe code")]
        internal static unsafe uint ReleaseInternal(IntPtr basePtr)
        {
            uint c = (uint)Interlocked.Decrement(ref ((UniversalObject*)basePtr)->RefCount);
            if (c == 0)
            {
                var obj = (UniversalObject*)basePtr;
                if (obj->ShellItems != IntPtr.Zero)
                {
                    Marshal.Release(obj->ShellItems);
                    obj->ShellItems = IntPtr.Zero;
                }
                Marshal.FreeCoTaskMem(basePtr);
            }
            return c;
        }

        /// <summary>IClassFactory.CreateInstance — creates a new command object.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int CreateInstance(IntPtr _this, IntPtr outer, Guid* riid, IntPtr* ppv) => CreateObject(ComVTables.Command, riid, ppv, ComObjectType.Command);
        /// <summary>IClassFactory.LockServer — no-op for this in-process factory.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static int LockServer(IntPtr _this, int fLock) => 0;

        /// <summary>IObjectWithSelection.SetSelection — stores the selected shell items with COM reference tracking.</summary>
        [SuppressMessage("SonarQube", "S6640", Justification = "NativeAOT COM vtable interop requires unsafe code")]
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int SetSelection(IntPtr _this, IntPtr psi)
        {
            var obj = (UniversalObject*)(_this - IntPtr.Size);
            if (obj->ShellItems == psi) return 0;
            if (psi != IntPtr.Zero) Marshal.AddRef(psi);
            if (obj->ShellItems != IntPtr.Zero) Marshal.Release(obj->ShellItems);
            obj->ShellItems = psi;
            return 0;
        }

        /// <summary>IObjectWithSelection.GetSelection — returns the stored shell items with QueryInterface.</summary>
        [SuppressMessage("SonarQube", "S6640", Justification = "NativeAOT COM vtable interop requires unsafe code")]
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int GetSelection(IntPtr _this, Guid* riid, IntPtr* ppv)
        {
            var items = ((UniversalObject*)(_this - IntPtr.Size))->ShellItems;
            if (items == IntPtr.Zero)
            {
                if (ppv != null) *ppv = IntPtr.Zero;
                return E_FAIL;
            }
            IntPtr vt = *(IntPtr*)items;
            delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int> qi = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)(*(IntPtr*)vt);
            return qi(items, riid, ppv);
        }

        /// <summary>IExplorerCommand.GetTitle — localized menu title for the command index.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int GetTitle(IntPtr _this, IntPtr psi, IntPtr* ppsz)
        {
            int idx = ((UniversalObject*)_this)->Data;
            string t = (idx == -1) ? ShellUtils.GetString(RootTitleKey) : ShellUtils.GetString(MenuKeys[idx]);
            *ppsz = Marshal.StringToCoTaskMemUni(t); return 0;
        }

        /// <summary>IExplorerCommand.GetIcon — icon path for every command. Each subcommand gets its
        /// own icon (menu-&lt;cmd&gt;.ico) so the action is recognizable; the root uses app.ico.
        /// .ico files are preferred because the shell cannot reliably extract icons from a bare
        /// .png path (it renders an empty box). Falls back to app.ico, then app.png.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int GetIcon(IntPtr _this, IntPtr psi, IntPtr* ppsz)
        {
            *ppsz = IntPtr.Zero;
            int idx = ((UniversalObject*)_this)->Data;
            string dir = ShellUtils.GetModuleDir();
            string iconPath = idx >= 0 && idx < IconFiles.Length
                ? Path.Combine(dir, IconFiles[idx])
                : Path.Combine(dir, "app.ico");
            if (!File.Exists(iconPath)) iconPath = Path.Combine(dir, "app.ico");
            if (!File.Exists(iconPath)) iconPath = Path.Combine(dir, "app.png");
            if (File.Exists(iconPath)) { *ppsz = Marshal.StringToCoTaskMemUni(iconPath); return 0; }
            return E_NOTIMPL;
        }

        /// <summary>IExplorerCommand.GetToolTip — no tooltip for menu commands.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int GetToolTip(IntPtr _this, IntPtr psi, IntPtr* p) { *p = IntPtr.Zero; return 0; }
        /// <summary>IExplorerCommand.GetCanonicalName — returns a null GUID.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int GetCanonicalName(IntPtr _this, Guid* p) { *p = Guid.Empty; return 0; }

        /// <summary>IExplorerCommand.GetState — enables the command only when it fits the selected files and
        /// folders (see <see cref="MenuSelection.Fits"/>).</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int GetState(IntPtr _this, IntPtr psi, int slow, uint* p)
        {
            var obj = (UniversalObject*)_this;
            int idx = obj->Data;
            *p = 2; // Default: Hidden (ECS_HIDDEN)

            // Settings › 檔案總管右鍵選單: the master switch hides everything; unchecked commands are hidden.
            ContextMenuVisibility.State menu = ContextMenuVisibility.Read(ShellUtils.GetPackageFamilyName());
            if (!menu.Enabled) return 0;

            MenuSelection selection = ReadSelection(psi);
            if (selection.IsEmpty) return 0;

            if (idx == -1)
            {
                // The Clickra submenu appears only when at least one entry inside it would appear, so
                // unchecking every command that fits the selection never leaves an empty submenu.
                for (int i = 0; i < SubArgs.Length; i++)
                {
                    if (IsAvailable(i, selection, menu))
                    {
                        *p = 0; // ECS_ENABLED
                        break;
                    }
                }
                return 0;
            }

            if (IsAvailable(idx, selection, menu))
            {
                *p = 0; // ECS_ENABLED
            }

            return 0;
        }

        /// <summary>A command shows when it is not hidden in Settings and fits the selection.</summary>
        private static bool IsAvailable(int idx, MenuSelection selection, ContextMenuVisibility.State menu) =>
            idx >= 0 && idx < SubArgs.Length && !menu.Hidden.Contains(SubArgs[idx]) && selection.Fits(SubArgs[idx]);

        /// <summary>The selected files and folders, with the folders' files counted.</summary>
        private static MenuSelection ReadSelection(IntPtr psi)
        {
            var items = GetItems(psi);
            var files = items.Where(item => !item.IsFolder).Select(item => item.Path).ToList();
            var folders = items.Where(item => item.IsFolder).Select(item => item.Path).ToList();
            var inFolders = folders.Count > 0 ? FolderMenuScan.CountByExtension(folders, FolderMenuScan.Patience) : null;
            return new MenuSelection(files, folders, inFolders);
        }

        /// <summary>Extracts the selected items from an IShellItemArray by walking its vtable.</summary>
        private static unsafe List<(string Path, bool IsFolder)> GetItems(IntPtr psi)
        {
            var items = new List<(string Path, bool IsFolder)>();
            if (psi == IntPtr.Zero) return items;

            IntPtr vt = *(IntPtr*)psi;
            var getCount = (delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)(*(IntPtr*)(vt + 7 * IntPtr.Size));
            var getItemAt = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)(*(IntPtr*)(vt + 8 * IntPtr.Size));
            uint count = 0;
            if (getCount(psi, &count) != 0) return items;

            for (uint i = 0; i < count; i++)
            {
                IntPtr item = IntPtr.Zero;
                if (getItemAt(psi, i, &item) != 0) continue;

                bool isFolder = IsFolder(item);
                string? path = TakeItemPath(item);
                if (!string.IsNullOrEmpty(path)) items.Add((path, isFolder));
            }
            return items;
        }

        /// <summary>Whether an IShellItem is a real folder. The shell knows without touching the disk, which matters for
        /// a network folder. A .zip file also calls itself a folder, but one that can be read as a stream.</summary>
        private static unsafe bool IsFolder(IntPtr item)
        {
            IntPtr vt = *(IntPtr*)item;
            var getAttributes = (delegate* unmanaged[Stdcall]<IntPtr, uint, uint*, int>)(*(IntPtr*)(vt + 6 * IntPtr.Size));
            uint attributes = 0;
            int hr = getAttributes(item, SFGAO_FOLDER | SFGAO_STREAM, &attributes);
            return hr >= 0 && (attributes & (SFGAO_FOLDER | SFGAO_STREAM)) == SFGAO_FOLDER;
        }

        /// <summary>Reads the file system path of an IShellItem and releases the item.</summary>
        private static unsafe string? TakeItemPath(IntPtr item)
        {
            IntPtr vt = *(IntPtr*)item;
            var release = (delegate* unmanaged[Stdcall]<IntPtr, uint>)(*(IntPtr*)(vt + 2 * IntPtr.Size));
            var getName = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)(*(IntPtr*)(vt + 5 * IntPtr.Size));
            string? path = null;
            IntPtr namePtr = IntPtr.Zero;
            if (getName(item, SIGDN_FILESYSPATH, &namePtr) == 0)
            {
                path = Marshal.PtrToStringUni(namePtr);
                Marshal.FreeCoTaskMem(namePtr);
            }
            release(item);
            return path;
        }

        /// <summary>IExplorerCommand.GetFlags — canonical name only for the root command.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int GetFlags(IntPtr _this, uint* p) { *p = (uint)(((UniversalObject*)_this)->Data == -1 ? 1 : 0); return 0; }

        /// <summary>IExplorerCommand.EnumSubCommands — enumerates the menu commands under the root.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int EnumSubCommands(IntPtr _this, IntPtr* ppEnum)
        {
            var p = (UniversalObject*)_this;
            if (p->Data != -1) { *ppEnum = IntPtr.Zero; return 1; }
            Guid iid = Guids.IID_IEnumExplorerCommand;
            return CreateObject(ComVTables.Enum, &iid, ppEnum, ComObjectType.Enum, 0);
        }

        /// <summary>IExplorerCommand.Invoke — launches Clickra.exe with the sub-command and the
        /// selected files and folders as arguments.</summary>
        [SuppressMessage("SonarQube", "S6640", Justification = "NativeAOT COM vtable interop requires unsafe code")]
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int Invoke(IntPtr _this, IntPtr psi, IntPtr pbc)
        {
            var obj = (UniversalObject*)_this;
            int idx = obj->Data;
            if (idx == -1) return 0;
            if (psi == IntPtr.Zero) psi = obj->ShellItems;

            // As a list, so that a drive such as D:\ keeps its last backslash from swallowing the closing quote.
            string[] arguments = [SubArgs[idx], .. GetItems(psi).Select(item => item.Path)];

            // Single MSIX: hand the verb + file list to ClickraLauncher.exe,
            // which picks the UI for this machine (Fluent when .NET 8+ and
            // Windows App Runtime are installed, native Win32 otherwise) and
            // forwards the arguments unchanged.
            //
            // 刻意用 CreateProcess（UseShellExecute=false）而不是 ShellExecute：
            // ShellExecute 會把啟動交給 shell，產生的子程序成為孤兒、脫離套件的程序樹，
            // 解除安裝時 Windows 無法自動關閉/終止它，會被「應用程式仍在執行」擋住。
            // 由載入 ClickraShell.dll 的 dllhost（本身在套件程序樹內）直接建立子程序，
            // 整個啟動鏈都留在套件內，解除安裝才能自動終止。
            string moduleDir = ShellUtils.GetModuleDir();
            string launcher = Path.Combine(moduleDir, "ClickraLauncher.exe");
            if (File.Exists(launcher))
            {
                try { Process.Start(new ProcessStartInfo(launcher, arguments) { UseShellExecute = false, WorkingDirectory = moduleDir })?.Dispose(); }
                catch { /* launcher locked during update — fall through to direct exe */ }
                return 0;
            }

            // Fallback for non-packaged deployments or when launcher is missing:
            // delegate directly to Clickra.exe without bypassing the launcher router.
            string app = Path.Combine(moduleDir, "Clickra.exe");
            if (File.Exists(app))
            {
                try { Process.Start(new ProcessStartInfo(app, arguments) { UseShellExecute = false, WorkingDirectory = moduleDir })?.Dispose(); }
                catch { /* Launcher or app may be locked during update. */ }
            }
            return 0;
        }

        /// <summary>IEnumExplorerCommand.Next — creates the next batch of command objects.</summary>

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
        public static unsafe int EnumNext(IntPtr _this, uint celt, IntPtr* rgelt, uint* pcelt)
        {
            var p = (UniversalObject*)_this;
            uint f = 0; Guid iid = Guids.IID_IExplorerCommand;
            while (f < celt && p->Data < SubArgs.Length) {
                CreateObject(ComVTables.Command, &iid, &rgelt[f], ComObjectType.Command, p->Data);
                p->Data++; f++;
            }
            if (pcelt != null) *pcelt = f;
            return f == celt ? 0 : 1;
        }
        /// <summary>IEnumExplorerCommand.Skip — advances the enumeration cursor.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int EnumSkip(IntPtr _this, uint c) { ((UniversalObject*)_this)->Data += (int)c; return 0; }
        /// <summary>IEnumExplorerCommand.Reset — rewinds the enumeration cursor.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int EnumReset(IntPtr _this) { ((UniversalObject*)_this)->Data = 0; return 0; }
        /// <summary>IEnumExplorerCommand.Clone — not implemented for this enumerator.</summary>
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] public static unsafe int EnumClone(IntPtr _this, IntPtr* ppv) { *ppv = IntPtr.Zero; return E_NOTIMPL; }
    }
