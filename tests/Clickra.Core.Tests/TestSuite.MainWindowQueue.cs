using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string QueueTypeName = "Clickra.Desktop.ViewModels.ConversionJobQueue";
    private const string SpecTypeName = "Clickra.Desktop.ViewModels.ConversionJobSpec";
    private const string CmdCompressPdf = "compress-pdf";
    private const string CmdPpt2Pdf = "ppt2pdf";
    private const string TitlePpt1 = "PPT 1";
    private const string ToolPowerPoint = "PowerPoint";
    private const string ToolPdfAndImage = "PdfAndImage";
    private const string StateRunning = "Running";
    private const string StateQueued = "Queued";
    private const string StateCompleted = "Completed";

    public static void RegisterMainWindowQueueTests(TestRunner runner)
    {
        runner.RunGuard("MainWindow queue: CompactProgressWindow types do not reference ConversionJobQueue", GuardCompactDoesNotReferenceQueue);
        runner.Run("MainWindow queue: 3 PDFs run 2 concurrent and 1 queued then advance on completion", TestQueueThreePdfsConcurrencyAndAdvance);
        runner.Run("MainWindow queue: 2 PPT and 1 PDF run 1 PPT + 1 PDF while 2nd PPT waits for PowerPoint", TestQueueTwoPptAndOnePdfEngineQuota);
        runner.Run("MainWindow queue: PDF skips ahead of queued PPT when PowerPoint quota is full", TestQueuePdfSkipsBlockedPpt);
        runner.Run("MainWindow queue: prioritize starts immediately when slot free and yields/resumes when full", TestQueuePrioritizeWithAndWithoutCapacity);
        runner.Run("MainWindow queue: prioritize yielding on last file completes instead of resuming", TestQueuePrioritizeLastFileCompletes);
        runner.Run("MainWindow queue: remove queued job and stop running job advances next", TestQueueRemoveAndStopAdvances);
        runner.Run("MainWindow queue: NeedsAttention (password) frees concurrent slot and engine quota", TestQueueNeedsAttentionFreesQuota);
        runner.Run("MainWindow queue: GetToolKindForCommand resolves by command, file extension, and LibreOffice preference", TestToolKindResolutionByCommandAndFile);
        runner.Run("MainWindow queue: mixed-tool job waits until all required tool quotas are free", TestQueueMixedToolSetRequiresAllQuotas);
        runner.Run("MainWindow queue: queued job keeps snapshotted output directory after settings change", TestQueuedJobUsesSnapshottedOutputDirectory);
    }

    private sealed class QueueHarness
    {
        public Assembly DesktopAssembly { get; }
        public Type QueueType { get; }
        public Type SpecType { get; }
        public object Queue { get; }

        public QueueHarness()
        {
            DesktopAssembly = LoadDesktopAssemblyForQueueTests();
            QueueType = DesktopAssembly.GetType(QueueTypeName)!;
            SpecType = DesktopAssembly.GetType(SpecTypeName)!;
            Queue = Activator.CreateInstance(QueueType) ?? throw new InvalidOperationException("Failed to create queue.");
        }

        public object Enqueue(string cmd, string title, int fileCount, string toolKindName)
        {
            object spec = CreateSpec(SpecType, cmd, title, fileCount, toolKindName);
            return EnqueueSpec(spec);
        }

        public object EnqueueSpec(object spec) =>
            QueueType.GetMethod("Enqueue")!.Invoke(Queue, new[] { spec })!;

        public void MarkCompleted(object entry, bool succeeded) =>
            QueueType.GetMethod("MarkCompleted")!.Invoke(Queue, new object[] { GetEntryId(entry), succeeded });

        public bool Prioritize(object entry) =>
            (bool)QueueType.GetMethod("Prioritize")!.Invoke(Queue, new object[] { GetEntryId(entry) })!;

        public void MarkYielded(object entry, int nextFileIndex) =>
            QueueType.GetMethod("MarkYielded")!.Invoke(Queue, new object[] { GetEntryId(entry), nextFileIndex });

        public bool Remove(object entry) =>
            (bool)QueueType.GetMethod("Remove")!.Invoke(Queue, new object[] { GetEntryId(entry) })!;

        public void MarkStopped(object entry) =>
            QueueType.GetMethod("MarkStopped")!.Invoke(Queue, new object[] { GetEntryId(entry) });

        public void MarkNeedsAttention(object entry) =>
            QueueType.GetMethod("MarkNeedsAttention")!.Invoke(Queue, new object[] { GetEntryId(entry) });
    }

    private static void GuardCompactDoesNotReferenceQueue()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);

        string[] isolatedPaths =
        {
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewsDir, "CompactProgressWindow.axaml.cs"),
            Path.Combine(root, "src", DesktopDirName, DesktopViewModelsDir, "CompactProgressViewModel.cs"),
            Path.Combine(root, "src", DesktopDirName, "QuietContextMenuRunner.cs"),
        };

        foreach (string path in isolatedPaths)
        {
            string text = File.ReadAllText(path);
            Assert.True(!text.Contains("ConversionJobQueue", StringComparison.Ordinal),
                $"Compact/quiet mode file must not reference ConversionJobQueue: {Path.GetFileName(path)}");
        }
    }

    private static Assembly LoadDesktopAssemblyForQueueTests()
    {
        string? root = FindRepoRoot();
        if (root is null) throw new TestSkippedException(RepositoryRootMissingMessage);
        string dll = Path.Combine(root, "src", DesktopDirName, "bin", "Release", DesktopNet8Tfm, DesktopDllFile);
        if (!File.Exists(dll))
            dll = Path.Combine(root, "src", DesktopDirName, "bin", "Debug", DesktopNet8Tfm, DesktopDllFile);
        if (!File.Exists(dll)) throw new TestSkippedException("Clickra.Desktop.dll not built.");
        return Assembly.LoadFrom(dll);
    }

    private static object CreateSpec(Type specType, string cmd, string title, int fileCount, string toolKindName)
    {
        Clickra.Shared.ConversionToolKind toolKind = Enum.Parse<Clickra.Shared.ConversionToolKind>(toolKindName);
        var files = new string[fileCount];
        for (int i = 0; i < fileCount; i++) files[i] = $"file_{i + 1}.dat";
        return Activator.CreateInstance(
            specType,
            cmd,
            title,
            files,
            new Dictionary<string, object>(),
            null,
            toolKind,
            null) ?? throw new InvalidOperationException("Failed to create spec.");
    }

    private static string GetEntryState(object entry) =>
        entry.GetType().GetProperty("State")!.GetValue(entry)!.ToString()!;

    private static string GetEntryWaitReason(object entry) =>
        entry.GetType().GetProperty("WaitReason")!.GetValue(entry)!.ToString()!;

    private static Guid GetEntryId(object entry) =>
        (Guid)entry.GetType().GetProperty("Id")!.GetValue(entry)!;

    private static void TestQueueThreePdfsConcurrencyAndAdvance()
    {
        var harness = new QueueHarness();
        object j1 = harness.Enqueue(CmdCompressPdf, "PDF 1", 2, ToolPdfAndImage);
        object j2 = harness.Enqueue(CmdCompressPdf, "PDF 2", 2, ToolPdfAndImage);
        object j3 = harness.Enqueue(CmdCompressPdf, "PDF 3", 2, ToolPdfAndImage);

        Assert.Equal(StateRunning, GetEntryState(j1));
        Assert.Equal(StateRunning, GetEntryState(j2));
        Assert.Equal(StateQueued, GetEntryState(j3));
        Assert.Equal("ConcurrencyLimit", GetEntryWaitReason(j3));

        harness.MarkCompleted(j1, true);
        Assert.Equal(StateCompleted, GetEntryState(j1));
        Assert.Equal(StateRunning, GetEntryState(j3));
    }

    private static void TestQueueTwoPptAndOnePdfEngineQuota()
    {
        var harness = new QueueHarness();
        object ppt1 = harness.Enqueue(CmdPpt2Pdf, TitlePpt1, 2, ToolPowerPoint);
        object ppt2 = harness.Enqueue(CmdPpt2Pdf, "PPT 2", 2, ToolPowerPoint);
        object pdf1 = harness.Enqueue(CmdCompressPdf, "PDF 1", 2, ToolPdfAndImage);

        Assert.Equal(StateRunning, GetEntryState(ppt1));
        Assert.Equal(StateQueued, GetEntryState(ppt2));
        Assert.Equal("EngineBusy", GetEntryWaitReason(ppt2));
        Assert.Equal(ToolPowerPoint, ppt2.GetType().GetProperty("WaitingEngine")!.GetValue(ppt2)!.ToString()!);
        Assert.Equal(StateRunning, GetEntryState(pdf1));
    }

    private static void TestQueuePdfSkipsBlockedPpt()
    {
        var harness = new QueueHarness();
        object ppt1 = harness.Enqueue(CmdPpt2Pdf, TitlePpt1, 2, ToolPowerPoint);
        object ppt2 = harness.Enqueue(CmdPpt2Pdf, "PPT 2", 2, ToolPowerPoint);
        object pdf1 = harness.Enqueue(CmdCompressPdf, "PDF 1", 2, ToolPdfAndImage);

        Assert.Equal(StateRunning, GetEntryState(ppt1));
        Assert.Equal(StateQueued, GetEntryState(ppt2));
        Assert.Equal(StateRunning, GetEntryState(pdf1));
    }

    private static void TestQueuePrioritizeWithAndWithoutCapacity()
    {
        var harness = new QueueHarness();

        // Case A: free slot -> starts immediately
        object freePpt = harness.Enqueue(CmdPpt2Pdf, "PPT Free", 2, ToolPowerPoint);
        Assert.Equal(StateRunning, GetEntryState(freePpt));
        harness.MarkCompleted(freePpt, true);

        // Case B: full capacity -> most recently started running job yields, then resumes from nextFileIndex
        object j1 = harness.Enqueue(CmdCompressPdf, "Job 1", 3, ToolPdfAndImage);
        object j2 = harness.Enqueue(CmdCompressPdf, "Job 2", 3, ToolPdfAndImage);
        object j3 = harness.Enqueue(CmdCompressPdf, "Job 3", 2, ToolPdfAndImage);

        Assert.True(harness.Prioritize(j3), "Prioritize should succeed.");
        Assert.True((bool)j2.GetType().GetProperty("PauseForYieldRequested")!.GetValue(j2)!, "Most recently started job (Job 2) must yield.");
        Assert.True(!(bool)j1.GetType().GetProperty("PauseForYieldRequested")!.GetValue(j1)!, "Older running job (Job 1) stays running.");

        harness.MarkYielded(j2, 1);
        Assert.Equal("PausedYielded", GetEntryState(j2));
        Assert.Equal(StateRunning, GetEntryState(j3));

        harness.MarkCompleted(j3, true);
        Assert.Equal(StateRunning, GetEntryState(j2));
        Assert.Equal(1, (int)j2.GetType().GetProperty("NextFileIndex")!.GetValue(j2)!);
    }

    private static void TestQueuePrioritizeLastFileCompletes()
    {
        var harness = new QueueHarness();
        harness.Enqueue(CmdCompressPdf, "Job 1", 2, ToolPdfAndImage);
        object j2 = harness.Enqueue(CmdCompressPdf, "Job 2", 2, ToolPdfAndImage);
        object j3 = harness.Enqueue(CmdCompressPdf, "Job 3", 2, ToolPdfAndImage);

        harness.Prioritize(j3);
        harness.MarkYielded(j2, 2);

        Assert.Equal(StateCompleted, GetEntryState(j2));
        Assert.Equal(StateRunning, GetEntryState(j3));
    }

    private static void TestQueueRemoveAndStopAdvances()
    {
        var harness = new QueueHarness();
        object j1 = harness.Enqueue(CmdCompressPdf, "Job 1", 2, ToolPdfAndImage);
        harness.Enqueue(CmdCompressPdf, "Job 2", 2, ToolPdfAndImage);
        object j3 = harness.Enqueue(CmdCompressPdf, "Job 3", 2, ToolPdfAndImage);
        object j4 = harness.Enqueue(CmdCompressPdf, "Job 4", 2, ToolPdfAndImage);

        Assert.True(harness.Remove(j3), "Removing queued job must return true.");
        Assert.True(!harness.Remove(j1), "Removing running job must return false.");

        harness.MarkStopped(j1);
        Assert.Equal(StateCompleted, GetEntryState(j1));
        Assert.True((bool)j1.GetType().GetProperty("StoppedByUser")!.GetValue(j1)!, "StoppedByUser must be true.");
        Assert.Equal(StateRunning, GetEntryState(j4));
    }

    private static void TestQueueNeedsAttentionFreesQuota()
    {
        var harness = new QueueHarness();
        object ppt1 = harness.Enqueue(CmdPpt2Pdf, TitlePpt1, 2, ToolPowerPoint);
        object ppt2 = harness.Enqueue(CmdPpt2Pdf, "PPT 2", 2, ToolPowerPoint);
        Assert.Equal(StateQueued, GetEntryState(ppt2));

        harness.MarkNeedsAttention(ppt1);
        Assert.Equal("NeedsAttention", GetEntryState(ppt1));
        Assert.Equal(StateRunning, GetEntryState(ppt2));

        harness.MarkCompleted(ppt1, true);
        Assert.Equal(StateCompleted, GetEntryState(ppt1));
    }

    private static void TestToolKindResolutionByCommandAndFile()
    {
        Assert.True(Clickra.Shared.ConversionToolKind.PowerPoint ==
            Clickra.Core.Application.ConvertCommandRegistry.GetToolKindForCommand(CmdPpt2Pdf, "slides.pptx"),
            "ppt2pdf with .pptx must resolve to PowerPoint.");
        Assert.True(Clickra.Shared.ConversionToolKind.Word ==
            Clickra.Core.Application.ConvertCommandRegistry.GetToolKindForCommand("batch-rename", ".docx"),
            "batch-rename with .docx must resolve to Word.");
        Assert.True(Clickra.Shared.ConversionToolKind.PdfAndImage ==
            Clickra.Core.Application.ConvertCommandRegistry.GetToolKindForCommand(CmdCompressPdf, "doc.pdf"),
            "compress-pdf with .pdf must resolve to PdfAndImage.");

        var loTools = Clickra.Core.Application.ConvertCommandRegistry.ResolveEffectiveToolKinds(
            "word2pdf",
            ["a.docx"],
            Clickra.Core.Storage.ClickraSettings.OfficeEngineLibreOffice,
            libreOfficeRemovalPending: false,
            libreOfficePath: "");
        Assert.True(loTools.Contains(Clickra.Shared.ConversionToolKind.LibreOffice),
            "Explicit LibreOffice preference must resolve Word/PPT/Excel jobs to LibreOffice.");
    }

    private static void TestQueueMixedToolSetRequiresAllQuotas()
    {
        var harness = new QueueHarness();
        object ppt1 = harness.Enqueue(CmdPpt2Pdf, TitlePpt1, 1, ToolPowerPoint);

        IReadOnlySet<Clickra.Shared.ConversionToolKind> mixedTools = new HashSet<Clickra.Shared.ConversionToolKind>
        {
            Clickra.Shared.ConversionToolKind.Word,
            Clickra.Shared.ConversionToolKind.PowerPoint,
        };
        object mixedSpec = Activator.CreateInstance(
            harness.SpecType,
            "mixed",
            "Mixed",
            new[] { "a.docx", "b.pptx" },
            new Dictionary<string, object>(),
            null,
            mixedTools,
            null) ?? throw new InvalidOperationException("Failed to create mixed spec.");

        object mixedJob = harness.EnqueueSpec(mixedSpec);
        Assert.Equal(StateQueued, GetEntryState(mixedJob));
        Assert.Equal("EngineBusy", GetEntryWaitReason(mixedJob));

        harness.MarkCompleted(ppt1, true);
        Assert.Equal(StateRunning, GetEntryState(mixedJob));
    }

    private static void TestQueuedJobUsesSnapshottedOutputDirectory()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type specType = asm.GetType(SpecTypeName)!;
        string root = Path.Combine(Path.GetTempPath(), "clickra_queue_snapshot_" + Guid.NewGuid().ToString("N"));
        string dirA = Path.Combine(root, "outA");
        string dirB = Path.Combine(root, "outB");
        string inputPdf = Path.Combine(root, "sample.pdf");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        File.WriteAllBytes(inputPdf, [0x25, 0x50, 0x44, 0x46]);

        var previousPref = Clickra.Core.Modules.Sys.Settings.Application.SettingsController.OutputDirectory;
        try
        {
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.OutputDirectory =
                new Clickra.Core.Modules.Sys.Settings.Application.OutputDirectoryPreference(
                    Clickra.Core.Modules.Sys.Settings.Application.OutputDirectoryKind.Custom, dirA);

            Type sessionType = asm.GetType("Clickra.Desktop.ViewModels.ConversionExecutionSession")!;
            string snapshottedDir = (string)sessionType.GetMethod("ResolveOutputDirectory")!
                .Invoke(null, new object?[] { "", false, inputPdf })!;

            object spec = Activator.CreateInstance(
                specType,
                CmdCompressPdf,
                "Snapshot Test",
                new[] { inputPdf },
                new Dictionary<string, object>(),
                null,
                Clickra.Shared.ConversionToolKind.PdfAndImage,
                snapshottedDir) ?? throw new InvalidOperationException("Failed to create snapshot spec.");

            // Change Settings after enqueueing
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.OutputDirectory =
                new Clickra.Core.Modules.Sys.Settings.Application.OutputDirectoryPreference(
                    Clickra.Core.Modules.Sys.Settings.Application.OutputDirectoryKind.Custom, dirB);

            string? specOutputDir = (string?)specType.GetProperty("OutputDirectory")!.GetValue(spec);
            var controller = new Clickra.Core.Presentation.Convert.ConversionExecutionController();
            var plan = controller.Prepare(CmdCompressPdf, new[] { inputPdf }, outputOverride: specOutputDir);

            Assert.True(plan.Outputs.Count == 1, "Expected 1 planned output.");
            string actualDir = Path.GetDirectoryName(plan.Outputs[0])!;
            Assert.Equal(Path.GetFullPath(dirA), Path.GetFullPath(actualDir));
        }
        finally
        {
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.OutputDirectory = previousPref;
            try
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
            catch (IOException ex)
            {
                Console.Error.WriteLine($"Queue snapshot cleanup skipped: {ex.Message}");
            }
        }
    }
}
