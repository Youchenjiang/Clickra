using Clickra.Core.Presentation.Convert;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string WorkspacePdfFile = "a.pdf";
    private const string MergePdfCommand = "merge-pdf";
    private const string CompressPdfCommand = "compress-pdf";
    private const string Md2WordCommand = "md2word";

    public static void RegisterConversionWorkspaceStateTests(TestRunner runner)
    {
        runner.Run("Conversion workspace keeps explicit compatible command selections", TestConversionWorkspaceKeepsCompatibleSelection);
        runner.Run("Conversion workspace reroutes incompatible imports to the shared default", TestConversionWorkspaceReroutesIncompatibleImport);
        runner.Run("Conversion workspace enforces minimum files and run state", TestConversionWorkspaceStartEligibility);
        runner.Run("Conversion workspace preserves command choice when files are cleared", TestConversionWorkspaceClearPreservesCommand);
        runner.Run("Conversion workspace exposes a live read-only file view", TestConversionWorkspaceSelectedFilesView);
        runner.Run("Conversion workspace supports batch rename across heterogeneous file types", TestConversionWorkspaceBatchRenameCompatibility);
        runner.Run("Conversion workspace only renames a folder, even one named like a file", TestConversionWorkspaceFolderNamedLikeFile);
        runner.Run("ConvertCommandRegistry flags actions requiring options before context menu execution", TestContextMenuRequiresOptionsFlag);
    }

    private static void TestConversionWorkspaceKeepsCompatibleSelection()
    {
        var state = new ConvertWorkspaceController();
        state.AddFiles(new[] { WorkspacePdfFile, "b.pdf" });
        Assert.True(state.TrySelectCommand(MergePdfCommand), "A two-PDF selection must accept merge-pdf.");

        state.AddFiles(new[] { "c.pdf", "A.PDF" });

        Assert.Equal(3, state.SelectedFiles.Count);
        Assert.Equal(MergePdfCommand, state.SelectedCommand ?? "");
        Assert.True(state.CanStart, "A compatible explicit command with files must be startable.");
    }

    private static void TestConversionWorkspaceReroutesIncompatibleImport()
    {
        var state = new ConvertWorkspaceController();
        Assert.False(state.TrySelectCommand("not-a-command"), "Unknown commands must never become selected workspace commands.");
        state.AddFiles(new[] { WorkspacePdfFile });
        Assert.True(state.TrySelectCommand(CompressPdfCommand), "A single PDF must accept compress-pdf.");

        state.AddFiles(new[] { "b.png" });

        Assert.True(state.SelectedCommand is null,
            "Mixed file types must clear an incompatible command when the shared default is undefined.");
        Assert.False(state.CanStart, "A mixed selection with no shared default must not be startable.");
    }

    private static void TestConversionWorkspaceFolderNamedLikeFile()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"clickra-folder-{Guid.NewGuid():N}.pdf");
        Directory.CreateDirectory(folder);
        try
        {
            var state = new ConvertWorkspaceController();
            state.AddFiles(new[] { folder });

            Assert.True(state.SelectedCommand is null, "A folder has no default conversion, whatever its name ends with.");
            Assert.False(state.TrySelectCommand(CompressPdfCommand), "A folder is not a PDF.");
            Assert.True(state.TrySelectCommand("batch-rename"), "A folder can be renamed.");

            state.ReplaceFiles(new[] { WorkspacePdfFile });
            Assert.True(state.TrySelectCommand(CompressPdfCommand), "Files chosen after the folder can be converted again.");
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    private static void TestConversionWorkspaceStartEligibility()
    {
        var state = new ConvertWorkspaceController();
        state.AddFiles(new[] { WorkspacePdfFile });

        Assert.False(state.TrySelectCommand(MergePdfCommand), "merge-pdf must reject a single PDF because it requires multiple files.");
        Assert.True(state.TrySelectCommand(CompressPdfCommand), "compress-pdf must accept a single PDF.");
        Assert.True(state.CanStart, "A compatible idle workspace must be startable.");

        state.BeginRun();
        Assert.True(state.IsRunning, "BeginRun must mark the workspace as running.");
        Assert.False(state.CanStart, "A running workspace must not expose another start action.");

        state.EndRun();
        Assert.True(state.CanStart, "EndRun must restore start eligibility for an unchanged valid selection.");
    }

    private static void TestConversionWorkspaceClearPreservesCommand()
    {
        var state = new ConvertWorkspaceController();
        state.AddFiles(new[] { "a.md" });
        Assert.True(state.TrySelectCommand(Md2WordCommand), "A Markdown selection must accept md2word.");

        state.ClearFiles();

        Assert.Equal(0, state.SelectedFiles.Count);
        Assert.Equal(Md2WordCommand, state.SelectedCommand ?? "");
        Assert.False(state.CanStart, "An empty selection must not be startable even when a command remains selected.");
        Assert.True(state.IsCommandCompatible(Md2WordCommand), "Commands remain selectable while the workspace has no files.");
    }

    private static void TestConversionWorkspaceSelectedFilesView()
    {
        var state = new ConvertWorkspaceController();
        IReadOnlyList<string> selectedFiles = state.SelectedFiles;

        Assert.False(selectedFiles is List<string>,
            "SelectedFiles must not expose the mutable List backing instance.");
        Assert.True(selectedFiles is ICollection<string> collection && collection.IsReadOnly,
            "SelectedFiles must expose a collection view that rejects direct mutation.");

        state.AddFiles(new[] { WorkspacePdfFile });

        Assert.Equal(1, selectedFiles.Count);
        Assert.Equal(WorkspacePdfFile, selectedFiles[0]);
    }

    private const string BatchRenameCommand = ConvertWorkspaceController.BatchRenameCommand;

    private static void TestConversionWorkspaceBatchRenameCompatibility()
    {
        var state = new ConvertWorkspaceController();
        Assert.True(ConvertWorkspaceController.IsKnownCommand(BatchRenameCommand),
            "batch-rename must be recognized as a known presentation command.");
        Assert.Equal("cmd_batch_rename", ConvertWorkspaceController.GetCommandLabelKey(BatchRenameCommand));
        Assert.True(state.TrySelectCommand(BatchRenameCommand),
            "batch-rename must be selectable with an empty initial selection.");

        state.AddFiles(new[] { "notes.txt", "photo.png", "document.pdf", "presentation.pptx" });
        Assert.Equal(BatchRenameCommand, state.SelectedCommand ?? "");
        Assert.True(state.CanStart, "batch-rename must accept mixed heterogeneous file types.");

        var validation = state.ValidateSelection();
        Assert.True(validation.IsValid, "batch-rename validation must be valid with 4 mixed files.");

        string[] extensions = ConvertWorkspaceController.GetAllowedExtensions(BatchRenameCommand);
        Assert.True(extensions.Length == 1 && extensions[0] == "*.*",
            "batch-rename allowed extensions must represent all files (*.*).");

        IReadOnlyList<string> pickerExtensions = state.GetPickerExtensions();
        Assert.True(pickerExtensions.Count == 1 && pickerExtensions[0] == "*",
            "batch-rename picker extensions must provide unrestricted wildcard filter (*).");
    }

    private static void TestContextMenuRequiresOptionsFlag()
    {
        string[] requiresOptions = ["print-pdf", "split-pdf", "batch-rename", "md2pdf", "md2word", "pdf2img", "img-crop"];
        foreach (string cmd in requiresOptions)
        {
            Assert.True(Clickra.Core.Application.ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(cmd),
                $"{cmd} must require options before context menu execution.");
        }

        string[] directRun = [
            CompressPdfCommand, "merge-pdf", "decrypt-pdf", "translate-pdf",
            "ppt2pdf", "word2pdf", "excel2pdf", "word2md", "pdf2md", "to-traditional", "to-simplified",
            "img2pdf", "img-merge", "img-stitch", "img-compress",
            "rotate-right", "rotate-left", "rotate-180", "flip-horizontal", "flip-vertical",
            "img-to-png", "img-to-jpg", "img-to-webp", "img-to-gif", "img-to-heic"
        ];
        foreach (string cmd in directRun)
        {
            Assert.False(Clickra.Core.Application.ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(cmd),
                $"{cmd} must run directly in compact window without options first.");
        }

        Assert.False(Clickra.Core.Application.ConvertCommandRegistry.RequiresOptionsBeforeContextMenu(null),
            "null command must return false.");
        Assert.False(Clickra.Core.Application.ConvertCommandRegistry.RequiresOptionsBeforeContextMenu("unknown-cmd"),
            "unknown command must return false.");
    }
}
