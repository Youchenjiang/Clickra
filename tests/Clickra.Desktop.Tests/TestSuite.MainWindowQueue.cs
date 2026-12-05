using System;
using System.Collections.Generic;
using System.IO;
using Clickra.Core.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Core.Storage;
using Clickra.Desktop.ViewModels;
using Clickra.Shared;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string CmdCompressPdf = "compress-pdf";
    private const string CmdPpt2Pdf = "ppt2pdf";
    private const string TitlePpt1 = "PPT 1";

    public static void RegisterMainWindowQueueTests(TestRunner runner)
    {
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

    private static ConversionJobSpec CreateSpec(
        string cmd,
        string title,
        int fileCount,
        ConversionToolKind toolKind,
        string? outputDir = null)
    {
        var files = new string[fileCount];
        for (int i = 0; i < fileCount; i++) files[i] = $"file_{i + 1}.dat";
        return new ConversionJobSpec(
            cmd,
            title,
            files,
            new Dictionary<string, object>(),
            null,
            toolKind,
            outputDir);
    }

    private static void TestQueueThreePdfsConcurrencyAndAdvance()
    {
        var queue = new ConversionJobQueue();
        var j1 = queue.Enqueue(CreateSpec(CmdCompressPdf, "PDF 1", 2, ConversionToolKind.PdfAndImage));
        var j2 = queue.Enqueue(CreateSpec(CmdCompressPdf, "PDF 2", 2, ConversionToolKind.PdfAndImage));
        var j3 = queue.Enqueue(CreateSpec(CmdCompressPdf, "PDF 3", 2, ConversionToolKind.PdfAndImage));

        Assert.Equal(ConversionJobState.Running, j1.State);
        Assert.Equal(ConversionJobState.Running, j2.State);
        Assert.Equal(ConversionJobState.Queued, j3.State);
        Assert.Equal(ConversionQueueWaitReason.ConcurrencyLimit, j3.WaitReason);

        queue.MarkCompleted(j1.Id, succeeded: true);
        Assert.Equal(ConversionJobState.Completed, j1.State);
        Assert.Equal(ConversionJobState.Running, j3.State);
    }

    private static void TestQueueTwoPptAndOnePdfEngineQuota()
    {
        var queue = new ConversionJobQueue();
        var ppt1 = queue.Enqueue(CreateSpec(CmdPpt2Pdf, TitlePpt1, 2, ConversionToolKind.PowerPoint));
        var ppt2 = queue.Enqueue(CreateSpec(CmdPpt2Pdf, "PPT 2", 2, ConversionToolKind.PowerPoint));
        var pdf1 = queue.Enqueue(CreateSpec(CmdCompressPdf, "PDF 1", 2, ConversionToolKind.PdfAndImage));

        Assert.Equal(ConversionJobState.Running, ppt1.State);
        Assert.Equal(ConversionJobState.Queued, ppt2.State);
        Assert.Equal(ConversionQueueWaitReason.EngineBusy, ppt2.WaitReason);
        Assert.Equal(ConversionToolKind.PowerPoint, ppt2.WaitingEngine);
        Assert.Equal(ConversionJobState.Running, pdf1.State);
    }

    private static void TestQueuePdfSkipsBlockedPpt()
    {
        var queue = new ConversionJobQueue();
        var ppt1 = queue.Enqueue(CreateSpec(CmdPpt2Pdf, TitlePpt1, 2, ConversionToolKind.PowerPoint));
        var ppt2 = queue.Enqueue(CreateSpec(CmdPpt2Pdf, "PPT 2", 2, ConversionToolKind.PowerPoint));
        var pdf1 = queue.Enqueue(CreateSpec(CmdCompressPdf, "PDF 1", 2, ConversionToolKind.PdfAndImage));

        Assert.Equal(ConversionJobState.Running, ppt1.State);
        Assert.Equal(ConversionJobState.Queued, ppt2.State);
        Assert.Equal(ConversionJobState.Running, pdf1.State);
    }

    private static void TestQueuePrioritizeWithAndWithoutCapacity()
    {
        var queue = new ConversionJobQueue();

        // Case A: free slot -> starts immediately
        var freePpt = queue.Enqueue(CreateSpec(CmdPpt2Pdf, "PPT Free", 2, ConversionToolKind.PowerPoint));
        Assert.Equal(ConversionJobState.Running, freePpt.State);
        queue.MarkCompleted(freePpt.Id, succeeded: true);

        // Case B: full capacity -> most recently started running job yields, then resumes from nextFileIndex
        var j1 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 1", 3, ConversionToolKind.PdfAndImage));
        var j2 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 2", 3, ConversionToolKind.PdfAndImage));
        var j3 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 3", 2, ConversionToolKind.PdfAndImage));

        Assert.True(queue.Prioritize(j3.Id), "Prioritize should succeed.");
        Assert.True(j2.PauseForYieldRequested, "Most recently started job (Job 2) must yield.");
        Assert.True(!j1.PauseForYieldRequested, "Older running job (Job 1) stays running.");

        queue.MarkYielded(j2.Id, 1);
        Assert.Equal(ConversionJobState.PausedYielded, j2.State);
        Assert.Equal(ConversionJobState.Running, j3.State);

        queue.MarkCompleted(j3.Id, succeeded: true);
        Assert.Equal(ConversionJobState.Running, j2.State);
        Assert.Equal(1, j2.NextFileIndex);
    }

    private static void TestQueuePrioritizeLastFileCompletes()
    {
        var queue = new ConversionJobQueue();
        queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 1", 2, ConversionToolKind.PdfAndImage));
        var j2 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 2", 2, ConversionToolKind.PdfAndImage));
        var j3 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 3", 2, ConversionToolKind.PdfAndImage));

        queue.Prioritize(j3.Id);
        queue.MarkYielded(j2.Id, 2);

        Assert.Equal(ConversionJobState.Completed, j2.State);
        Assert.Equal(ConversionJobState.Running, j3.State);
    }

    private static void TestQueueRemoveAndStopAdvances()
    {
        var queue = new ConversionJobQueue();
        var j1 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 1", 2, ConversionToolKind.PdfAndImage));
        queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 2", 2, ConversionToolKind.PdfAndImage));
        var j3 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 3", 2, ConversionToolKind.PdfAndImage));
        var j4 = queue.Enqueue(CreateSpec(CmdCompressPdf, "Job 4", 2, ConversionToolKind.PdfAndImage));

        Assert.True(queue.Remove(j3.Id), "Removing queued job must return true.");
        Assert.True(!queue.Remove(j1.Id), "Removing running job must return false.");

        queue.MarkStopped(j1.Id);
        Assert.Equal(ConversionJobState.Completed, j1.State);
        Assert.True(j1.StoppedByUser, "StoppedByUser must be true.");
        Assert.Equal(ConversionJobState.Running, j4.State);
    }

    private static void TestQueueNeedsAttentionFreesQuota()
    {
        var queue = new ConversionJobQueue();
        var ppt1 = queue.Enqueue(CreateSpec(CmdPpt2Pdf, TitlePpt1, 2, ConversionToolKind.PowerPoint));
        var ppt2 = queue.Enqueue(CreateSpec(CmdPpt2Pdf, "PPT 2", 2, ConversionToolKind.PowerPoint));
        Assert.Equal(ConversionJobState.Queued, ppt2.State);

        queue.MarkNeedsAttention(ppt1.Id);
        Assert.Equal(ConversionJobState.NeedsAttention, ppt1.State);
        Assert.Equal(ConversionJobState.Running, ppt2.State);

        queue.MarkCompleted(ppt1.Id, succeeded: true);
        Assert.Equal(ConversionJobState.Completed, ppt1.State);
    }

    private static void TestToolKindResolutionByCommandAndFile()
    {
        Assert.True(ConversionToolKind.PowerPoint ==
            ConvertCommandRegistry.GetToolKindForCommand(CmdPpt2Pdf, "slides.pptx"),
            "ppt2pdf with .pptx must resolve to PowerPoint.");
        Assert.True(ConversionToolKind.Word ==
            ConvertCommandRegistry.GetToolKindForCommand("batch-rename", ".docx"),
            "batch-rename with .docx must resolve to Word.");
        Assert.True(ConversionToolKind.PdfAndImage ==
            ConvertCommandRegistry.GetToolKindForCommand(CmdCompressPdf, "doc.pdf"),
            "compress-pdf with .pdf must resolve to PdfAndImage.");

        var loTools = ConvertCommandRegistry.ResolveEffectiveToolKinds(
            "word2pdf",
            ["a.docx"],
            ClickraSettings.OfficeEngineLibreOffice,
            libreOfficeRemovalPending: false,
            libreOfficePath: "");
        Assert.True(loTools.Contains(ConversionToolKind.LibreOffice),
            "Explicit LibreOffice preference must resolve Word/PPT/Excel jobs to LibreOffice.");
    }

    private static void TestQueueMixedToolSetRequiresAllQuotas()
    {
        var queue = new ConversionJobQueue();
        var ppt1 = queue.Enqueue(CreateSpec(CmdPpt2Pdf, TitlePpt1, 1, ConversionToolKind.PowerPoint));

        IReadOnlySet<ConversionToolKind> mixedTools = new HashSet<ConversionToolKind>
        {
            ConversionToolKind.Word,
            ConversionToolKind.PowerPoint,
        };
        var mixedSpec = new ConversionJobSpec(
            "mixed",
            "Mixed",
            ["a.docx", "b.pptx"],
            new Dictionary<string, object>(),
            null,
            mixedTools,
            null);

        var mixedJob = queue.Enqueue(mixedSpec);
        Assert.Equal(ConversionJobState.Queued, mixedJob.State);
        Assert.Equal(ConversionQueueWaitReason.EngineBusy, mixedJob.WaitReason);

        queue.MarkCompleted(ppt1.Id, succeeded: true);
        Assert.Equal(ConversionJobState.Running, mixedJob.State);
    }

    private static void TestQueuedJobUsesSnapshottedOutputDirectory()
    {
        string root = Path.Combine(Path.GetTempPath(), "clickra_queue_snapshot_" + Guid.NewGuid().ToString("N"));
        string dirA = Path.Combine(root, "outA");
        string dirB = Path.Combine(root, "outB");
        string inputPdf = Path.Combine(root, "sample.pdf");
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        File.WriteAllBytes(inputPdf, [0x25, 0x50, 0x44, 0x46]);

        var previousPref = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(
                OutputDirectoryKind.Custom, dirA);

            var queue = new ConversionJobQueue();
            string snapshottedDir = ConversionExecutionSession.ResolveOutputDirectory("", false, inputPdf);
            var spec = new ConversionJobSpec(
                CmdCompressPdf,
                "Snapshot Test",
                [inputPdf],
                new Dictionary<string, object>(),
                null,
                ConversionToolKind.PdfAndImage,
                snapshottedDir);
            var entry = queue.Enqueue(spec);

            // Change Settings after enqueueing
            SettingsController.OutputDirectory = new OutputDirectoryPreference(
                OutputDirectoryKind.Custom, dirB);

            var controller = new ConversionExecutionController();
            var plan = controller.Prepare(CmdCompressPdf, [inputPdf], outputOverride: entry.Spec.OutputDirectory);

            Assert.True(plan.Outputs.Count == 1, "Expected 1 planned output.");
            string actualDir = Path.GetDirectoryName(plan.Outputs[0])!;
            Assert.Equal(Path.GetFullPath(dirA), Path.GetFullPath(actualDir));
        }
        finally
        {
            SettingsController.OutputDirectory = previousPref;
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
