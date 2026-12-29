using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// The COM automation interface. The marshalling code is generated at build time, because NativeAOT
/// has no runtime reflection for <c>dynamic</c>, <c>InvokeMember</c> or the Office interop assemblies.
/// </summary>
[GeneratedComInterface]
[Guid("00020400-0000-0000-C000-000000000046")]
internal partial interface IDispatch
{
    [PreserveSig]
    int GetTypeInfoCount(out uint count);

    [PreserveSig]
    int GetTypeInfo(uint index, uint localeId, out nint typeInfo);

    [PreserveSig]
    int GetIDsOfNames( // skipcq: CS-R1138 — IDispatch fixes the parameter order.
        in Guid reserved,
        [In, MarshalUsing(CountElementName = nameof(count)), MarshalUsing(typeof(Utf16StringMarshaller), ElementIndirectionDepth = 1)] string[] names,
        uint count,
        uint localeId,
        [Out, MarshalUsing(CountElementName = nameof(count))] int[] dispatchIds);

    [PreserveSig]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S107", Justification = "The COM contract of IDispatch::Invoke fixes the parameter list.")]
    int Invoke( // skipcq: CS-R1138 — IDispatch fixes the parameter order.
        int dispatchId,
        in Guid reserved,
        uint localeId,
        ushort flags,
        in DispatchParameters parameters,
        out DispatchVariant result,
        out DispatchExceptionInfo exceptionInfo,
        out uint argumentErrorIndex);
}

/// <summary>DISPPARAMS: the arguments of one call, last argument first.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DispatchParameters
{
    public nint Arguments;
    public nint NamedArgumentIds;
    public uint ArgumentCount;
    public uint NamedArgumentCount;
}

/// <summary>EXCEPINFO: what the server says about a failed call. The strings are BSTRs the caller frees.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DispatchExceptionInfo
{
    public ushort Code;
    public ushort Reserved;
    public nint Source;
    public nint Description;
    public nint HelpFile;
    public uint HelpContext;
    public nint ReservedPointer;
    public nint DeferredFillIn;
    public int ServerErrorCode;
}

/// <summary>Finds and starts COM automation servers.</summary>
internal static partial class ComServerActivation
{
    private const uint LocalServerContext = 0x4;
    private const uint AnyServerContext = 0x1 | LocalServerContext;

    private static readonly Guid DispatchInterfaceId = new("00020400-0000-0000-C000-000000000046");

    /// <summary>Starts the server in its own process and returns a reference that the caller releases.</summary>
    public static nint CreateLocalServer(string progId) => Create(progId, LocalServerContext);

    /// <summary>Same, but also accepts servers that load into this process, such as the ones Windows ships.</summary>
    public static nint CreateAnyServer(string progId) => Create(progId, AnyServerContext);

    private static nint Create(string progId, uint context)
    {
        int result = CLSIDFromProgID(progId, out Guid classId);
        if (result >= 0)
        {
            result = CoCreateInstance(classId, 0, context, DispatchInterfaceId, out nint instance);
            if (result >= 0)
                return instance;
        }

        throw new ComCallException(progId, result, Marshal.GetPInvokeErrorMessage(result));
    }

    [LibraryImport("ole32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CLSIDFromProgID(string progId, out Guid classId);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance); // skipcq: CS-R1138 — Windows fixes the parameter order.
}
