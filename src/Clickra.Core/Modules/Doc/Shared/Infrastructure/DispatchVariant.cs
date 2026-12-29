using System;
using System.Runtime.InteropServices;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// VARIANT: one argument or result of an automation call. Covers the kinds of values the Office calls use:
/// text, whole numbers, yes/no, objects, nothing, and an argument that is left out.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DispatchVariant : IDisposable
{
    private const int ArgumentNotFoundCode = unchecked((int)0x80020004);

    private ushort _kind;
    private readonly ushort _reserved1;
    private readonly ushort _reserved2;
    private readonly ushort _reserved3;
    private nint _value;
    private readonly nint _secondValue;

    private DispatchVariant(VarEnum kind, nint value)
    {
        _kind = (ushort)kind;
        _value = value;
    }

    public readonly VarEnum Kind => (VarEnum)_kind;

    /// <summary>The object this value refers to, or 0. The value keeps its own reference.</summary>
    public readonly nint ObjectPointer => Kind is VarEnum.VT_DISPATCH or VarEnum.VT_UNKNOWN ? _value : 0;

    public static DispatchVariant From(object value) => value switch
    {
        string text => new DispatchVariant(VarEnum.VT_BSTR, Marshal.StringToBSTR(text)),
        int number => new DispatchVariant(VarEnum.VT_I4, number),
        bool flag => new DispatchVariant(VarEnum.VT_BOOL, flag ? 0xFFFF : 0),
        _ when ReferenceEquals(value, Type.Missing) => new DispatchVariant(VarEnum.VT_ERROR, ArgumentNotFoundCode),
        _ => throw new NotSupportedException($"{value.GetType().Name} cannot be passed to an Office call.")
    };

    /// <summary>Wraps an object reference, which this value then releases.</summary>
    public static DispatchVariant FromObjectPointer(nint instance) => new(VarEnum.VT_DISPATCH, instance);

    /// <summary>Reads a number or a yes/no value. Yes is -1, as in COM.</summary>
    public readonly bool TryGetInt32(out int number)
    {
        // The value sits in the low bytes. The rest of the field may hold leftovers, so cut it off.
        number = Kind switch
        {
            VarEnum.VT_I4 or VarEnum.VT_INT => unchecked((int)(long)_value),
            VarEnum.VT_I2 or VarEnum.VT_BOOL => unchecked((short)(long)_value),
            _ => 0
        };
        return Kind is VarEnum.VT_I4 or VarEnum.VT_INT or VarEnum.VT_I2 or VarEnum.VT_BOOL;
    }

    public readonly string? GetText() =>
        Kind == VarEnum.VT_BSTR && _value != 0 ? Marshal.PtrToStringBSTR(_value) : null;

    public void Dispose()
    {
        if (_value != 0)
        {
            if (Kind == VarEnum.VT_BSTR)
                Marshal.FreeBSTR(_value);
            else if (ObjectPointer != 0)
                Marshal.Release(_value);
        }

        _kind = (ushort)VarEnum.VT_EMPTY;
        _value = 0;
    }
}
