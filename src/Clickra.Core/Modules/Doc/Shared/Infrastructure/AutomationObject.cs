using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Threading;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// Late-bound access to one COM automation object through <see cref="IDispatch"/>. Every object must be
/// used and disposed on the thread that created it.
/// </summary>
internal sealed class AutomationObject : IOfficeObject
{
    private const ushort MethodFlag = 0x1;
    private const ushort PropertyGetFlag = 0x2;
    private const ushort PropertyPutFlag = 0x4;
    private const int PropertyPutArgumentId = -3;
    private const int ServerExceptionCode = unchecked((int)0x80020009);
    private const int CallRejectedCode = unchecked((int)0x80010001);
    private const int RetryLaterCode = unchecked((int)0x8001010A);

    /// <summary>English (US). Office accepts it whatever its own language is; Excel refuses a language it has no files for.</summary>
    private const uint CallLocaleId = 0x0409;

    private static readonly TimeSpan BusyRetryDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan BusyRetryLimit = TimeSpan.FromSeconds(20);
    private static readonly StrategyBasedComWrappers Wrappers = new();

    private readonly string _name;
    private readonly IDispatch _dispatch;
    private int _disposed;

    private AutomationObject(string name, IDispatch dispatch)
    {
        _name = name;
        _dispatch = dispatch;
    }

    /// <summary>Starts an Office program, such as <c>Word.Application</c>.</summary>
    public static AutomationObject StartServer(string progId) =>
        FromPointer(progId, ComServerActivation.CreateLocalServer(progId));

    /// <summary>Takes over a reference to an automation object, which this object then releases.</summary>
    internal static AutomationObject FromPointer(string name, nint instance)
    {
        try
        {
            var dispatch = (IDispatch)Wrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.UniqueInstance);
            return new AutomationObject(name, dispatch);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    public IOfficeObject GetObject(string name)
    {
        using DispatchVariant value = Invoke(name, PropertyGetFlag, Array.Empty<object>());
        return ReadObject(name, value);
    }

    public IOfficeObject? GetOptionalObject(string name)
    {
        using DispatchVariant value = Invoke(name, PropertyGetFlag, Array.Empty<object>());
        return value.ObjectPointer == 0 ? null : ReadObject(name, value);
    }

    public IOfficeObject GetItem(int index)
    {
        // Office declares Item as a method in some lists and as a property in others, so both are allowed.
        using DispatchVariant value = Invoke("Item", MethodFlag | PropertyGetFlag, [index]);
        return ReadObject("Item", value);
    }

    public int GetInt32(string name)
    {
        using DispatchVariant value = Invoke(name, PropertyGetFlag, Array.Empty<object>());
        return value.TryGetInt32(out int number)
            ? number
            : throw new InvalidOperationException($"{Describe(name)} returned {value.Kind} instead of a number.");
    }

    public void Set(string name, object value) => Invoke(name, PropertyPutFlag, new[] { value }).Dispose();

    public void Call(string name, params object[] arguments) => Invoke(name, MethodFlag, arguments).Dispose();

    public IOfficeObject CallObject(string name, params object[] arguments)
    {
        using DispatchVariant value = Invoke(name, MethodFlag, arguments);
        return ReadObject(name, value);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
            ((ComObject)(object)_dispatch).FinalRelease();
    }

    private string Describe(string member) => $"{_name}.{member}";

    private AutomationObject ReadObject(string name, in DispatchVariant value)
    {
        nint instance = value.ObjectPointer;
        if (instance == 0)
            throw new InvalidOperationException($"{Describe(name)} returned {value.Kind} instead of an object.");

        // The variant releases its own reference when it is disposed.
        Marshal.AddRef(instance);
        return FromPointer(name, instance);
    }

    private DispatchVariant Invoke(string name, ushort flags, object[] arguments)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var dispatchIds = new int[1];
        ThrowIfFailed(name, RetryWhileBusy(() =>
            _dispatch.GetIDsOfNames(Guid.Empty, new[] { name }, 1, CallLocaleId, dispatchIds)));

        var variants = new DispatchVariant[arguments.Length];
        try
        {
            for (int i = 0; i < arguments.Length; i++)
                variants[arguments.Length - 1 - i] = DispatchVariant.From(arguments[i]);

            return InvokeWithVariants(name, dispatchIds[0], flags, variants);
        }
        finally
        {
            foreach (DispatchVariant variant in variants)
                variant.Dispose();
        }
    }

    private DispatchVariant InvokeWithVariants(string name, int dispatchId, ushort flags, DispatchVariant[] variants)
    {
        int[] namedArguments = flags == PropertyPutFlag ? new[] { PropertyPutArgumentId } : Array.Empty<int>();
        GCHandle variantsPin = GCHandle.Alloc(variants, GCHandleType.Pinned);
        GCHandle namesPin = GCHandle.Alloc(namedArguments, GCHandleType.Pinned);
        try
        {
            var parameters = new DispatchParameters
            {
                Arguments = variants.Length == 0 ? 0 : variantsPin.AddrOfPinnedObject(),
                NamedArgumentIds = namedArguments.Length == 0 ? 0 : namesPin.AddrOfPinnedObject(),
                ArgumentCount = (uint)variants.Length,
                NamedArgumentCount = (uint)namedArguments.Length
            };

            DispatchVariant result = default;
            DispatchExceptionInfo exceptionInfo = default;
            int code = RetryWhileBusy(() =>
                _dispatch.Invoke(dispatchId, Guid.Empty, CallLocaleId, flags, parameters, out result, out exceptionInfo, out _));
            if (code == ServerExceptionCode)
                throw CreateServerException(Describe(name), exceptionInfo);

            ThrowIfFailed(name, code);
            return result;
        }
        finally
        {
            namesPin.Free();
            variantsPin.Free();
        }
    }

    /// <summary>
    /// Office refuses calls while it is still starting or shows a dialog. A refused call did not run, so it
    /// can be repeated.
    /// </summary>
    internal static int RetryWhileBusy(Func<int> call)
    {
        var waited = Stopwatch.StartNew();
        int result = call();
        while (result is CallRejectedCode or RetryLaterCode && waited.Elapsed < BusyRetryLimit)
        {
            Thread.Sleep(BusyRetryDelay);
            result = call();
        }

        return result;
    }

    private void ThrowIfFailed(string name, int code)
    {
        if (code < 0)
            throw new ComCallException(Describe(name), code, Marshal.GetPInvokeErrorMessage(code));
    }

    private static ComCallException CreateServerException(string member, in DispatchExceptionInfo info)
    {
        string? description = TakeString(info.Description);
        TakeString(info.Source);
        TakeString(info.HelpFile);

        // Servers fill in either the full error code or only a 16-bit one of their own.
        int code = info.ServerErrorCode != 0 ? info.ServerErrorCode : unchecked((int)0x800A0000) | info.Code;
        return new ComCallException(member, code, description);
    }

    private static string? TakeString(nint text)
    {
        if (text == 0)
            return null;

        string value = Marshal.PtrToStringBSTR(text);
        Marshal.FreeBSTR(text);
        return value;
    }
}
