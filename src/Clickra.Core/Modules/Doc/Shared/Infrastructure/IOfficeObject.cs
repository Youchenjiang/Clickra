using System;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// One late-bound Office object, such as the application, a document list or a document.
/// Disposing it releases the reference so that the Office process can end.
/// </summary>
internal interface IOfficeObject : IDisposable
{
    /// <summary>Reads a property that holds another object, such as <c>Documents</c>.</summary>
    IOfficeObject GetObject(string name);

    /// <summary>Like <see cref="GetObject"/>, but null when the property is empty.</summary>
    IOfficeObject? GetOptionalObject(string name);

    /// <summary>Reads one entry of a list by its number.</summary>
    IOfficeObject GetItem(int index);

    /// <summary>Reads a number or a yes/no property. Yes is any value other than zero.</summary>
    int GetInt32(string name);

    void Set(string name, object value);

    /// <summary>Calls a method. Pass <see cref="Type.Missing"/> to leave out an optional argument.</summary>
    void Call(string name, params object[] arguments);

    /// <summary>Calls a method that returns another object, such as <c>Open</c>.</summary>
    IOfficeObject CallObject(string name, params object[] arguments);
}
