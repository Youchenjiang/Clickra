using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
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

    private static object CreateSpec(Assembly asm, string cmd, string title, int fileCount, string toolKindName)
    {
        Clickra.Shared.ConversionToolKind toolKind = Enum.Parse<Clickra.Shared.ConversionToolKind>(toolKindName);
        var files = new string[fileCount];
        for (int i = 0; i < fileCount; i++) files[i] = $"file_{i + 1}.dat";
        Type specType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobSpec")!;
        return Activator.CreateInstance(
            specType,
            cmd,
            title,
            files,
            new Dictionary<string, object>(),
            null,
            toolKind,
            null)!;
    }

    private static string GetEntryState(object entry) =>
        entry.GetType().GetProperty("State")!.GetValue(entry)!.ToString()!;

    private static string GetEntryWaitReason(object entry) =>
        entry.GetType().GetProperty("WaitReason")!.GetValue(entry)!.ToString()!;

    private static Guid GetEntryId(object entry) =>
        (Guid)entry.GetType().GetProperty("Id")!.GetValue(entry)!;

    private static void TestQueueThreePdfsConcurrencyAndAdvance()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;

        object j1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "PDF 1", 2, "PdfAndImage") })!;
        object j2 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "PDF 2", 2, "PdfAndImage") })!;
        object j3 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "PDF 3", 2, "PdfAndImage") })!;

        Assert.Equal("Running", GetEntryState(j1));
        Assert.Equal("Running", GetEntryState(j2));
        Assert.Equal("Queued", GetEntryState(j3));
        Assert.Equal("ConcurrencyLimit", GetEntryWaitReason(j3));

        queueType.GetMethod("MarkCompleted")!.Invoke(queue, new object[] { GetEntryId(j1), true });
        Assert.Equal("Completed", GetEntryState(j1));
        Assert.Equal("Running", GetEntryState(j3));
    }

    private static void TestQueueTwoPptAndOnePdfEngineQuota()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;

        object ppt1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT 1", 2, "PowerPoint") })!;
        object ppt2 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT 2", 2, "PowerPoint") })!;
        object pdf1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "PDF 1", 2, "PdfAndImage") })!;

        Assert.Equal("Running", GetEntryState(ppt1));
        Assert.Equal("Queued", GetEntryState(ppt2));
        Assert.Equal("EngineBusy", GetEntryWaitReason(ppt2));
        Assert.Equal("PowerPoint", ppt2.GetType().GetProperty("WaitingEngine")!.GetValue(ppt2)!.ToString()!);
        Assert.Equal("Running", GetEntryState(pdf1));
    }

    private static void TestQueuePdfSkipsBlockedPpt()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;

        object ppt1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT 1", 2, "PowerPoint") })!;
        object ppt2 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT 2", 2, "PowerPoint") })!;
        object pdf1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "PDF 1", 2, "PdfAndImage") })!;

        Assert.Equal("Running", GetEntryState(ppt1));
        Assert.Equal("Queued", GetEntryState(ppt2));
        Assert.Equal("Running", GetEntryState(pdf1));
    }

    private static void TestQueuePrioritizeWithAndWithoutCapacity()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;
        MethodInfo prioritize = queueType.GetMethod("Prioritize")!;

        // Case A: free slot -> starts immediately
        object freePpt = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT Free", 2, "PowerPoint") })!;
        Assert.Equal("Running", GetEntryState(freePpt));
        queueType.GetMethod("MarkCompleted")!.Invoke(queue, new object[] { GetEntryId(freePpt), true });

        // Case B: full capacity -> most recently started running job yields, then resumes from nextFileIndex
        object j1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 1", 3, "PdfAndImage") })!;
        object j2 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 2", 3, "PdfAndImage") })!;
        object j3 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 3", 2, "PdfAndImage") })!;

        Assert.True((bool)prioritize.Invoke(queue, new object[] { GetEntryId(j3) })!, "Prioritize should succeed.");
        Assert.True((bool)j2.GetType().GetProperty("PauseForYieldRequested")!.GetValue(j2)!, "Most recently started job (Job 2) must yield.");
        Assert.True(!(bool)j1.GetType().GetProperty("PauseForYieldRequested")!.GetValue(j1)!, "Older running job (Job 1) stays running.");

        queueType.GetMethod("MarkYielded")!.Invoke(queue, new object[] { GetEntryId(j2), 1 });
        Assert.Equal("PausedYielded", GetEntryState(j2));
        Assert.Equal("Running", GetEntryState(j3));

        queueType.GetMethod("MarkCompleted")!.Invoke(queue, new object[] { GetEntryId(j3), true });
        Assert.Equal("Running", GetEntryState(j2));
        Assert.Equal(1, (int)j2.GetType().GetProperty("NextFileIndex")!.GetValue(j2)!);
    }

    private static void TestQueuePrioritizeLastFileCompletes()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;

        enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 1", 2, "PdfAndImage") });
        object j2 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 2", 2, "PdfAndImage") })!;
        object j3 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 3", 2, "PdfAndImage") })!;

        queueType.GetMethod("Prioritize")!.Invoke(queue, new object[] { GetEntryId(j3) });
        queueType.GetMethod("MarkYielded")!.Invoke(queue, new object[] { GetEntryId(j2), 2 });

        Assert.Equal("Completed", GetEntryState(j2));
        Assert.Equal("Running", GetEntryState(j3));
    }

    private static void TestQueueRemoveAndStopAdvances()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;

        object j1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 1", 2, "PdfAndImage") })!;
        enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 2", 2, "PdfAndImage") });
        object j3 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 3", 2, "PdfAndImage") })!;
        object j4 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "compress-pdf", "Job 4", 2, "PdfAndImage") })!;

        Assert.True((bool)queueType.GetMethod("Remove")!.Invoke(queue, new object[] { GetEntryId(j3) })!, "Removing queued job must return true.");
        Assert.True(!(bool)queueType.GetMethod("Remove")!.Invoke(queue, new object[] { GetEntryId(j1) })!, "Removing running job must return false.");

        queueType.GetMethod("MarkStopped")!.Invoke(queue, new object[] { GetEntryId(j1) });
        Assert.Equal("Completed", GetEntryState(j1));
        Assert.True((bool)j1.GetType().GetProperty("StoppedByUser")!.GetValue(j1)!, "StoppedByUser must be true.");
        Assert.Equal("Running", GetEntryState(j4));
    }

    private static void TestQueueNeedsAttentionFreesQuota()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;

        object ppt1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT 1", 2, "PowerPoint") })!;
        object ppt2 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT 2", 2, "PowerPoint") })!;
        Assert.Equal("Queued", GetEntryState(ppt2));

        queueType.GetMethod("MarkNeedsAttention")!.Invoke(queue, new object[] { GetEntryId(ppt1) });
        Assert.Equal("NeedsAttention", GetEntryState(ppt1));
        Assert.Equal("Running", GetEntryState(ppt2));
    }

    private static void TestToolKindResolutionByCommandAndFile()
    {
        Assert.True(Clickra.Shared.ConversionToolKind.PowerPoint ==
            Clickra.Core.Application.ConvertCommandRegistry.GetToolKindForCommand("ppt2pdf", "slides.pptx"),
            "ppt2pdf with .pptx must resolve to PowerPoint.");
        Assert.True(Clickra.Shared.ConversionToolKind.Word ==
            Clickra.Core.Application.ConvertCommandRegistry.GetToolKindForCommand("batch-rename", ".docx"),
            "batch-rename with .docx must resolve to Word.");
        Assert.True(Clickra.Shared.ConversionToolKind.PdfAndImage ==
            Clickra.Core.Application.ConvertCommandRegistry.GetToolKindForCommand("compress-pdf", "doc.pdf"),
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
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type queueType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobQueue")!;
        object queue = Activator.CreateInstance(queueType)!;
        MethodInfo enqueue = queueType.GetMethod("Enqueue")!;

        object ppt1 = enqueue.Invoke(queue, new[] { CreateSpec(asm, "ppt2pdf", "PPT 1", 1, "PowerPoint") })!;

        Type specType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobSpec")!;
        IReadOnlySet<Clickra.Shared.ConversionToolKind> mixedTools = new HashSet<Clickra.Shared.ConversionToolKind>
        {
            Clickra.Shared.ConversionToolKind.Word,
            Clickra.Shared.ConversionToolKind.PowerPoint,
        };
        object mixedSpec = Activator.CreateInstance(
            specType,
            "mixed",
            "Mixed",
            new[] { "a.docx", "b.pptx" },
            new Dictionary<string, object>(),
            null,
            mixedTools,
            null)!;

        object mixedJob = enqueue.Invoke(queue, new[] { mixedSpec })!;
        Assert.Equal("Queued", GetEntryState(mixedJob));
        Assert.Equal("EngineBusy", GetEntryWaitReason(mixedJob));

        queueType.GetMethod("MarkCompleted")!.Invoke(queue, new object[] { GetEntryId(ppt1), true });
        Assert.Equal("Running", GetEntryState(mixedJob));
    }

    private static void TestQueuedJobUsesSnapshottedOutputDirectory()
    {
        Assembly asm = LoadDesktopAssemblyForQueueTests();
        Type specType = asm.GetType("Clickra.Desktop.ViewModels.ConversionJobSpec")!;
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
                "compress-pdf",
                "Snapshot Test",
                new[] { inputPdf },
                new Dictionary<string, object>(),
                null,
                Clickra.Shared.ConversionToolKind.PdfAndImage,
                snapshottedDir)!;

            // Change Settings after enqueueing
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.OutputDirectory =
                new Clickra.Core.Modules.Sys.Settings.Application.OutputDirectoryPreference(
                    Clickra.Core.Modules.Sys.Settings.Application.OutputDirectoryKind.Custom, dirB);

            string? specOutputDir = (string?)specType.GetProperty("OutputDirectory")!.GetValue(spec);
            var controller = new Clickra.Core.Presentation.Convert.ConversionExecutionController();
            var plan = controller.Prepare("compress-pdf", new[] { inputPdf }, outputOverride: specOutputDir);

            Assert.True(plan.Outputs.Count == 1, "Expected 1 planned output.");
            string actualDir = Path.GetDirectoryName(plan.Outputs[0])!;
            Assert.Equal(Path.GetFullPath(dirA), Path.GetFullPath(actualDir));
        }
        finally
        {
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.OutputDirectory = previousPref;
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
