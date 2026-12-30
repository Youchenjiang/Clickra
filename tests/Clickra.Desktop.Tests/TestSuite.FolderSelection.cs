using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;

namespace Clickra.Desktop.Tests;

/// <summary>Folders selected in the right-click menu: converting the files in them, and renaming the folders themselves.</summary>
static partial class TestSuite
{
    private const string MergePdfCommand = "merge-pdf";
    private const string PhotoName = "a.jpg";
    private const string ImageCompressCommand = "img-compress";
    private const string BatchRenameCommand = "batch-rename";

    public static void RegisterFolderSelectionTests(TestRunner runner)
    {
        runner.Run("Folders: a conversion gets the files of the folder that it can convert", TestFolderBecomesItsFiles);
        runner.Run("Folders: a file selected together with its folder is converted once", TestFileInsideSelectedFolderIsTakenOnce);
        runner.Run("Folders: the small window converts the files in the folder", TestSmallWindowConvertsFolder);
        runner.Run("Folders: the small window says that a folder has no fitting files", TestSmallWindowFolderWithoutFiles);
        runner.Run("Folders: the small window says that a folder has too few files to combine", TestSmallWindowFolderWithTooFewFiles);
        runner.Run("Folders: renaming keeps the folders and says so in every text", TestRenameWindowListsFolders);
        runner.Run("Folders: the small window renames folders and opens where they are", TestSmallWindowRenamesFolders);
        runner.Run("Folders: a rename that fails names the reason and changes nothing", TestSmallWindowRenameFailure);
        runner.Run("Folders: the main window renames same-named folders from two places", TestMainWindowRenamesSameNamedFolders);
        runner.Run("Folders: starting the main window with a folder adds its files", TestMainWindowStartsWithFolder);
    }

    private static void TestFolderBecomesItsFiles() => InFolderScene(root =>
    {
        string album = MakeFolder(root, "album", "b10.jpg", "b2.jpg", "notes.txt", ".hidden.jpg", "~$b2.jpg");
        if (OperatingSystem.IsWindows()) File.SetAttributes(Path.Combine(album, ".hidden.jpg"), FileAttributes.Hidden);
        MakeFolder(album, "older", "c.jpg");

        StartupArguments startup = StartupArguments.Parse([ImageCompressCommand, album + Path.DirectorySeparatorChar]);

        Assert.True(startup.FromFolders, "The selection came from a folder.");
        Assert.Equal("b2.jpg|b10.jpg", string.Join("|", startup.Files.Select(Path.GetFileName)));
        Assert.True(!StartupArguments.Parse([ImageCompressCommand, Path.Combine(album, "b2.jpg")]).FromFolders, "A file is not a folder.");
    });

    private static void TestFileInsideSelectedFolderIsTakenOnce() => InFolderScene(root =>
    {
        string album = MakeFolder(root, "album", PhotoName, "b.jpg");
        string loose = MakeFile(root, "loose.jpg");

        StartupArguments startup = StartupArguments.Parse([ImageCompressCommand, album, Path.Combine(album, PhotoName), loose]);

        Assert.Equal("a.jpg|b.jpg|loose.jpg", string.Join("|", startup.Files.Select(Path.GetFileName)));
    });

    private static void TestSmallWindowConvertsFolder() => InFolderScene(root =>
    {
        string folder = MakeFolder(root, "slides");
        CreateValidPdf(Path.Combine(folder, "one.pdf"), pages: 1);
        CreateValidPdf(Path.Combine(folder, "two.pdf"), pages: 1);
        string output = MakeFolder(root, "out");
        SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, output);
        StartupArguments startup = StartupArguments.Parse([CompressPdfCommand, folder]);

        RunOnUiThread(async _ =>
        {
            var vm = new CompactProgressViewModel(startup.Command!, startup.Files);
            Assert.True(!vm.ShowTooFewFilesInFolders(), "Two files are enough.");
            await vm.StartAsync();

            Assert.Equal(CompactWindowState.Succeeded, vm.State);
            Assert.Equal(2, vm.SucceededCount);
            Assert.Equal(2, Directory.GetFiles(output).Length);
        });
    });

    private static void TestSmallWindowFolderWithoutFiles() => InFolderScene(root =>
    {
        string folder = MakeFolder(root, "texts", "a.txt");
        StartupArguments startup = StartupArguments.Parse([CompressPdfCommand, folder]);
        Assert.True(startup.FromFolders && startup.Files.Count == 0, "No file in the folder is a PDF.");

        RunOnUiThread(_ =>
        {
            var vm = new CompactProgressViewModel(CompressPdfCommand, startup.Files);

            Assert.True(vm.ShowTooFewFilesInFolders() && vm.HasTooFewFilesInFolders, "An empty result must be explained.");
            Assert.Equal(CompactWindowState.HasFailed, vm.State);
            Assert.Equal(Strings.T("ui_compact_folder_no_files"), vm.ResultSummary);
            Assert.True(vm.ResultDetail.Contains(vm.FeatureTitle, StringComparison.Ordinal), "The reason names the action.");
            Assert.True(!vm.HasHighlightFile && vm.ShowStoppedDetail, "The reason is shown, and no single file is to blame.");
            return Task.CompletedTask;
        });
    });

    private static void TestSmallWindowFolderWithTooFewFiles() => InFolderScene(root =>
    {
        string folder = MakeFolder(root, "single", "only.pdf");
        StartupArguments startup = StartupArguments.Parse([MergePdfCommand, folder]);

        RunOnUiThread(_ =>
        {
            var vm = new CompactProgressViewModel(MergePdfCommand, startup.Files);

            Assert.True(vm.ShowTooFewFilesInFolders(), "One PDF cannot be combined.");
            Assert.Equal(Strings.T("ui_compact_folder_too_few_files"), vm.ResultSummary);
            Assert.True(vm.ResultDetail.Contains('2', StringComparison.Ordinal), "The reason says how many are needed.");
            return Task.CompletedTask;
        });
    });

    private static void TestRenameWindowListsFolders() => InFolderScene(root =>
    {
        string[] folders = [MakeFolder(root, "Trip 1", PhotoName), MakeFolder(root, "Trip 2", PhotoName)];
        StartupArguments startup = StartupArguments.Parse([BatchRenameCommand, .. folders]);
        Assert.Equal(string.Join("|", folders), string.Join("|", startup.Files));

        var rename = new RenameWorkspaceViewModel();
        rename.SetFiles(startup.Files);
        rename.FindText = "Trip";
        rename.ReplaceWith = "Tour";

        Assert.Equal("Tour 1|Tour 2", string.Join("|", rename.Preview.Select(r => r.NewName)));
        Assert.True(rename.CanRename && !rename.HasExtensions, "Folders can be renamed and have no extension.");
        Assert.Equal(Strings.Count("ui_files_count_folders", 2), rename.SelectionText);
        Assert.Equal(Strings.Count("ui_rename_button_folders", 2), rename.RenameButtonText);

        rename.SetFiles([folders[0], MakeFile(root, "Trip 3.txt")]);
        Assert.True(rename.HasExtensions, "A file among them has an extension.");
        Assert.Equal(Strings.Count("ui_files_count_items", 2), rename.SelectionText);
    });

    private static void TestSmallWindowRenamesFolders() => InFolderScene(root =>
    {
        string[] folders = [MakeFolder(root, "Trip 1", PhotoName), MakeFolder(root, "Trip 2")];
        // Renamed items stay where they are, so the folder for converted files must not be shown.
        SettingsController.OutputDirectory = new OutputDirectoryPreference(OutputDirectoryKind.Custom, MakeFolder(root, "out"));

        RunOnUiThread(async ct =>
        {
            var vm = new CompactProgressViewModel(BatchRenameCommand, folders);
            Assert.True(!vm.ShowTooFewFilesInFolders(), "Folders are what a rename works on.");
            vm.PrepareBatchRenameOptions();
            vm.Rename!.FindText = "Trip";
            vm.Rename.ReplaceWith = "Tour";
            vm.ConfirmOptions();
            await WaitUntilAsync(() => vm.State is CompactWindowState.Succeeded or CompactWindowState.HasFailed, ct);

            Assert.Equal(CompactWindowState.Succeeded, vm.State);
            Assert.True(File.Exists(Path.Combine(root, "Tour 1", PhotoName)) && Directory.Exists(Path.Combine(root, "Tour 2")),
                "Both folders must have the new name, with their files.");
            Assert.Equal(Strings.Count("ui_compact_renamed_count_folders", 2), vm.SucceededTitleText);
            Assert.Equal(root, vm.OutputLocationFullPath);
        });
    });

    private static void TestSmallWindowRenameFailure() => InFolderScene(root =>
    {
        string[] folders = [MakeFolder(root, "Trip 1"), MakeFolder(root, "Trip 2")];

        RunOnUiThread(async ct =>
        {
            var vm = new CompactProgressViewModel(BatchRenameCommand, folders);
            vm.PrepareBatchRenameOptions();
            vm.Rename!.FindText = "Trip";
            vm.Rename.ReplaceWith = "Tour";
            // It is gone between the preview and the button.
            Directory.Delete(folders[1]);
            vm.ConfirmOptions();
            await WaitUntilAsync(() => vm.State is CompactWindowState.Succeeded or CompactWindowState.HasFailed, ct);

            Assert.Equal(CompactWindowState.HasFailed, vm.State);
            Assert.Equal(Strings.T("ui_result_not_renamed"), vm.ResultSummary);
            Assert.True(vm.ResultDetail.Length > 0, "The reason must be shown.");
            Assert.True(Directory.Exists(folders[0]), "The other folder keeps its name.");
        });
    });

    private static void TestMainWindowRenamesSameNamedFolders() => InFolderScene(root =>
    {
        string[] folders = [MakeFolder(root, Path.Combine("2025", "Photos")), MakeFolder(root, Path.Combine("2026", "Photos"))];

        RunOnUiThread(async ct =>
        {
            var vm = new ConvertViewModel();
            Assert.True(vm.PrepareRerun(BatchRenameCommand, folders), "Folders can be renamed again from the history.");
            Assert.Equal(2, vm.SelectedFiles.Count);
            Assert.True(vm.SelectedFiles.All(f => f.IsFolder && f.Extension.Length == 0), "The folders themselves are selected.");
            vm.Rename.FindText = "Photos";
            vm.Rename.ReplaceWith = "Pictures";
            await vm.StartConversionAsync();
            await WaitUntilAsync(() => vm.State == ConvertWorkflowState.Completed, ct);

            Assert.Equal(Strings.Count("ui_result_renamed_count_folders", 2), vm.ResultSummary);
            Assert.True(Directory.Exists(Path.Combine(root, "2025", "Pictures")) && Directory.Exists(Path.Combine(root, "2026", "Pictures")),
                "Each folder is renamed where it is.");
        });
    });

    private static void TestMainWindowStartsWithFolder() => InFolderScene(root =>
    {
        string album = MakeFolder(root, "album", PhotoName, "b.jpg");
        StartupArguments startup = StartupArguments.Parse([album]);
        Assert.True(!startup.IsContextMenuMode && startup.Files.Count == 1, "A folder without a command opens the main window.");

        RunOnUiThread(_ =>
        {
            var vm = new ConvertViewModel();
            vm.AddFiles(startup.Files);
            Assert.Equal("a.jpg|b.jpg", string.Join("|", vm.SelectedFiles.Select(f => f.Name)));
            return Task.CompletedTask;
        });
    });

    private static void InFolderScene(Action<string> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "clickra_folders_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        OutputDirectoryPreference savedOutput = SettingsController.OutputDirectory;
        try
        {
            test(root);
        }
        finally
        {
            SettingsController.OutputDirectory = savedOutput;
            TryDeleteDir(root);
        }
    }

    private static string MakeFolder(string parent, string name, params string[] files)
    {
        string folder = Path.Combine(parent, name);
        Directory.CreateDirectory(folder);
        foreach (string file in files) MakeFile(folder, file);
        return folder;
    }

    private static string MakeFile(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, name);
        return path;
    }
}
