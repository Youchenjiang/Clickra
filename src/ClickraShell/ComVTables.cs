using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace ClickraShell
{
    /// <summary>The COM method tables the shell calls through. The order of the entries is the order of
    /// the methods in each interface.</summary>
    [SuppressMessage("SonarQube", "S6640", Justification = "Taking the address of an unmanaged callback is only allowed in unsafe code")]
    internal static unsafe class ComVTables
    {
        /// <summary>IClassFactory.</summary>
        internal static IntPtr Factory { get; } = Create(
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&ComMethods.PrimaryQI,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.PrimaryAddRef,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.PrimaryRelease,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, IntPtr*, int>)&ComMethods.CreateInstance,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int, int>)&ComMethods.LockServer);

        /// <summary>IExplorerCommand.</summary>
        internal static IntPtr Command { get; } = Create(
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&ComMethods.PrimaryQI,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.PrimaryAddRef,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.PrimaryRelease,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)&ComMethods.GetTitle,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)&ComMethods.GetIcon,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)&ComMethods.GetToolTip,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, int>)&ComMethods.GetCanonicalName,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, uint*, int>)&ComMethods.GetState,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)&ComMethods.Invoke,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)&ComMethods.GetFlags,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)&ComMethods.EnumSubCommands);

        /// <summary>IObjectWithSelection.</summary>
        internal static IntPtr Selection { get; } = Create(
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&ComMethods.SelectionQI,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.SelectionAddRef,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.SelectionRelease,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)&ComMethods.SetSelection,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&ComMethods.GetSelection);

        /// <summary>IEnumExplorerCommand.</summary>
        internal static IntPtr Enum { get; } = Create(
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&ComMethods.PrimaryQI,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.PrimaryAddRef,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ComMethods.PrimaryRelease,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, uint*, int>)&ComMethods.EnumNext,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, int>)&ComMethods.EnumSkip,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&ComMethods.EnumReset,
                (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)&ComMethods.EnumClone);

        private static IntPtr Create(params IntPtr[] methods)
        {
            IntPtr vtable = Marshal.AllocCoTaskMem(IntPtr.Size * methods.Length);
            Marshal.Copy(methods, 0, vtable, methods.Length);
            return vtable;
        }
    }
}
