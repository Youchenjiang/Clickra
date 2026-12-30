using System.Runtime.InteropServices;
using Clickra.Core.Modules.Doc.Shared.Infrastructure;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string ComCountMember = "Count";
    private const string FakeComName = "Fake";

    public static void RegisterAutomationObjectTests(TestRunner runner)
    {
        runner.Run("COM calls pass text, numbers, yes/no and left-out arguments in order", TestComCallArguments);
        runner.Run("COM properties read numbers, yes/no values and objects", TestComPropertyReads);
        runner.Run("COM lists give an entry by its number, and an empty property gives nothing", TestComListsAndEmptyProperties);
        runner.Run("COM property writes name their argument as the new value", TestComPropertyWrites);
        runner.Run("COM objects release every reference they take", TestComReferencesAreReleased);
        runner.Run("COM failures keep the member, error code and server message", TestComFailures);
        runner.Run("COM calls are repeated while the server is busy", TestComBusyRetry);
        runner.Run("COM starts and controls a server that Windows ships", TestComWithWindowsServer);
        runner.Run("COM controls an object that lives in another process", TestComAcrossProcesses);
    }

    private static void TestComCallArguments()
    {
        var server = new FakeAutomationServer();
        using AutomationObject target = server.Connect(FakeComName);

        target.Call("Open", @"C:\測試 資料夾\a b.docx", Type.Missing, true, 17, false);

        FakeAutomationCall call = server.Calls.Single();
        Assert.Equal("Open", call.Member);
        Assert.Equal(1, call.Flags);
        Assert.Equal(0, call.NamedArgumentIds.Length);
        Assert.Equal(5, call.Arguments.Length);
        Assert.Equal(@"C:\測試 資料夾\a b.docx", call.Arguments[0].Text ?? "");
        Assert.True(call.Arguments[1].Kind == VarEnum.VT_ERROR, "Type.Missing must leave the argument out.");
        Assert.True(call.Arguments[2].Kind == VarEnum.VT_BOOL, "Yes/no must not be sent as a number.");
        Assert.Equal(-1, call.Arguments[2].Number);
        Assert.True(call.Arguments[3].Kind == VarEnum.VT_I4, "Numbers must be sent as 32-bit numbers.");
        Assert.Equal(17, call.Arguments[3].Number);
        Assert.Equal(0, call.Arguments[4].Number);

        // A kind of value the wrapper does not know must be refused, not sent as something else.
        Assert.Throws<NotSupportedException>(() => target.Call("Open", 1.5));
    }

    private static void TestComPropertyReads()
    {
        var documents = new FakeAutomationServer();
        documents.Results[ComCountMember] = () => DispatchVariant.From(3);
        var server = new FakeAutomationServer();
        server.Results["Visible"] = () => DispatchVariant.From(true);
        server.Results["Documents"] = () => DispatchVariant.FromObjectPointer(documents.TakeReference());
        server.Results["Name"] = () => DispatchVariant.From("Word");
        using AutomationObject target = server.Connect(FakeComName);

        Assert.Equal(-1, target.GetInt32("Visible"));
        using (IOfficeObject list = target.GetObject("Documents"))
            Assert.Equal(3, list.GetInt32(ComCountMember));
        Assert.True(server.Calls.All(call => call.Flags == 2), "Reading a property must not call a method.");

        // A result of another kind must fail instead of being read as a number or an object.
        Assert.Throws<InvalidOperationException>(() => target.GetInt32("Name"));
        Assert.Throws<InvalidOperationException>(() => target.GetObject("Name"));
        Assert.Throws<InvalidOperationException>(() => target.CallObject("Nothing"));
    }

    private static void TestComListsAndEmptyProperties()
    {
        var entry = new FakeAutomationServer();
        entry.Results[ComCountMember] = () => DispatchVariant.From(3);
        var server = new FakeAutomationServer();
        server.Results["Item"] = () => DispatchVariant.FromObjectPointer(entry.TakeReference());
        server.Results["Next"] = () => DispatchVariant.FromObjectPointer(entry.TakeReference());
        server.Results["Last"] = () => default;
        using AutomationObject target = server.Connect(FakeComName);

        using (IOfficeObject item = target.GetItem(7))
            Assert.Equal(3, item.GetInt32(ComCountMember));
        FakeAutomationCall call = server.Calls.Single();
        Assert.Equal(7, call.Arguments.Single().Number);
        Assert.Equal(3, call.Flags); // Office declares Item as a method in some lists and as a property in others.

        using (IOfficeObject? next = target.GetOptionalObject("Next"))
            Assert.Equal(3, next?.GetInt32(ComCountMember) ?? 0);
        Assert.True(target.GetOptionalObject("Last") is null, "An empty property is no object.");
    }

    private static void TestComPropertyWrites()
    {
        var server = new FakeAutomationServer();
        using AutomationObject target = server.Connect(FakeComName);

        target.Set("DisplayAlerts", 0);

        FakeAutomationCall call = server.Calls.Single();
        Assert.Equal("DisplayAlerts", call.Member);
        Assert.Equal(4, call.Flags);
        Assert.Equal(-3, call.NamedArgumentIds.Single());
        Assert.Equal(0, call.Arguments.Single().Number);
    }

    private static void TestComReferencesAreReleased()
    {
        var document = new FakeAutomationServer();
        var server = new FakeAutomationServer();
        server.Results["Open"] = () => DispatchVariant.FromObjectPointer(document.TakeReference());
        nint pointer = document.TakeReference();
        try
        {
            int before = CountReferences(pointer);
            using (AutomationObject target = server.Connect(FakeComName))
            using (IOfficeObject opened = target.CallObject("Open"))
                Assert.True(CountReferences(pointer) > before, "An open document must hold a reference.");
            Assert.Equal(before, CountReferences(pointer));
        }
        finally
        {
            Marshal.Release(pointer);
        }

        AutomationObject released = server.Connect(FakeComName);
        released.Dispose();
        released.Dispose();
        Assert.Throws<ObjectDisposedException>(() => released.Call("Quit"));
    }

    private static int CountReferences(nint pointer)
    {
        Marshal.AddRef(pointer);
        return Marshal.Release(pointer);
    }

    private static void TestComFailures()
    {
        const int passwordIncorrect = unchecked((int)0x800A1520);
        const int accessDenied = unchecked((int)0x80070005);
        var server = new FakeAutomationServer();
        server.Failures["Open"] = new FakeAutomationFailure(unchecked((int)0x80020009), passwordIncorrect, 0, "密碼不正確。");
        server.Failures["Save"] = new FakeAutomationFailure(unchecked((int)0x80020009), 0, 1004, null);
        server.Failures["Close"] = new FakeAutomationFailure(accessDenied, 0, 0, null);
        using AutomationObject target = server.Connect(FakeComName);

        ComCallException open = Assert.Throws<ComCallException>(() => target.CallObject("Open"));
        Assert.Equal($"{FakeComName}.Open", open.Member);
        Assert.Equal(passwordIncorrect, open.HResult);
        Assert.Equal("密碼不正確。 (0x800A1520)", open.Message);
        Assert.True(open.HasDescription && open.ToString().Contains($"{FakeComName}.Open", StringComparison.Ordinal),
            "The log entry must name the member that failed.");
        Assert.Equal(unchecked((int)0x800A03EC), Assert.Throws<ComCallException>(() => target.Call("Save")).HResult);
        Assert.Equal(accessDenied, Assert.Throws<ComCallException>(() => target.Call("Close")).HResult);
        Assert.Equal(unchecked((int)0x80020006), Assert.Throws<ComCallException>(() => target.Call(FakeAutomationServer.UnknownMember)).HResult);
    }

    private static void TestComBusyRetry()
    {
        var server = new FakeAutomationServer { BusyReplies = 2 };
        using AutomationObject target = server.Connect(FakeComName);
        target.Call("Quit");
        Assert.Equal(1, server.Calls.Count);
        Assert.Equal(0, server.BusyReplies);

        int attempts = 0;
        Assert.Equal(-1, AutomationObject.RetryWhileBusy(() => { attempts++; return -1; }));
        Assert.Equal(1, attempts);
    }

    private static void TestComWithWindowsServer()
    {
        if (!OperatingSystem.IsWindows())
            throw new TestSkippedException("COM servers exist only on Windows.");

        using AutomationObject dictionary = AutomationObject.FromPointer(
            "Scripting.Dictionary",
            ComServerActivation.CreateAnyServer("Scripting.Dictionary"));
        dictionary.Call("Add", "中文", 1);
        dictionary.Call("Add", "second", true);
        Assert.Equal(2, dictionary.GetInt32(ComCountMember));
        dictionary.Set("CompareMode", dictionary.GetInt32("CompareMode") == 0 ? 0 : 1);
    }

    private static void TestComAcrossProcesses()
    {
        if (!OperatingSystem.IsWindows())
            throw new TestSkippedException("COM servers exist only on Windows.");

        using AutomationObject shell = AutomationObject.FromPointer(
            "Shell.Application",
            ComServerActivation.CreateAnyServer("Shell.Application"));
        int count;
        try
        {
            // The list of open folder windows belongs to File Explorer, so every call crosses to its process.
            using IOfficeObject windows = shell.CallObject("Windows");
            count = windows.GetInt32(ComCountMember);
        }
        catch (Exception ex) when (ex is ComCallException or InvalidOperationException)
        {
            throw new TestSkippedException($"File Explorer is not running here: {ex.Message}");
        }

        Assert.True(count >= 0, "The number of folder windows cannot be negative.");
    }
}
