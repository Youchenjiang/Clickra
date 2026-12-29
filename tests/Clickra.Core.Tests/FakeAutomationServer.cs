using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;

namespace Clickra.Core.Tests;

internal sealed record FakeAutomationArgument(VarEnum Kind, int Number, string? Text);

internal sealed record FakeAutomationCall(string Member, int Flags, FakeAutomationArgument[] Arguments, int[] NamedArgumentIds);

internal sealed record FakeAutomationFailure(int Result, int ServerErrorCode, ushort ShortCode, string? Description);

/// <summary>An automation object written in C# and reached through a real COM pointer, so no Office is needed.</summary>
[GeneratedComClass]
internal sealed partial class FakeAutomationServer : IDispatch
{
    public const string UnknownMember = "NoSuchMember";

    private const int UnknownNameCode = unchecked((int)0x80020006);
    private const int CallRejectedCode = unchecked((int)0x80010001);
    private const int NotImplementedCode = unchecked((int)0x80004001);
    private static readonly Guid DispatchInterfaceId = new("00020400-0000-0000-C000-000000000046");
    private static readonly StrategyBasedComWrappers Wrappers = new();

    private readonly List<string> _members = new();

    public List<FakeAutomationCall> Calls { get; } = new();
    public Dictionary<string, Func<DispatchVariant>> Results { get; } = new();
    public Dictionary<string, FakeAutomationFailure> Failures { get; } = new();

    /// <summary>How many more calls to refuse as busy.</summary>
    public int BusyReplies { get; set; }

    public AutomationObject Connect(string name) => AutomationObject.FromPointer(name, TakeReference());

    /// <summary>A new reference that the receiver releases.</summary>
    public nint TakeReference()
    {
        nint unknown = Wrappers.GetOrCreateComInterfaceForObject(this, CreateComInterfaceFlags.None);
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in DispatchInterfaceId, out nint dispatch));
            return dispatch;
        }
        finally
        {
            Marshal.Release(unknown);
        }
    }

    [SuppressMessage("SonarQube", "S2325", Justification = "The COM contract of IDispatch fixes the method.")]
    public int GetTypeInfoCount(out uint count)
    {
        count = 0;
        return 0;
    }

    [SuppressMessage("SonarQube", "S2325", Justification = "The COM contract of IDispatch fixes the method.")]
    public int GetTypeInfo(uint index, uint localeId, out nint typeInfo)
    {
        typeInfo = 0;
        return NotImplementedCode;
    }

    public int GetIDsOfNames(in Guid reserved, string[] names, uint count, uint localeId, int[] dispatchIds) // skipcq: CS-R1138 — IDispatch fixes the parameter order.
    {
        if (names[0] == UnknownMember)
            return UnknownNameCode;

        _members.Add(names[0]);
        dispatchIds[0] = _members.Count;
        return 0;
    }

    [SuppressMessage("SonarQube", "S107", Justification = "The COM contract of IDispatch fixes the method.")]
    public int Invoke( // skipcq: CS-R1138 — IDispatch fixes the parameter order.
        int dispatchId,
        in Guid reserved,
        uint localeId,
        ushort flags,
        in DispatchParameters parameters,
        out DispatchVariant result,
        out DispatchExceptionInfo exceptionInfo,
        out uint argumentErrorIndex)
    {
        result = default;
        exceptionInfo = default;
        argumentErrorIndex = 0;
        if (BusyReplies > 0)
        {
            BusyReplies--;
            return CallRejectedCode;
        }

        string member = _members[dispatchId - 1];
        Calls.Add(new FakeAutomationCall(member, flags, ReadArguments(parameters), ReadNamedArgumentIds(parameters)));
        if (Failures.TryGetValue(member, out FakeAutomationFailure? failure))
        {
            exceptionInfo.Code = failure.ShortCode;
            exceptionInfo.ServerErrorCode = failure.ServerErrorCode;
            exceptionInfo.Description = failure.Description is null ? 0 : Marshal.StringToBSTR(failure.Description);
            return failure.Result;
        }

        if (Results.TryGetValue(member, out Func<DispatchVariant>? createResult))
            result = createResult();
        return 0;
    }

    private static FakeAutomationArgument[] ReadArguments(in DispatchParameters parameters)
    {
        var arguments = new FakeAutomationArgument[parameters.ArgumentCount];
        for (int i = 0; i < arguments.Length; i++)
        {
            // Automation arguments arrive last one first.
            nint address = parameters.Arguments + (i * Marshal.SizeOf<DispatchVariant>());
            DispatchVariant argument = Marshal.PtrToStructure<DispatchVariant>(address);
            argument.TryGetInt32(out int number);
            arguments[^(i + 1)] = new FakeAutomationArgument(argument.Kind, number, argument.GetText());
        }

        return arguments;
    }

    private static int[] ReadNamedArgumentIds(in DispatchParameters parameters)
    {
        if (parameters.NamedArgumentCount == 0)
            return Array.Empty<int>();

        var ids = new int[parameters.NamedArgumentCount];
        Marshal.Copy(parameters.NamedArgumentIds, ids, 0, ids.Length);
        return ids;
    }
}
