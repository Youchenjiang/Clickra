using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Shared.Infrastructure;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string OutputNamingReport = "report.pdf";
    private const string OutputNamingReportSecond = "report (2).pdf";
    private const string OutputNamingInput = "report.docx";
    private const string OutputNamingExisting = "existing";
    private const string OutputNamingEnglish = "en-US";

    internal static void RegisterOutputNamingTests(TestRunner runner)
    {
        runner.Run("Output names: two jobs planned for the same file never write to the same name", TestConcurrentJobsKeepBothOutputs);
        runner.Run("Output names: a name reserved by another Clickra process is skipped", TestNameHeldByAnotherProcessIsSkipped);
        runner.Run("Output names: the name is free again after a canceled job", TestCanceledJobReleasesItsName);
        runner.Run("Output names: results and History say which file was renamed and to what", TestRenameIsShownInResultAndHistory);
        runner.Run("Output names: parts named while running are recorded instead of the planned name", TestPartsAreRecordedInHistory);
        runner.Run("Output names: History keeps the real names after pause and resume", TestResumedTaskKeepsFinishedOutputs);
    }

    /// <summary>Writes the job's label to the output it was given, or splits into parts, one file per input.</summary>
    private sealed class OutputNamingUseCase(string label, Action<int, ConversionPlan>? beforeWrite = null) : PerFileConversionUseCaseBase
    {
        public override string Command => "output_naming_test";
        public override bool AcceptsAllFileExtensions => true;
        protected override string UseCaseName => nameof(OutputNamingUseCase);
        protected override string InputRequirementError => "Input required";
        protected override string OutputCountError => "Output count mismatch";
        protected override string UnsupportedInputError(string path) => "Unsupported input";
        protected override string GetOutputFileName(string input) => Path.GetFileNameWithoutExtension(input) + ".pdf";

        protected override Task ExecuteFileAsync(
            int index,
            ConversionPlan plan,
            IConversionInteraction interaction,
            IProgress<ConversionProgress>? progress,
            object? executionState,
            CancellationToken cancellationToken)
        {
            beforeWrite?.Invoke(index, plan);
            cancellationToken.ThrowIfCancellationRequested();
            File.WriteAllText(plan.Outputs[index], label);
            return Task.CompletedTask;
        }
    }

    private sealed class ParkBeforeSecondFile : IConversionExecutionObserver
    {
        public void OnTaskStarted(string taskId)
        {
            // The task id comes from the result in these tests.
        }

        public void OnFileStarting(int fileIndex)
        {
            if (fileIndex == 1) throw new ConversionParkedException("paused", 1);
        }
    }

    private static ConversionResult RunOutputNamingJob(
        OutputNamingUseCase useCase,
        IReadOnlyList<string> inputs,
        string outDir,
        IConversionExecutionObserver? observer = null,
        string? resumedTaskId = null,
        CancellationToken cancellationToken = default)
    {
        ConversionPlan plan = useCase.Plan(new ConversionRequest(
            useCase.Command,
            inputs,
            new Dictionary<string, object> { [ConversionRequest.LanguageOptionKey] = OutputNamingEnglish },
            ExistingTaskId: resumedTaskId,
            OutputOverride: outDir));
        if (resumedTaskId is not null) plan = plan with { ResumeStartIndex = 1 };
        return useCase.ExecuteAsync(plan, CreateNoOpConversionInteraction(), null, observer, cancellationToken).GetAwaiter().GetResult();
    }

    private static string CreateOutputNamingInput(string dir, string name)
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, "input");
        return path;
    }

    private static string FileNamesOf(IEnumerable<string> paths) => string.Join(", ", paths.Select(Path.GetFileName));

    private static HistoryEntry FindTaskRecord(string taskId) =>
        ClickraStorage.GetTask(taskId) ?? throw new InvalidOperationException($"Task record {taskId} is missing.");

    private static void TestConcurrentJobsKeepBothOutputs() =>
        RunWithTempDirectory(dir =>
        {
            string input = CreateOutputNamingInput(dir, OutputNamingInput);
            ConversionResult? inner = null;
            var second = new OutputNamingUseCase("second");
            // The second job plans, runs and finishes after the first has chosen its name but not yet written it.
            var first = new OutputNamingUseCase("first", (_, _) => inner = RunOutputNamingJob(second, [input], dir));

            ConversionResult outer = RunOutputNamingJob(first, [input], dir);

            Assert.Equal(OutputNamingReport, FileNamesOf(outer.Outputs));
            Assert.Equal(OutputNamingReportSecond, FileNamesOf(inner!.Outputs));
            Assert.Equal("first", File.ReadAllText(outer.Outputs[0]));
            Assert.Equal("second", File.ReadAllText(inner.Outputs[0]));
        });

    private static void TestNameHeldByAnotherProcessIsSkipped() =>
        RunWithTempDirectory(dir =>
        {
            string input = CreateOutputNamingInput(dir, OutputNamingInput);
            string lockPath = OutputNameLock.LockPathFor(Path.GetFullPath(Path.Combine(dir, OutputNamingReport)));
            Directory.CreateDirectory(Path.GetDirectoryName(lockPath)!);
            using (new FileStream(lockPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                ConversionResult result = RunOutputNamingJob(new OutputNamingUseCase("x"), [input], dir);
                Assert.Equal(OutputNamingReportSecond, FileNamesOf(result.Outputs));
            }
        });

    private static void TestCanceledJobReleasesItsName() =>
        RunWithTempDirectory(dir =>
        {
            string input = CreateOutputNamingInput(dir, OutputNamingInput);
            using var cancel = new CancellationTokenSource();
            var canceled = new OutputNamingUseCase("canceled", (_, _) => cancel.Cancel());
            Assert.True(
                RunOutputNamingJob(canceled, [input], dir, cancellationToken: cancel.Token).Status == ConversionResultStatus.Canceled,
                "The first job must report that it was canceled.");

            ConversionResult next = RunOutputNamingJob(new OutputNamingUseCase("next"), [input], dir);
            Assert.Equal(OutputNamingReport, FileNamesOf(next.Outputs));
            Assert.Equal(0, next.FileNotices.Count);
        });

    private static void TestRenameIsShownInResultAndHistory() =>
        RunWithTempDirectory(dir =>
        {
            File.WriteAllText(Path.Combine(dir, OutputNamingReport), OutputNamingExisting);
            string[] inputs =
            [
                CreateOutputNamingInput(dir, OutputNamingInput),
                CreateOutputNamingInput(dir, "photo.jpg"),
                CreateOutputNamingInput(dir, "PHOTO.webp"),
                CreateOutputNamingInput(dir, "source.pdf"),
            ];

            ConversionResult result = RunOutputNamingJob(new OutputNamingUseCase("new"), inputs, dir);

            Assert.Equal("report (2).pdf, photo.pdf, PHOTO (2).pdf, source (2).pdf", FileNamesOf(result.Outputs));
            Assert.Equal(OutputNamingExisting, File.ReadAllText(Path.Combine(dir, OutputNamingReport)));
            Assert.Equal("report.docx, PHOTO.webp, source.pdf", FileNamesOf(result.FileNotices.Select(notice => notice.Path)));
            string[] expected =
            [
                RenameNotice("core_output_name_exists", OutputNamingReport, OutputNamingReportSecond),
                RenameNotice("error_image_output_collision", "PHOTO.pdf", "PHOTO (2).pdf"),
                RenameNotice("error_image_output_overwrites_input", "source.pdf", "source (2).pdf"),
            ];
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], result.FileNotices[i].Message);

            HistoryEntry record = FindTaskRecord(result.TaskId);
            Assert.Equal(string.Join(";", result.Outputs), record.OutputPath);
            Assert.Equal(string.Join("; ", expected), record.ErrorMessage);
        });

    private static string RenameNotice(string reasonKey, string desiredName, string finalName) =>
        Localization.Format(
            "core_output_renamed_to",
            OutputNamingEnglish,
            ("reason", Localization.Format(reasonKey, OutputNamingEnglish, ("name", desiredName))),
            ("names", finalName));

    private static void TestPartsAreRecordedInHistory() =>
        RunWithTempDirectory(dir =>
        {
            string input = CreateTempPdf(dir, "input.pdf", 5);
            File.WriteAllText(Path.Combine(dir, "input_page_002.pdf"), OutputNamingExisting);
            ConversionPlan plan = ConversionExecutionService.Plan(
                SplitPdfUseCase.CommandName,
                [input],
                new Dictionary<string, object> { [SplitPdfUseCase.PagesOptionKey] = "all" },
                outputOverride: dir);

            ConversionResult result = ConversionExecutionService.Execute(plan);

            Assert.Equal(5, result.Outputs.Count);
            Assert.True(result.Outputs.All(File.Exists), "Every recorded part must exist.");
            Assert.Equal("input_page_002 (2).pdf", Path.GetFileName(result.Outputs[1]));
            Assert.Equal(1, result.FileNotices.Count);
            Assert.Equal(string.Join(";", result.Outputs), FindTaskRecord(result.TaskId).OutputPath);
        });

    private static void TestResumedTaskKeepsFinishedOutputs() =>
        RunWithTempDirectory(dir =>
        {
            File.WriteAllText(Path.Combine(dir, "a.pdf"), OutputNamingExisting);
            string[] inputs = [CreateOutputNamingInput(dir, "a.docx"), CreateOutputNamingInput(dir, "b.docx")];

            ConversionResult paused = RunOutputNamingJob(new OutputNamingUseCase("x"), inputs, dir, new ParkBeforeSecondFile());
            Assert.True(paused.Status == ConversionResultStatus.Parked, "The job must pause before the second file.");
            Assert.Equal("a (2).pdf", Path.GetFileName(FindTaskRecord(paused.TaskId).OutputPath));

            Assert.True(ClickraStorage.ClaimParkedTaskForResume(paused.TaskId) is not null, "The paused task must be resumable.");
            ConversionResult resumed = RunOutputNamingJob(new OutputNamingUseCase("x"), inputs, dir, resumedTaskId: paused.TaskId);

            Assert.True(resumed.Status == ConversionResultStatus.Succeeded, "The resumed job must finish.");
            string[] recorded = FindTaskRecord(resumed.TaskId).OutputPath.Split(';');
            Assert.Equal("a (2).pdf, b.pdf", FileNamesOf(recorded));
            Assert.True(recorded.All(File.Exists), "History must only list files that exist.");
            Assert.Equal(inputs[0], resumed.FileNotices.Single().Path);
        });
}
