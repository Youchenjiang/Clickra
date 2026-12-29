using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Clickra.Core;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Storage;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string FirstFile = "first.txt";
    private const string SecondFile = "second.txt";
    private const string GoneFile = "gone.txt";
    private const string CountParam = "count";

    public static void RegisterOpeningOutsideTests(TestRunner runner)
    {
        runner.Run("Opening outside: each system starts its own file manager", TestOpenerStartsTheRightProgram);
        runner.Run("Opening outside: a file that cannot be shown opens its folder; a missing program does nothing", TestOpenerFallsBack);
        runner.Run("Opening outside: the feedback mail keeps special characters", TestMailAddressKeepsSpecialCharacters);
        runner.Run("Opening outside: Settings opens the log folder and the feedback mail", TestSettingsOpensLogsAndMail);
        runner.Run("History row: the folder button shows the output, or the source of a failed task", TestFolderButtonShowsTheRightFile);
        runner.Run("History row: the folder button falls back to what is left and says so", TestFolderButtonFallsBack);
        runner.Run("History row: a disconnected drive is named instead of a missing file", TestDisconnectedDriveIsNamed);
        runner.Run("History row: Convert again starts only with the files that are still there", TestConvertAgainChecksFiles);
        runner.Run("History row: Resume offers to go on without missing files or to drop the task", TestResumeChecksFiles);
    }

    private static void TestOpenerStartsTheRightProgram()
    {
        const string folder = "/data/my files";
        const string file = "/data/my files/a.pdf";

        ProcessStartInfo info = StartedBy(DesktopPlatform.Windows, opener => opener.Open(folder)).Single();
        Assert.True(info.FileName == folder && info.UseShellExecute, "Windows must open the target itself.");
        info = StartedBy(DesktopPlatform.Windows, opener => opener.Reveal(file)).Single();
        Assert.Equal(SystemPaths.Explorer, info.FileName);
        Assert.Equal($"/select,\"{file}\"", info.Arguments);

        info = StartedBy(DesktopPlatform.MacOS, opener => opener.Open(folder)).Single();
        Assert.Equal((SystemPaths.MacOpen, $"\"{folder}\""), (info.FileName, info.Arguments));
        info = StartedBy(DesktopPlatform.MacOS, opener => opener.Reveal(file)).Single();
        Assert.Equal((SystemPaths.MacOpen, $"-R \"{file}\""), (info.FileName, info.Arguments));

        info = StartedBy(DesktopPlatform.Linux, opener => opener.Open(folder)).Single();
        Assert.Equal((SystemPaths.LinuxXdgOpen, $"\"{folder}\""), (info.FileName, info.Arguments));
        info = StartedBy(DesktopPlatform.Linux, opener => opener.Reveal(file)).Single();
        Assert.Equal((SystemPaths.LinuxXdgOpen, $"\"{Path.GetDirectoryName(file)}\""), (info.FileName, info.Arguments));
    }

    private static void TestOpenerFallsBack()
    {
        string file = Path.Combine(Path.GetTempPath(), "a.pdf");
        var started = new List<ProcessStartInfo>();
        var withoutSelect = new ExternalOpener(info =>
        {
            started.Add(info);
            if (info.Arguments.StartsWith("/select", StringComparison.Ordinal)) throw new Win32Exception();
        }, DesktopPlatform.Windows);

        withoutSelect.Reveal(file);
        Assert.Equal(2, started.Count);
        Assert.Equal(Path.GetDirectoryName(file), started[1].FileName);

        var nothingInstalled = new ExternalOpener(_ => throw new Win32Exception(), DesktopPlatform.Linux);
        nothingInstalled.Open(file);
        nothingInstalled.Reveal(file);
    }

    private static List<ProcessStartInfo> StartedBy(DesktopPlatform platform, Action<ExternalOpener> use)
    {
        var started = new List<ProcessStartInfo>();
        use(new ExternalOpener(started.Add, platform));
        return started;
    }

    private static void TestMailAddressKeepsSpecialCharacters()
    {
        const string subject = "50% & more";
        const string body = "第一行\nC:\\a#b?c=d";
        var address = new Uri(ExternalOpen.BuildMailUrl(subject, body));

        Dictionary<string, string> fields = address.Query.TrimStart('?').Split('&')
            .Select(field => field.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
        Assert.Equal("https", address.Scheme);
        Assert.Equal(subject, fields["su"]);
        Assert.Equal(body, fields["body"]);
    }

    private static void TestSettingsOpensLogsAndMail()
    {
        var opener = new RecordingOpener();
        Directory.CreateDirectory(ClickraStorage.GetDataDir());

        new SettingsViewModel(new DesktopServices { External = opener }).SendDiagnosticsEmail();

        Assert.Equal(2, opener.Calls.Count);
        Assert.True(File.Exists(opener.Calls[0].Target) || Directory.Exists(opener.Calls[0].Target),
            $"The first thing to open must be the log, got '{opener.Calls[0].Target}'.");
        Assert.True(opener.Calls[1].Target.StartsWith("https://mail.google.com/", StringComparison.Ordinal),
            "The second thing to open must be the mail.");
    }

    private static void TestFolderButtonShowsTheRightFile() => WithHistoryFiles((dir, opener) =>
    {
        string source = Path.Combine(dir, FirstFile);
        string output = Path.Combine(dir, SecondFile);

        HistoryViewModel history = AddFinished(opener, isSuccess: true, [source], output);
        history.OpenFolder(OnlyRow(history));
        history = AddFinished(opener, isSuccess: false, [source], output);
        history.OpenFolder(OnlyRow(history));
        history = AddFinished(opener, isSuccess: true, [source], dir);
        history.OpenFolder(OnlyRow(history));

        Assert.True(opener.Calls.SequenceEqual([(true, output), (true, source), (false, dir)]),
            $"Unexpected: {string.Join(", ", opener.Calls)}");
        Assert.True(!OnlyRow(history).HasNotice, "Nothing is missing, so there is nothing to say.");
    });

    private static void TestFolderButtonFallsBack() => WithHistoryFiles((dir, opener) =>
    {
        HistoryViewModel history = AddFinished(opener, isSuccess: true, [], Path.Combine(dir, GoneFile));
        HistoryRowViewModel row = OnlyRow(history);
        history.OpenFolder(row);
        Assert.Equal((false, dir), opener.Calls[^1]);
        Assert.Equal(Strings.F("ui_history_missing_opened_folder", ("name", GoneFile)), row.Notice);

        history.OpenFolder(row);
        Assert.True(!row.HasNotice && opener.Calls.Count == 1, "Pressing the same button again must only close its notice.");

        history = AddFinished(opener, isSuccess: true, [], Path.Combine(dir, "old", GoneFile));
        row = OnlyRow(history);
        history.OpenFolder(row);
        Assert.Equal((false, dir), opener.Calls[^1]);
        Assert.Equal(Strings.F("ui_history_missing_folder_opened_parent",
            ("name", "old"), ("parent", Path.GetFileName(dir))), row.Notice);
    });

    private static void TestDisconnectedDriveIsNamed() => WithHistoryFiles((_, opener) =>
    {
        if (!OperatingSystem.IsWindows()) throw new TestSkippedException("Drive letters exist only on Windows.");
        string? drive = Enumerable.Range('D', 'Z' - 'D' + 1).Select(letter => $"{(char)letter}:\\").FirstOrDefault(root => !Directory.Exists(root));
        if (drive is null) throw new TestSkippedException("Every drive letter is in use.");

        HistoryViewModel history = AddFinished(opener, isSuccess: false, [drive + FirstFile, drive + SecondFile], "");
        HistoryRowViewModel row = OnlyRow(history);
        string expected = Strings.F("ui_history_missing_drive", ("drive", drive.TrimEnd('\\')));

        history.OpenFolder(row);
        Assert.Equal(expected, row.Notice);
        history.Rerun(row);
        Assert.Equal(expected, row.Notice);
        Assert.Equal(0, opener.Calls.Count);
    });

    private static void TestConvertAgainChecksFiles() => WithHistoryFiles((dir, opener) =>
    {
        string first = Path.Combine(dir, FirstFile);
        string second = Path.Combine(dir, SecondFile);
        string gone = Path.Combine(dir, GoneFile);
        var requests = new List<IReadOnlyList<string>>();
        bool busy = true;

        HistoryRowViewModel Press(params string[] files)
        {
            HistoryViewModel history = AddFinished(opener, isSuccess: false, files, "");
            history.IsBusy = () => busy;
            history.RerunRequested += (_, e) => requests.Add(e.Files);
            history.Rerun(OnlyRow(history));
            return OnlyRow(history);
        }

        string busyText = Strings.T("ui_history_missing_busy_with_other_files_try");
        Assert.Equal(busyText, Press(first).Notice);
        busy = false;

        Assert.True(!Press(first, second).HasNotice, "Nothing is missing, so there is nothing to say.");
        Assert.True(requests.Single().SequenceEqual([first, second]), "Every file must be converted again.");

        Assert.Equal(Strings.F("ui_history_missing_file", ("name", GoneFile)), Press(gone).Notice);
        Assert.Equal(Strings.F("ui_history_missing_all", (CountParam, 2)), Press(gone, gone + "2").Notice);
        Assert.Equal(1, requests.Count, "Missing files must not start anything.");

        HistoryRowViewModel some = Press(first, gone, second);
        Assert.Equal(Strings.F("ui_history_missing_some", ("total", 3), (CountParam, 1), ("names", GoneFile)), some.Notice);
        Assert.Equal(Strings.F("ui_history_missing_process_others", (CountParam, 2)), some.NoticeActionText);
        busy = true;
        some.RunNoticeAction();
        Assert.Equal(busyText, some.Notice);
        busy = false;

        Press(first, gone, second).RunNoticeAction();
        Assert.True(requests.Count == 2 && requests[1].SequenceEqual([first, second]), "Only the files that are left must be converted.");
    });

    private static void TestResumeChecksFiles() => WithHistoryFiles((dir, opener) =>
    {
        string first = Path.Combine(dir, FirstFile);
        string second = Path.Combine(dir, SecondFile);
        string gone = Path.Combine(dir, GoneFile);
        var resumed = new List<IReadOnlyList<string>>();

        HistoryViewModel Press(params string[] files)
        {
            HistoryViewModel history = AddParked(opener, files, nextIndex: 1);
            history.ResumeRequested += (_, e) => resumed.Add(e.Task.Files);
            history.Resume(history.ParkedRows.Single());
            return history;
        }

        Press(gone, first);
        Assert.True(resumed.Single().SequenceEqual([gone, first]), "Files that are already done may be missing.");

        HistoryViewModel some = Press(first, gone, second);
        HistoryRowViewModel row = some.ParkedRows.Single();
        Assert.Equal(Strings.F("ui_history_resume_missing_some", ("total", 2), (CountParam, 1), ("names", GoneFile)), row.Notice);
        Assert.Equal(1, resumed.Count, "The task must stay parked until the user chooses.");
        row.RunNoticeAction();
        Assert.True(resumed.Count == 2 && resumed[1].SequenceEqual([first, second]), "The missing file must be left out.");

        HistoryViewModel none = Press(first, gone);
        row = none.ParkedRows.Single();
        Assert.Equal(Strings.F("ui_history_missing_file", ("name", GoneFile)), row.Notice);
        Assert.Equal(Strings.T("ui_history_resume_remove_task"), row.NoticeActionText);
        row.RunNoticeAction();
        Assert.True(!none.HasParked && resumed.Count == 2, "Dropping the task must take it out of the list without running it.");
    });

    private static HistoryRowViewModel OnlyRow(HistoryViewModel history) => history.Groups.Single().Rows.Single();

    private static HistoryViewModel AddFinished(IExternalOpener opener, bool isSuccess, string[] inputs, string output)
    {
        ClearHistoryFiles();
        string id = ClickraStorage.StartTask(CompressPdfCommand, inputs.Length, string.Join(';', inputs));
        ClickraStorage.CompleteTask(id, CompressPdfCommand, new CompleteTaskRequest
        {
            StartTime = "2026-12-12 06:16:39",
            EndTime = "2026-12-12 06:16:40",
            IsSuccess = isSuccess,
            InputPaths = string.Join(';', inputs),
            OutputPath = output,
        });
        return new HistoryViewModel(new DesktopServices { External = opener });
    }

    private static HistoryViewModel AddParked(IExternalOpener opener, string[] inputs, int nextIndex)
    {
        ClearHistoryFiles();
        string id = ClickraStorage.StartTask(CompressPdfCommand, inputs.Length, string.Join(';', inputs));
        ClickraStorage.SetTaskInProgress(id);
        ClickraStorage.ParkTask(id, "Paused in test", nextIndex);
        return new HistoryViewModel(new DesktopServices { External = opener });
    }

    /// <summary>Starts from an empty history, so that a test sees only the task it adds.</summary>
    private static void ClearHistoryFiles()
    {
        var history = new HistoryViewModel(new DesktopServices { External = new RecordingOpener() });
        foreach (HistoryRowViewModel row in history.ParkedRows.Concat(history.ActiveRows)) ClickraStorage.DeleteTask(row.Id);
        File.Delete(Path.Combine(ClickraStorage.GetDataDir(), "history.log"));
    }

    private static void WithHistoryFiles(Action<string, RecordingOpener> test)
    {
        string dir = Path.Combine(Path.GetTempPath(), "clickra_open_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, FirstFile), "1");
            File.WriteAllText(Path.Combine(dir, SecondFile), "2");
            test(dir, new RecordingOpener());
        }
        finally
        {
            ClearHistoryFiles();
            TryDeleteDir(dir);
        }
    }

    /// <summary>Remembers what would have been opened; Shown is true when a file was to be selected in its folder.</summary>
    private sealed class RecordingOpener : IExternalOpener
    {
        public List<(bool Shown, string Target)> Calls { get; } = [];

        public void Open(string target) => Calls.Add((false, target));
        public void Reveal(string file) => Calls.Add((true, file));
    }
}
