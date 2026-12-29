using System;
using System.Globalization;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>A COM call that failed, with the member that was called and what the server said about it.</summary>
internal sealed class ComCallException : Exception
{
    public ComCallException(string member, int errorCode, string? description = null)
        : base(FormatMessage(errorCode, description))
    {
        Member = member;
        HResult = errorCode;
        HasDescription = !string.IsNullOrWhiteSpace(description);
    }

    /// <summary>The program, property or method that was called.</summary>
    public string Member { get; }

    /// <summary>Whether the server explained the failure in words.</summary>
    public bool HasDescription { get; }

    /// <summary>The log needs the member; the message shown to the user does not.</summary>
    public override string ToString() => $"{Member}: {base.ToString()}";

    private static string FormatMessage(int errorCode, string? description)
    {
        string code = string.Create(CultureInfo.InvariantCulture, $"0x{errorCode:X8}");
        return string.IsNullOrWhiteSpace(description) ? code : $"{description.Trim()} ({code})";
    }
}
