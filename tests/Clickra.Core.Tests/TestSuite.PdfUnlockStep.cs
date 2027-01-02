using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Storage;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private const string SampleUnlockValue = "sample-unlock";
    private const string TraditionalChineseLocale = "zh-TW";
    private const string MergePrefix1 = "merge1";
    private const string MergePrefix2 = "merge2";
    private const string MergeTestDirPrefix = "merge-test";

    public static void RegisterPdfUnlockStepTests(TestRunner runner)
    {
        runner.Run("PdfUnlockStep: unencrypted PDF returns original path", TestPdfUnlockStepUnencrypted);
        runner.Run("PdfUnlockStep: restricted PDF unlocks without asking password", TestPdfUnlockStepRestricted);
        runner.Run("PdfUnlockStep: known password unlocks without prompt", TestPdfUnlockStepKnownPassword);
        runner.Run("PdfUnlockStep: wrong password prompts with retry flag and remembers password", TestPdfUnlockStepPromptAndRetry);
        runner.Run("PdfUnlockStep: cancel throws OperationCanceledException and leaves no temp file", TestPdfUnlockStepCancel);
        runner.Run("PdfUnlockStep: preserves PDF outlines when unlocking", TestPdfUnlockStepPreservesOutlines);
        runner.Run("PdfUnlockStep: cleans residual unlock files older than one day", TestPdfUnlockStepResidualPruning);
        runner.Run("ConversionPasswordCache: deduplicates and preserves insertion order", TestConversionPasswordCacheOrder);
        runner.Run("PasswordPromptResult: validates status and factory methods", TestPasswordPromptResultProperties);
        runner.Run("DelegateConversionInteraction: defaults to Skip when prompt is absent", TestDelegateConversionInteractionDefaultsToSkip);
        runner.Run("PerFileConversionUseCaseBase: supports skip and reports SkippedFiles", TestPerFileConversionUseCaseBaseSkipSupport);
        runner.Run("PerFileConversionUseCaseBase: fails when all files are skipped", TestPerFileConversionUseCaseBaseAllSkipped);
        runner.Run("PdfUnlockValidator: rejects corrupt or encrypted output and deletes file", TestPdfUnlockValidatorRejectsCorruptOutput);
        runner.Run("PdfUnlockStep: unreadable inline-Encrypt PDF fails without leaving output or temp files across workflows", TestInlineEncryptUnreadablePdfFailsCleanly);
        runner.Run("PdfUnlockStep: PdfPig fallback with bookmarks emits notice, history reason, and INFO log", TestPdfPigFallbackNoticeWithBookmarks);
        runner.Run("PdfUnlockStep: PdfPig fallback without bookmarks emits no notice and INFO log", TestPdfPigFallbackNoNoticeWithoutBookmarks);
        runner.Run("PdfUnlockStep: normal PDFsharp unlock with bookmarks emits no fallback notice", TestNormalUnlockNoFallbackNoticeWithBookmarks);
        runner.Run("MergePdf: unlocks password-protected file and merges all", TestMergePdfUnlockSuccess);
        runner.Run("MergePdf: skips password-protected file and merges remaining files", TestMergePdfUnlockSkip);
        runner.Run("MergePdf: cancel stops merge and produces no output", TestMergePdfUnlockCancel);
        runner.Run("MergePdf: produces no output when less than two files remain", TestMergePdfUnlockLessThanTwoFilesRemaining);
        runner.Run("SplitPdf: unlocks password-protected file and splits", TestSplitPdfUnlockSuccessAndSkip);
        runner.Run("PdfToImage: unlocks password-protected file and converts", TestPdfToImageUnlockSuccessAndSkip);
        runner.Run("SplitPdf: names the parts of a password-protected file after that file", () =>
            AssertUnlockedOutputsKeepSourceName(
                new Clickra.Core.Modules.Pdf.Split.Application.SplitPdfUseCase(),
                Clickra.Core.Modules.Pdf.Split.Application.SplitPdfUseCase.CommandName,
                new Dictionary<string, object> { ["pages"] = "all" },
                "_page_001.pdf"));
        runner.Run("PdfToImage: names the images of a password-protected file after that file", () =>
            AssertUnlockedOutputsKeepSourceName(
                new Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageUseCase(),
                Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageUseCase.CommandName,
                new Dictionary<string, object> { ["format"] = "jpg" },
                ".jpg"));
        runner.Run("DecryptPdf: skips unencrypted files and decrypts protected files", TestDecryptPdfMixedWithUnencrypted);
        runner.Run("DecryptPdf: fails when all files are unencrypted", TestDecryptPdfAllUnencrypted);
        runner.Run("DecryptPdf: says that a file is missing", TestDecryptPdfMissingFile);
        runner.Run("PdfUnlockStep: two files with same password ask only once", TestSamePasswordAcrossTwoFilesAskedOnce);
        runner.Run("UseCase: same instance does not leak password cache across batches", TestSameUseCaseInstanceDoesNotShareCacheAcrossExecutions);
        runner.Run("CompressPdf: unlocks, skips, and cancels in 3-file batch", TestCompressPdfUnlockBatch);
        runner.Run("TranslatePdf: unlocks, skips, and cancels in 3-file batch", TestTranslatePdfUnlockBatch);
        runner.Run("PrintPdf: unlocks, skips, and cancels in 3-file batch", TestPrintPdfUnlockBatch);
    }

    private static void TestPdfUnlockStepUnencrypted()
    {
        string path = CreateTestPdf("unencrypted", null);
        try
        {
            var interaction = new MockPasswordInteraction();
            using var result = PdfUnlockStep.UnlockAsync(0, path, interaction).GetAwaiter().GetResult();

            Assert.True(result.Status == PdfUnlockStatus.NotEncrypted, "Expected NotEncrypted status.");
            Assert.Equal(path, result.EffectivePath);
            Assert.False(result.WasEncrypted, "Expected not encrypted.");
            Assert.False(result.HadOpenPassword, "Expected no open password.");
            Assert.False(result.IsTempFile, "Expected not a temp file.");
            Assert.Equal(0L, (long)interaction.CallCount);
        }
        finally
        {
            TryDeleteDecryptFixture(path);
        }
    }

    private static void TestPdfUnlockStepRestricted()
    {
        string path = CreateTestRestrictedPdf("restricted");
        string? tempPath = null;
        try
        {
            var interaction = new MockPasswordInteraction();
            using (var result = PdfUnlockStep.UnlockAsync(0, path, interaction).GetAwaiter().GetResult())
            {
                tempPath = result.EffectivePath;
                Assert.True(result.Status == PdfUnlockStatus.Success, "Expected Success status.");
                Assert.True(result.WasEncrypted, "Expected was encrypted.");
                Assert.False(result.HadOpenPassword, "Expected no open password.");
                Assert.True(result.IsTempFile, "Expected is temp file.");
                Assert.True(!string.Equals(path, tempPath, StringComparison.Ordinal), "Temp path must differ from original.");
                Assert.True(File.Exists(tempPath), "Temp file must exist while active.");
                Assert.Equal(0L, (long)interaction.CallCount);

                using var doc = PdfReader.Open(tempPath, PdfDocumentOpenMode.Import);
                Assert.Equal(1L, (long)doc.PageCount);
                Assert.True(doc.SecurityHandler == null || doc.SecurityHandler.Elements.Count == 0, "Decrypted doc must have no security handler.");
            }

            Assert.False(File.Exists(tempPath), "Temp file must be deleted upon disposal.");
        }
        finally
        {
            TryDeleteDecryptFixture(path);
            if (tempPath != null) TryDeleteDecryptFixture(tempPath);
        }
    }

    private static void TestPdfUnlockStepKnownPassword()
    {
        const string password = "known-password-123";
        string path = CreateTestPdf("locked", password);
        string? tempPath = null;
        try
        {
            var interaction = new MockPasswordInteraction();
            var known = new List<string> { "wrong-pass", password };

            using (var result = PdfUnlockStep.UnlockAsync(0, path, interaction, known).GetAwaiter().GetResult())
            {
                tempPath = result.EffectivePath;
                Assert.True(result.Status == PdfUnlockStatus.Success, "Expected Success status.");
                Assert.True(result.WasEncrypted, "Expected was encrypted.");
                Assert.True(result.HadOpenPassword, "Expected had open password.");
                Assert.True(result.IsTempFile, "Expected is temp file.");
                Assert.True(File.Exists(tempPath), "Temp file must exist.");
                Assert.Equal(0L, (long)interaction.CallCount);
            }

            Assert.False(File.Exists(tempPath), "Temp file must be deleted upon disposal.");
        }
        finally
        {
            TryDeleteDecryptFixture(path);
            if (tempPath != null) TryDeleteDecryptFixture(tempPath);
        }
    }

    private static void TestPdfUnlockStepPromptAndRetry()
    {
        const string password = "user-entered-password";
        string path = CreateTestPdf("prompt", password);
        string? tempPath = null;
        try
        {
            var interaction = new MockPasswordInteraction("wrong-1", password);
            var known = new List<string>();

            using (var result = PdfUnlockStep.UnlockAsync(0, path, interaction, known).GetAwaiter().GetResult())
            {
                tempPath = result.EffectivePath;
                Assert.True(result.Status == PdfUnlockStatus.Success, "Expected Success status.");
                Assert.True(result.WasEncrypted, "Expected was encrypted.");
                Assert.True(result.HadOpenPassword, "Expected had open password.");
                Assert.True(result.IsTempFile, "Expected is temp file.");
                Assert.True(File.Exists(tempPath), "Temp file must exist.");

                Assert.Equal(2L, (long)interaction.CallCount);
                Assert.False(interaction.RetryFlags[0], "First prompt must have isRetry=false.");
                Assert.True(interaction.RetryFlags[1], "Second prompt must have isRetry=true.");
                Assert.True(known.Contains(password), "Successfully used password must be added to known list.");
            }

            Assert.False(File.Exists(tempPath), "Temp file must be deleted upon disposal.");
        }
        finally
        {
            TryDeleteDecryptFixture(path);
            if (tempPath != null) TryDeleteDecryptFixture(tempPath);
        }
    }

    private static void TestPdfUnlockStepCancel()
    {
        string path = CreateTestPdf("cancel", SampleUnlockValue);
        try
        {
            var interaction = new MockPasswordInteraction((string?)null);
            Assert.Throws<OperationCanceledException>(
                () => PdfUnlockStep.UnlockAsync(0, path, interaction).GetAwaiter().GetResult());
        }
        finally
        {
            TryDeleteDecryptFixture(path);
        }
    }

    private static void TestPdfUnlockStepResidualPruning()
    {
        Directory.CreateDirectory(StorageRuntime.UnlockTempDirectory);
        string oldFile = Path.Combine(StorageRuntime.UnlockTempDirectory, $"{Guid.NewGuid():N}.pdf");
        string newFile = Path.Combine(StorageRuntime.UnlockTempDirectory, $"{Guid.NewGuid():N}.pdf");

        try
        {
            File.WriteAllText(oldFile, "%PDF-1.4 dummy");
            File.WriteAllText(newFile, "%PDF-1.4 dummy");

            File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(newFile, DateTime.UtcNow);

            TaskPruningCoordinator.Prune();

            Assert.False(File.Exists(oldFile), "Files older than 1 day in unlock/ must be pruned.");
            Assert.True(File.Exists(newFile), "Recent files in unlock/ must not be pruned.");
        }
        finally
        {
            TryDeleteDecryptFixture(oldFile);
            TryDeleteDecryptFixture(newFile);
        }
    }

    private static string CreateTestPdf(string name, string? password)
    {
        string path = Path.Combine(Path.GetTempPath(), $"clickra-unlock-{name}-{Guid.NewGuid():N}.pdf");
        using var doc = new PdfDocument();
        doc.AddPage();
        if (password != null)
        {
            doc.SecuritySettings.UserPassword = password;
            doc.SecuritySettings.OwnerPassword = $"{password}-owner";
        }
        doc.Save(path);
        return path;
    }

    private static string CreateTestRestrictedPdf(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), $"clickra-unlock-{name}-{Guid.NewGuid():N}.pdf");
        using var doc = new PdfDocument();
        doc.AddPage();
        doc.SecuritySettings.OwnerPassword = "owner-only-restrict";
        doc.SecuritySettings.PermitPrint = false;
        doc.SecuritySettings.PermitExtractContent = false;
        doc.Save(path);
        return path;
    }

    private sealed class MockPasswordInteraction : IConversionInteraction
    {
        private readonly Queue<PasswordPromptResult> _responses;

        public MockPasswordInteraction()
        {
            _responses = new Queue<PasswordPromptResult>();
        }

        public MockPasswordInteraction(params string?[] responses)
        {
            _responses = new Queue<PasswordPromptResult>(responses.Select(r =>
                r == null ? PasswordPromptResult.Cancel : PasswordPromptResult.FromPassword(r)));
        }

        public MockPasswordInteraction(params PasswordPromptResult[] responses)
        {
            _responses = new Queue<PasswordPromptResult>(responses);
        }

        public int CallCount { get; private set; }
        public List<bool> RetryFlags { get; } = new();

        public Task<string?> RequestPasswordAsync(int fileIndex, string inputPath, bool isRetry, CancellationToken cancellationToken)
        {
            CallCount++;
            RetryFlags.Add(isRetry);
            if (_responses.Count == 0) return Task.FromResult<string?>(null);
            var res = _responses.Dequeue();
            return Task.FromResult(res.Password);
        }

        public Task<PasswordPromptResult> RequestPasswordResultAsync(int fileIndex, string inputPath, bool isRetry, CancellationToken cancellationToken)
        {
            CallCount++;
            RetryFlags.Add(isRetry);
            if (_responses.Count == 0) return Task.FromResult(PasswordPromptResult.Cancel);
            return Task.FromResult(_responses.Dequeue());
        }

        public Task<string?> RequestSplitPagesAsync(int fileIndex, string inputPath, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(null);

        public Task<IReadOnlyDictionary<string, object>?> RequestMarkdownOptionsAsync(string command, IReadOnlyList<string> inputFiles, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, object>?>(null);
    }

    private static void TestConversionPasswordCacheOrder()
    {
        var cache = new ConversionPasswordCache();
        cache.Add("pass1");
        cache.Add("pass2");
        cache.Add("pass1");
        cache.Add("");

        var snapshot = cache.GetSnapshot();
        Assert.Equal(2L, (long)snapshot.Count);
        Assert.Equal("pass1", snapshot[0]);
        Assert.Equal("pass2", snapshot[1]);
    }

    private static void TestPasswordPromptResultProperties()
    {
        var pwd = PasswordPromptResult.FromPassword("secret");
        Assert.True(pwd.IsPassword, "Expected IsPassword");
        Assert.Equal("secret", pwd.Password ?? "");

        var skip = PasswordPromptResult.Skip;
        Assert.True(skip.IsSkip, "Expected IsSkip");

        var cancel = PasswordPromptResult.Cancel;
        Assert.True(cancel.IsCancel, "Expected IsCancel");
    }

    private static void TestDelegateConversionInteractionDefaultsToSkip()
    {
        var interaction = new DelegateConversionInteraction(
            password: null,
            splitPages: (_, _, _) => Task.FromResult<string?>(null),
            markdownOptions: (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));

        var skip = interaction.RequestPasswordResultAsync(0, "a.pdf", false, CancellationToken.None).GetAwaiter().GetResult();
        Assert.True(skip.IsSkip, "When no password prompt is configured, RequestPasswordResultAsync must default to Skip.");

        var withPwd = new DelegateConversionInteraction(
            password: (_, _, _, _) => Task.FromResult<string?>("entered-pwd"),
            splitPages: (_, _, _) => Task.FromResult<string?>(null),
            markdownOptions: (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));

        var pwdRes = withPwd.RequestPasswordResultAsync(0, "a.pdf", false, CancellationToken.None).GetAwaiter().GetResult();
        Assert.True(pwdRes.IsPassword, "Legacy string password must map to Password result.");
        Assert.Equal("entered-pwd", pwdRes.Password ?? "");

        var withCancel = new DelegateConversionInteraction(
            password: (_, _, _, _) => Task.FromResult<string?>(null),
            splitPages: (_, _, _) => Task.FromResult<string?>(null),
            markdownOptions: (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));

        var cancelRes = withCancel.RequestPasswordResultAsync(0, "a.pdf", false, CancellationToken.None).GetAwaiter().GetResult();
        Assert.True(cancelRes.IsCancel, "Legacy null password must map to Cancel result.");
    }

    private static void TestPerFileConversionUseCaseBaseSkipSupport()
    {
        var useCase = new MockPerFileUseCase(index =>
        {
            if (index == 0)
                throw new ConversionFileSkippedException(ConversionSkipReason.NeedsPassword);
        });

        var plan = useCase.Plan(new ConversionRequest(
            "mock_per_file",
            new[] { "file0.pdf", "file1.pdf" }));

        var interaction = new MockPasswordInteraction();
        var result = useCase.ExecuteAsync(plan, interaction, progress: null).GetAwaiter().GetResult();

        Assert.True(result.Status == ConversionResultStatus.Succeeded, "Partial skips must result in Succeeded overall.");
        Assert.Equal(1L, (long)result.SkippedFiles.Count);
        Assert.Equal("file0.pdf", result.SkippedFiles[0].Path);
        Assert.True(result.SkippedFiles[0].Reason == ConversionSkipReason.NeedsPassword, "Expected NeedsPassword reason.");
        Assert.Equal(1L, (long)result.Outputs.Count);
        Assert.Equal("file1.pdf.out", result.Outputs[0]);
    }

    private static void TestPerFileConversionUseCaseBaseAllSkipped()
    {
        var useCase = new MockPerFileUseCase(_ =>
            throw new ConversionFileSkippedException(ConversionSkipReason.NeedsPassword));

        var plan = useCase.Plan(new ConversionRequest(
            "mock_per_file",
            new[] { "file0.pdf", "file1.pdf" }));

        var interaction = new MockPasswordInteraction();
        var result = useCase.ExecuteAsync(plan, interaction, progress: null).GetAwaiter().GetResult();

        Assert.True(result.Status == ConversionResultStatus.Failed, "All files skipped must result in Failed.");
        Assert.True(result.Error?.Contains("每個檔案都要密碼", StringComparison.Ordinal) == true,
            $"Expected all files skipped error message, got: {result.Error}");
        Assert.Equal(2L, (long)result.SkippedFiles.Count);
    }

    private sealed class MockPerFileUseCase(Action<int>? onExecuteFile = null) : PerFileConversionUseCaseBase
    {
        public override string Command => "mock_per_file";
        protected override string UseCaseName => "Mock Per File";
        protected override string InputRequirementError => "Input required";
        protected override string OutputCountError => "Output count mismatch";
        protected override string UnsupportedInputError(string path) => "Unsupported input";
        public override bool AcceptsAllFileExtensions => true;

        protected override string GetOutputFileName(string input) => Path.GetFileName(input) + ".out";

        public override ConversionPlan Plan(ConversionRequest request)
        {
            var outputs = request.InputFiles.Select(f => f + ".out").ToArray();
            return new ConversionPlan(
                request.Command,
                request.InputFiles,
                outputs,
                Capabilities,
                request.Options ?? new Dictionary<string, object>());
        }

        protected override Task ExecuteFileAsync(
            int index,
            ConversionPlan plan,
            IConversionInteraction interaction,
            IProgress<ConversionProgress>? progress,
            object? executionState,
            CancellationToken cancellationToken)
        {
            onExecuteFile?.Invoke(index);
            return Task.CompletedTask;
        }
    }

    private static void RunWithTempFilesAndOutDir(
        string outDirPrefix,
        Func<string[]> createInputs,
        Action<string[], string> testAction)
    {
        string[] inputs = createInputs();
        string outDir = Path.Combine(Path.GetTempPath(), $"clickra-{outDirPrefix}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outDir);
        try
        {
            testAction(inputs, outDir);
        }
        finally
        {
            foreach (string input in inputs)
            {
                TryDeleteDecryptFixture(input);
            }
            if (Directory.Exists(outDir))
            {
                try { Directory.Delete(outDir, true); }
                catch { /* Best-effort test output directory cleanup */ }
            }
        }
    }

    private static ConversionPlan CreateUnlockTestPlan(
        IConversionUseCase useCase,
        string command,
        IReadOnlyList<string> inputs,
        string outDir,
        Dictionary<string, object>? options = null) =>
        useCase.Plan(new ConversionRequest(command, inputs, options, null, outDir, false, false));

    private static void TestMergePdfUnlockSuccess() =>
        RunWithTempFilesAndOutDir(
            MergeTestDirPrefix,
            () => [CreateTestPdf(MergePrefix1, null), CreateTestPdf(MergePrefix2, SampleUnlockValue), CreateTestPdf("merge3", null)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(SampleUnlockValue), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, "Merge must succeed when password is provided.");
                Assert.True(File.Exists(plan.Outputs[0]), "Merged output must exist.");
                using var doc = PdfReader.Open(plan.Outputs[0], PdfDocumentOpenMode.Import);
                Assert.Equal(3L, (long)doc.PageCount);
                Assert.Equal(0L, (long)result.SkippedFiles.Count);
            });

    private static void TestMergePdfUnlockSkip() =>
        RunWithTempFilesAndOutDir(
            MergeTestDirPrefix,
            () => [CreateTestPdf(MergePrefix1, null), CreateTestPdf(MergePrefix2, SampleUnlockValue), CreateTestPdf("merge3", null)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(PasswordPromptResult.Skip), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, "Merge must succeed when skipping a file if at least 2 remain.");
                Assert.True(File.Exists(plan.Outputs[0]), "Merged output must exist.");
                using var doc = PdfReader.Open(plan.Outputs[0], PdfDocumentOpenMode.Import);
                Assert.Equal(2L, (long)doc.PageCount);
                Assert.Equal(1L, (long)result.SkippedFiles.Count);
                Assert.Equal(files[1], result.SkippedFiles[0].Path);
                Assert.True(result.SkippedFiles[0].Reason == ConversionSkipReason.NeedsPassword, "Expected NeedsPassword");
            });

    private static void TestMergePdfUnlockCancel() =>
        RunWithTempFilesAndOutDir(
            MergeTestDirPrefix,
            () => [CreateTestPdf(MergePrefix1, null), CreateTestPdf(MergePrefix2, SampleUnlockValue), CreateTestPdf("merge3", null)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(PasswordPromptResult.Cancel), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Canceled, "Cancel must return Canceled status.");
                Assert.False(File.Exists(plan.Outputs[0]), "Cancelled merge must produce no output file.");
            });

    private static void TestMergePdfUnlockLessThanTwoFilesRemaining() =>
        RunWithTempFilesAndOutDir(
            MergeTestDirPrefix,
            () => [CreateTestPdf(MergePrefix1, null), CreateTestPdf(MergePrefix2, SampleUnlockValue)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(PasswordPromptResult.Skip), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Failed, "Merge with fewer than 2 files must fail.");
                Assert.True(result.Error?.Contains("只剩 1 個檔案，沒有合併", StringComparison.Ordinal) == true,
                    $"Expected error mentioning only 1 file remaining, got: {result.Error}");
                Assert.False(File.Exists(plan.Outputs[0]), "Failed merge must produce no output file.");
            });

    private static void TestSplitPdfUnlockSuccessAndSkip() =>
        RunWithTempFilesAndOutDir(
            "split-test",
            () => [CreateTestPdf("split1", null), CreateTestPdf("split2", SampleUnlockValue), CreateTestPdf("split3", null)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Split.Application.SplitPdfUseCase();
                var plan = CreateUnlockTestPlan(
                    useCase,
                    Clickra.Core.Modules.Pdf.Split.Application.SplitPdfUseCase.CommandName,
                    files,
                    outDir,
                    new Dictionary<string, object> { ["pages"] = "1" });
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(SampleUnlockValue), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, "Split must succeed when password provided.");
                Assert.Equal(0L, (long)result.SkippedFiles.Count);
                Assert.Equal(3L, (long)result.Outputs.Count);

                var useCaseSkip = new Clickra.Core.Modules.Pdf.Split.Application.SplitPdfUseCase();
                var resultSkip = useCaseSkip.ExecuteAsync(plan, new MockPasswordInteraction(PasswordPromptResult.Skip), progress: null).GetAwaiter().GetResult();
                Assert.True(resultSkip.Status == ConversionResultStatus.Succeeded, "Split must succeed with partial skips.");
                Assert.Equal(1L, (long)resultSkip.SkippedFiles.Count);
                Assert.Equal(files[1], resultSkip.SkippedFiles[0].Path);
            });

    private static void TestPdfToImageUnlockSuccessAndSkip() =>
        RunWithTempFilesAndOutDir(
            "p2i-test",
            () => [CreateTestPdf("p2i1", null), CreateTestPdf("p2i2", SampleUnlockValue), CreateTestPdf("p2i3", null)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(SampleUnlockValue), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, "PDF to Image must succeed when password provided.");
                Assert.Equal(0L, (long)result.SkippedFiles.Count);

                var useCaseSkip = new Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageUseCase();
                var resultSkip = useCaseSkip.ExecuteAsync(plan, new MockPasswordInteraction(PasswordPromptResult.Skip), progress: null).GetAwaiter().GetResult();
                Assert.True(resultSkip.Status == ConversionResultStatus.Succeeded, "PDF to Image must succeed with partial skips.");
                Assert.Equal(1L, (long)resultSkip.SkippedFiles.Count);
                Assert.Equal(files[1], resultSkip.SkippedFiles[0].Path);
            });

    /// <summary>
    /// The processor reads an unlocked temporary copy with a random name, so outputs it names itself
    /// must still start with the name of the file the user picked.
    /// </summary>
    private static void AssertUnlockedOutputsKeepSourceName(
        IConversionUseCase useCase,
        string command,
        Dictionary<string, object> options,
        string expectedSuffix) =>
        RunWithTempFilesAndOutDir(
            "unlock-name",
            () => [CreateTestPdf("unlock-name", SampleUnlockValue)],
            (files, outDir) =>
            {
                var plan = CreateUnlockTestPlan(useCase, command, files, outDir, options);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(SampleUnlockValue), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, $"{command} must succeed when the password is provided.");
                Assert.Equal(
                    Path.GetFileNameWithoutExtension(files[0]) + expectedSuffix,
                    string.Join(", ", Directory.GetFiles(outDir).Select(Path.GetFileName)));
            });

    private static void TestDecryptPdfMixedWithUnencrypted() =>
        RunWithTempFilesAndOutDir(
            "dec-test",
            () => [CreateTestPdf("dec1", null), CreateTestPdf("dec2", SampleUnlockValue), CreateTestRestrictedPdf("dec3")],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Decrypt.Application.DecryptPdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Decrypt.Application.DecryptPdfUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(SampleUnlockValue), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, "Mixed decrypt must succeed.");
                Assert.Equal(1L, (long)result.SkippedFiles.Count);
                Assert.Equal(files[0], result.SkippedFiles[0].Path);
                Assert.True(result.SkippedFiles[0].Reason == ConversionSkipReason.NotEncrypted, "f1 must be skipped as NotEncrypted");
                Assert.True(File.Exists(plan.Outputs[1]), "f2 decrypted output must exist.");
                Assert.True(File.Exists(plan.Outputs[2]), "f3 decrypted output must exist.");
            });

    private static void TestDecryptPdfAllUnencrypted() =>
        RunWithTempFilesAndOutDir(
            "dec-none",
            () => [CreateTestPdf("dec_none1", null), CreateTestPdf("dec_none2", null)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Decrypt.Application.DecryptPdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Decrypt.Application.DecryptPdfUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Failed, "All unencrypted files in decrypt must fail.");
                Assert.True(result.Error?.Contains(Localization.T("pdf_not_encrypted", TraditionalChineseLocale), StringComparison.Ordinal) == true ||
                            result.Error?.Contains(Localization.T("pdf_not_encrypted", "en-US"), StringComparison.Ordinal) == true,
                    $"Expected pdf_not_encrypted error, got: {result.Error}");
                Assert.Equal(2L, (long)result.SkippedFiles.Count);
                Assert.True(result.SkippedFiles.All(s => s.Reason == ConversionSkipReason.NotEncrypted), "All reasons must be NotEncrypted");
            });

    private static void TestDecryptPdfMissingFile() =>
        RunWithTempFilesAndOutDir(
            "dec-gone",
            () => [Path.Combine(Path.GetTempPath(), $"dec_gone_{Guid.NewGuid():N}.pdf")],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Decrypt.Application.DecryptPdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Decrypt.Application.DecryptPdfUseCase.CommandName, files, outDir);
                var result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Failed, "A missing file must fail.");
                Assert.Equal(Localization.T("error_file_not_found"), result.Error ?? "");
                Assert.Equal(0L, (long)result.SkippedFiles.Count);
            });

    private static void TestSamePasswordAcrossTwoFilesAskedOnce() =>
        RunWithTempFilesAndOutDir(
            "same-pwd",
            () => [CreateTestPdf("same1", SampleUnlockValue), CreateTestPdf("same2", SampleUnlockValue)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase.CommandName, files, outDir);
                var interaction = new MockPasswordInteraction(SampleUnlockValue);
                var result = useCase.ExecuteAsync(plan, interaction, progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, "Compression must succeed.");
                Assert.Equal(1L, (long)interaction.CallCount);
            });

    private static void TestSameUseCaseInstanceDoesNotShareCacheAcrossExecutions() =>
        RunWithTempFilesAndOutDir(
            "reuse-cache",
            () => [CreateTestPdf("reuse1", SampleUnlockValue)],
            (files, outDir) =>
            {
                var useCase = new Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase();
                var plan = CreateUnlockTestPlan(useCase, Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase.CommandName, files, outDir);

                var batch1 = useCase.ExecuteAsync(plan, new MockPasswordInteraction(SampleUnlockValue), progress: null).GetAwaiter().GetResult();
                Assert.True(batch1.Status == ConversionResultStatus.Succeeded, "First batch must succeed.");

                var skipInteraction = new MockPasswordInteraction(PasswordPromptResult.Skip);
                var batch2 = useCase.ExecuteAsync(plan, skipInteraction, progress: null).GetAwaiter().GetResult();
                Assert.True(batch2.Status == ConversionResultStatus.Failed, "Second batch on same instance must not reuse first batch password.");
                Assert.Equal(1L, (long)skipInteraction.CallCount);
            });

    private static void TestPdfUnlockStepPreservesOutlines()
    {
        string path = Path.Combine(Path.GetTempPath(), $"clickra-outline-{Guid.NewGuid():N}.pdf");
        try
        {
            using (var doc = new PdfDocument())
            {
                var page = doc.AddPage();
                doc.Outlines.Add("Chapter 1", page);
                doc.SecuritySettings.UserPassword = SampleUnlockValue;
                doc.Save(path);
            }

            var interaction = new MockPasswordInteraction(SampleUnlockValue);
            using var unlocked = PdfUnlockStep.UnlockAsync(0, path, interaction).GetAwaiter().GetResult();
            Assert.True(unlocked.Status == PdfUnlockStatus.Success, "Expected unlock success.");

            using var outDoc = PdfReader.Open(unlocked.EffectivePath, PdfDocumentOpenMode.Import);
            Assert.Equal(1L, (long)outDoc.Outlines.Count);
            Assert.Equal("Chapter 1", outDoc.Outlines[0].Title);
        }
        finally
        {
            TryDeleteDecryptFixture(path);
        }
    }

    private static void AssertPerFileUnlockBatchBehavior(
        string prefix,
        Func<IConversionUseCase> createUseCase,
        string command,
        bool checkOutputFilesExist,
        Action<int>? assertProcessedCount = null) =>
        RunWithTempFilesAndOutDir(
            prefix,
            () => [CreateTestPdf($"{prefix}1", null), CreateTestPdf($"{prefix}2", SampleUnlockValue), CreateTestPdf($"{prefix}3", null)],
            (files, outDir) =>
            {
                var okUseCase = createUseCase();
                var plan = CreateUnlockTestPlan(okUseCase, command, files, outDir);
                var okResult = okUseCase.ExecuteAsync(plan, new MockPasswordInteraction(SampleUnlockValue), progress: null).GetAwaiter().GetResult();
                Assert.True(okResult.Status == ConversionResultStatus.Succeeded, $"{command}: password batch must succeed.");
                Assert.Equal(0L, (long)okResult.SkippedFiles.Count);
                if (checkOutputFilesExist)
                {
                    Assert.Equal(3L, (long)okResult.Outputs.Count);
                    Assert.True(okResult.Outputs.All(File.Exists), $"{command}: all 3 outputs must exist.");
                }
                assertProcessedCount?.Invoke(3);

                var skipUseCase = createUseCase();
                var skipResult = skipUseCase.ExecuteAsync(plan, new MockPasswordInteraction(PasswordPromptResult.Skip), progress: null).GetAwaiter().GetResult();
                Assert.True(skipResult.Status == ConversionResultStatus.Succeeded, $"{command}: skip batch must succeed.");
                Assert.Equal(1L, (long)skipResult.SkippedFiles.Count);
                Assert.Equal(files[1], skipResult.SkippedFiles[0].Path);
                Assert.True(skipResult.SkippedFiles[0].Reason == ConversionSkipReason.NeedsPassword, $"{command}: expected NeedsPassword.");
                if (checkOutputFilesExist)
                {
                    Assert.Equal(2L, (long)skipResult.Outputs.Count);
                    Assert.True(skipResult.Outputs.All(File.Exists), $"{command}: remaining 2 outputs must exist.");
                }
                assertProcessedCount?.Invoke(2);

                var cancelUseCase = createUseCase();
                var cancelResult = cancelUseCase.ExecuteAsync(plan, new MockPasswordInteraction(PasswordPromptResult.Cancel), progress: null).GetAwaiter().GetResult();
                Assert.True(cancelResult.Status == ConversionResultStatus.Canceled, $"{command}: cancel batch must return Canceled.");
            });

    private static void TestCompressPdfUnlockBatch() =>
        AssertPerFileUnlockBatchBehavior(
            "cmp-batch",
            () => new Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase(),
            Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase.CommandName,
            checkOutputFilesExist: true);

    private static void TestTranslatePdfUnlockBatch()
    {
        string? previousEngine = Environment.GetEnvironmentVariable("CLICKRA_TRANSLATION_ENGINE");
        Environment.SetEnvironmentVariable("CLICKRA_TRANSLATION_ENGINE", "identity");
        try
        {
            AssertPerFileUnlockBatchBehavior(
                "trans-batch",
                () => new Clickra.Core.Modules.Pdf.Translation.Application.TranslatePdfUseCase(),
                Clickra.Core.Modules.Pdf.Translation.Application.TranslatePdfUseCase.CommandName,
                checkOutputFilesExist: true);
        }
        finally
        {
            Environment.SetEnvironmentVariable("CLICKRA_TRANSLATION_ENGINE", previousEngine);
        }
    }

    private static void TestPrintPdfUnlockBatch()
    {
        int printedCount = 0;
        var discovery = new MockPrinterDiscoveryForUnlockTest();
        AssertPerFileUnlockBatchBehavior(
            "prt-batch",
            () =>
            {
                printedCount = 0;
                return new Clickra.Core.Modules.Pdf.Print.Application.PrintPdfUseCase(
                    discovery,
                    (path, _, _, _) =>
                    {
                        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                        Assert.True(doc.PageCount > 0, "Printed PDF must be unlocked and readable.");
                        printedCount++;
                    });
            },
            Clickra.Core.Modules.Pdf.Print.Application.PrintPdfUseCase.CommandName,
            checkOutputFilesExist: false,
            expected => Assert.Equal((long)expected, (long)printedCount));
    }

    private sealed class MockPrinterDiscoveryForUnlockTest : Clickra.Core.Modules.Pdf.Print.Ports.IPrinterDiscoveryService
    {
        public string? GetDefaultPrinter() => "MockPrinter";
        public bool IsPrinterInstalled(string printerName) => true;
        public IReadOnlyList<string> GetInstalledPrinters() => ["MockPrinter"];
        public IReadOnlyList<string> GetSupportedPaperSizes(string? printerName = null) => ["A4"];
        public bool CanDuplex(string? printerName = null) => false;
    }

    private static void TestPdfUnlockValidatorRejectsCorruptOutput()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "clickra-unlock-val-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string sourcePath = CreateTestPdf("unlock-val-src", null);
        try
        {
            // 1. Corrupt stream bytes inside an otherwise valid PDF shell (exact xref offsets)
            string corruptOut = Path.Combine(tempDir, "corrupt_out.pdf");
            var sb = new System.Text.StringBuilder();
            sb.Append("%PDF-1.4\n");
            int o1 = sb.Length; sb.Append("1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n");
            int o2 = sb.Length; sb.Append("2 0 obj<</Type/Pages/Count 1/Kids[3 0 R]>>endobj\n");
            int o3 = sb.Length; sb.Append("3 0 obj<</Type/Page/MediaBox[0 0 612 792]/Parent 2 0 R/Contents 4 0 R>>endobj\n");
            int o4 = sb.Length; sb.Append("4 0 obj<</Length 12/Filter/FlateDecode>>stream\nNOTVALIDZLIB\nendstream\nendobj\n");
            int xref = sb.Length;
            sb.Append($"xref\n0 5\n0000000000 65535 f \n{o1:D10} 00000 n \n{o2:D10} 00000 n \n{o3:D10} 00000 n \n{o4:D10} 00000 n \n");
            sb.Append($"trailer<</Size 5/Root 1 0 R>>\nstartxref\n{xref}\n%%EOF");
            File.WriteAllText(corruptOut, sb.ToString(), System.Text.Encoding.ASCII);

            bool ok = Clickra.Core.Modules.Pdf.Decrypt.Processing.PdfUnlockValidator.ValidateUnlockedOutput(
                sourcePath, expectedPageCount: 1, corruptOut, out string? reason);
            Assert.False(ok, "Corrupt compressed content stream must fail validation.");
            Assert.True(!string.IsNullOrEmpty(reason), "Validation failure must return a diagnostic reason.");
            Assert.False(File.Exists(corruptOut), "Failed validation must delete the corrupt output file.");

            // 2. Still-encrypted output must fail validation and be deleted
            string encryptedTemp = CreateTestPdf("unlock-val-enc", SampleUnlockValue);
            string encryptedOut = Path.Combine(tempDir, "still_encrypted.pdf");
            File.Copy(encryptedTemp, encryptedOut, overwrite: true);
            File.Delete(encryptedTemp);
            bool okEnc = Clickra.Core.Modules.Pdf.Decrypt.Processing.PdfUnlockValidator.ValidateUnlockedOutput(
                sourcePath, expectedPageCount: 1, encryptedOut, out _);
            Assert.False(okEnc, "Still-encrypted output must fail validation.");
            Assert.False(File.Exists(encryptedOut), "Failed validation must delete the still-encrypted output file.");
        }
        finally
        {
            CleanupBestEffort(sourcePath, isDirectory: false);
            CleanupBestEffort(tempDir, isDirectory: true);
        }
    }

    private static void TestInlineEncryptUnreadablePdfFailsCleanly()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "clickra-inline-enc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string unlockTempDir = StorageRuntime.UnlockTempDirectory;
        Directory.CreateDirectory(unlockTempDir);
        var tempFilesBefore = new HashSet<string>(Directory.GetFiles(unlockTempDir, "*.pdf"), StringComparer.OrdinalIgnoreCase);

        try
        {
            string baseEncrypted = CreateTestPdf("inline-base-enc", SampleUnlockValue);
            string ascii = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(baseEncrypted));
            Assert.True(ascii.Contains("/Encrypt", StringComparison.Ordinal), "Base encrypted PDF must contain /Encrypt.");
            CleanupBestEffort(baseEncrypted, isDirectory: false);

            // Inline /Encrypt in trailer (pymupdf-style) with exact xref/startxref offsets and undecodable stream payload
            var sb = new System.Text.StringBuilder();
            sb.Append("%PDF-1.4\n");
            int o1 = sb.Length; sb.Append("1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n");
            int o2 = sb.Length; sb.Append("2 0 obj<</Type/Pages/Count 1/Kids[3 0 R]>>endobj\n");
            int o3 = sb.Length; sb.Append("3 0 obj<</Type/Page/MediaBox[0 0 612 792]/Parent 2 0 R/Contents 4 0 R>>endobj\n");
            int o4 = sb.Length; sb.Append("4 0 obj<</Length 12/Filter/FlateDecode>>stream\nNOTVALIDZLIB\nendstream\nendobj\n");
            int xref = sb.Length;
            sb.Append($"xref\n0 5\n0000000000 65535 f \n{o1:D10} 00000 n \n{o2:D10} 00000 n \n{o3:D10} 00000 n \n{o4:D10} 00000 n \n");
            sb.Append($"trailer<</Size 5/Root 1 0 R/ID[<0123456789ABCDEF0123456789ABCDEF><0123456789ABCDEF0123456789ABCDEF>]/Encrypt<</Filter/Standard/V 5/R 6/Length 256/P -4/O<00>/U<00>>>>>\nstartxref\n{xref}\n%%EOF");
            string badInlinePath = Path.Combine(tempDir, "inline_unreadable.pdf");
            File.WriteAllText(badInlinePath, sb.ToString(), System.Text.Encoding.Latin1);

            var interaction = new MockPasswordInteraction();
            string outDir = Path.Combine(tempDir, "out");
            Directory.CreateDirectory(outDir);

            // 1. Decrypt
            var decryptUseCase = new DecryptPdfUseCase();
            var decryptPlan = CreateUnlockTestPlan(decryptUseCase, DecryptPdfUseCase.CommandName, [badInlinePath], outDir);
            var decryptRes = decryptUseCase.ExecuteAsync(decryptPlan, interaction, progress: null).GetAwaiter().GetResult();
            Assert.True(decryptRes.Status != ConversionResultStatus.Succeeded, "decrypt-pdf must not succeed on unreadable inline-Encrypt PDF.");
            Assert.Equal(0L, (long)Directory.GetFiles(outDir).Length);

            // 2. Compress
            var compressUseCase = new Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase();
            var compressPlan = CreateUnlockTestPlan(compressUseCase, Clickra.Core.Modules.Pdf.Compression.Application.CompressPdfUseCase.CommandName, [badInlinePath], outDir);
            var compressRes = compressUseCase.ExecuteAsync(compressPlan, interaction, progress: null).GetAwaiter().GetResult();
            Assert.True(compressRes.Status != ConversionResultStatus.Succeeded, "compress-pdf must not succeed on unreadable inline-Encrypt PDF.");
            Assert.Equal(0L, (long)Directory.GetFiles(outDir).Length);

            // 3. Merge (2 copies)
            var mergeUseCase = new Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase();
            var mergePlan = CreateUnlockTestPlan(mergeUseCase, Clickra.Core.Modules.Pdf.Merge.Application.MergePdfUseCase.CommandName, [badInlinePath, badInlinePath], outDir);
            var mergeRes = mergeUseCase.ExecuteAsync(mergePlan, interaction, progress: null).GetAwaiter().GetResult();
            Assert.True(mergeRes.Status != ConversionResultStatus.Succeeded, "merge-pdf must not succeed on unreadable inline-Encrypt PDF.");
            Assert.Equal(0L, (long)Directory.GetFiles(outDir).Length);

            // 4. Split
            var splitUseCase = new Clickra.Core.Modules.Pdf.Split.Application.SplitPdfUseCase();
            var splitPlan = CreateUnlockTestPlan(
                splitUseCase,
                Clickra.Core.Modules.Pdf.Split.Application.SplitPdfUseCase.CommandName,
                [badInlinePath],
                outDir,
                new Dictionary<string, object> { ["pages"] = "1" });
            var splitRes = splitUseCase.ExecuteAsync(splitPlan, interaction, progress: null).GetAwaiter().GetResult();
            Assert.True(splitRes.Status != ConversionResultStatus.Succeeded, "split-pdf must not succeed on unreadable inline-Encrypt PDF.");
            Assert.Equal(0L, (long)Directory.GetFiles(outDir).Length);

            // 5. PDF to Image
            var imgUseCase = new Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageUseCase();
            var imgPlan = CreateUnlockTestPlan(imgUseCase, Clickra.Core.Modules.Pdf.ToImage.Application.PdfToImageUseCase.CommandName, [badInlinePath], outDir);
            var imgRes = imgUseCase.ExecuteAsync(imgPlan, interaction, progress: null).GetAwaiter().GetResult();
            Assert.True(imgRes.Status != ConversionResultStatus.Succeeded, "pdf2img must not succeed on unreadable inline-Encrypt PDF.");
            Assert.Equal(0L, (long)Directory.GetFiles(outDir).Length);

            var tempFilesAfter = Directory.GetFiles(unlockTempDir, "*.pdf")
                .Where(f => !tempFilesBefore.Contains(f))
                .ToArray();
            Assert.Equal(0L, (long)tempFilesAfter.Length);
        }
        finally
        {
            CleanupBestEffort(tempDir, isDirectory: true);
        }
    }

    private static void RestoreHistory(string histPath, byte[]? backup)
    {
        try
        {
            if (backup is null)
            {
                if (File.Exists(histPath)) File.Delete(histPath);
            }
            else
            {
                File.WriteAllBytes(histPath, backup);
            }
        }
        catch { /* best effort */ }
    }

    private static string CreateInlineEncryptPdfFromPdfSharp(string path, bool withBookmarks, string password = "")
    {
        EnsureFontResolver();
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            using (var gfx = PdfSharp.Drawing.XGraphics.FromPdfPage(page))
            {
                gfx.DrawString("Fallback test page", new PdfSharp.Drawing.XFont("Arial", 14), PdfSharp.Drawing.XBrushes.Black, 40, 60);
            }
            if (withBookmarks)
            {
                doc.Outlines.Add("Chapter 1", page, true);
            }
            doc.SecuritySettings.OwnerPassword = "owner_only_secret";
            if (!string.IsNullOrEmpty(password))
            {
                doc.SecuritySettings.UserPassword = password;
            }
            doc.Save(path);
        }

        // Convert indirect `/Encrypt N 0 R` to an inline `/Encrypt <<...>>` dictionary in the trailer
        // while preserving valid xref offsets, triggering PDFsharp's broken stream output -> PdfPig fallback.
        byte[] raw = File.ReadAllBytes(path);
        string text = System.Text.Encoding.Latin1.GetString(raw);
        var refMatch = System.Text.RegularExpressions.Regex.Match(text, @"/Encrypt\s+(\d+)\s+0\s+R", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(2));
        if (!refMatch.Success) throw new InvalidOperationException("Expected /Encrypt indirect reference.");
        string objNum = refMatch.Groups[1].Value;
        var objMatch = System.Text.RegularExpressions.Regex.Match(
            text,
            $@"(?s)\b{objNum}\s+0\s+obj\s*(<<.*?>>)\s*endobj",
            System.Text.RegularExpressions.RegexOptions.None,
            TimeSpan.FromSeconds(2));
        if (!objMatch.Success) throw new InvalidOperationException("Expected /Encrypt object dictionary.");
        string dictText = objMatch.Groups[1].Value;

        int trailerIdx = text.LastIndexOf("trailer", StringComparison.Ordinal);
        string trailerSection = text[trailerIdx..];
        int startxrefIdx = trailerSection.IndexOf("startxref", StringComparison.Ordinal);
        string trailerDict = trailerSection[..startxrefIdx];
        string updatedTrailerDict = System.Text.RegularExpressions.Regex.Replace(
            trailerDict,
            @"/Encrypt\s+\d+\s+0\s+R",
            _ => "/Encrypt " + dictText,
            System.Text.RegularExpressions.RegexOptions.None,
            TimeSpan.FromSeconds(2));
        // Append incremental-style updated trailer pointing to the original xref so PdfPig reads inline /Encrypt
        // and PDFsharp still opens it without throwing.
        int origStartXrefIdx = text.IndexOf("startxref", trailerIdx, StringComparison.Ordinal);
        string eofPart = text[origStartXrefIdx..];
        string updated = text[..trailerIdx] + updatedTrailerDict + eofPart;
        File.WriteAllBytes(path, System.Text.Encoding.Latin1.GetBytes(updated));
        return path;
    }

    private static void TestPdfPigFallbackNoticeWithBookmarks()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "clickra-pig-bm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string logDir = Path.Combine(Path.GetDirectoryName(StorageRuntime.HistoryFilePath) ?? tempDir, "logs");
        string histPath = StorageRuntime.HistoryFilePath;
        byte[]? histBackup = File.Exists(histPath) ? File.ReadAllBytes(histPath) : null;
        try
        {
            string input = CreateInlineEncryptPdfFromPdfSharp(Path.Combine(tempDir, "bm_inline.pdf"), withBookmarks: true);
            string outPath = Path.Combine(tempDir, "bm_inline_decrypted.pdf");
            var useCase = new DecryptPdfUseCase();
            var options = new Dictionary<string, object> { [ConversionRequest.LanguageOptionKey] = TraditionalChineseLocale };
            var plan = useCase.Plan(new ConversionRequest("decrypt-pdf", new[] { input }, Options: options, OutputOverride: outPath));
            var res = useCase.ExecuteAsync(plan, new MockPasswordInteraction(), progress: null).GetAwaiter().GetResult();

            Assert.True(res.Status == ConversionResultStatus.Succeeded, $"Expected Succeeded, got {res.Status}: {res.Error}");
            Assert.True(res.FileNotices.Count == 1, $"Expected 1 file notice for bookmarked fallback PDF, got {res.FileNotices.Count}.");
            Assert.True(res.FileNotices[0].Message.Contains("書籤、表單欄位或附件無法保留", StringComparison.Ordinal), "Notice must mention lost features.");

            // Verify history record carries the notice
            string? histLine = File.ReadLines(StorageRuntime.HistoryFilePath).LastOrDefault(l => l.Contains("bm_inline.pdf", StringComparison.Ordinal));
            Assert.True(histLine is not null && histLine.Contains("書籤、表單欄位或附件無法保留", StringComparison.Ordinal),
                "History record must include fallback notice.");

            // Verify ClickraLog INFO entry
            string todayLog = Path.Combine(logDir, $"clickra-{DateTimeOffset.Now.LocalDateTime:yyyy-MM-dd}.log");
            string logText = File.ReadAllText(todayLog);
            Assert.True(logText.Contains("PdfPig fallback succeeded (lostFeatures=Bookmarks)", StringComparison.Ordinal), "ClickraLog must record INFO with lostFeatures=Bookmarks.");
        }
        finally
        {
            RestoreHistory(histPath, histBackup);
            CleanupBestEffort(tempDir, isDirectory: true);
        }
    }

    private static void TestPdfPigFallbackNoNoticeWithoutBookmarks()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "clickra-pig-nobm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string histPath = StorageRuntime.HistoryFilePath;
        byte[]? histBackup = File.Exists(histPath) ? File.ReadAllBytes(histPath) : null;
        try
        {
            string input = CreateInlineEncryptPdfFromPdfSharp(Path.Combine(tempDir, "nobm_inline.pdf"), withBookmarks: false);
            string outPath = Path.Combine(tempDir, "nobm_inline_decrypted.pdf");
            var useCase = new DecryptPdfUseCase();
            var options = new Dictionary<string, object> { [ConversionRequest.LanguageOptionKey] = TraditionalChineseLocale };
            var plan = useCase.Plan(new ConversionRequest("decrypt-pdf", new[] { input }, Options: options, OutputOverride: outPath));
            var res = useCase.ExecuteAsync(plan, new MockPasswordInteraction(), progress: null).GetAwaiter().GetResult();

            Assert.True(res.Status == ConversionResultStatus.Succeeded, $"Expected Succeeded, got {res.Status}: {res.Error}");
            Assert.True(res.FileNotices.Count == 0, $"Expected 0 file notices when source has no bookmarks/forms/attachments, got {res.FileNotices.Count}.");

            string? histLine = File.ReadLines(StorageRuntime.HistoryFilePath).LastOrDefault(l => l.Contains("nobm_inline.pdf", StringComparison.Ordinal));
            Assert.True(histLine is not null && !histLine.Contains("無法保留", StringComparison.Ordinal),
                "History record must not include fallback notice when nothing was lost.");
        }
        finally
        {
            RestoreHistory(histPath, histBackup);
            CleanupBestEffort(tempDir, isDirectory: true);
        }
    }

    private static void TestNormalUnlockNoFallbackNoticeWithBookmarks()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "clickra-norm-bm-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string histPath = StorageRuntime.HistoryFilePath;
        byte[]? histBackup = File.Exists(histPath) ? File.ReadAllBytes(histPath) : null;
        try
        {
            string input = Path.Combine(tempDir, "normal_bm.pdf");
            using (var doc = new PdfDocument())
            {
                var page = doc.AddPage();
                doc.Outlines.Add("Normal Chapter", page, true);
                doc.SecuritySettings.OwnerPassword = "owner_only_secret";
                doc.Save(input);
            }
            string outPath = Path.Combine(tempDir, "normal_bm_decrypted.pdf");
            var useCase = new DecryptPdfUseCase();
            var options = new Dictionary<string, object> { [ConversionRequest.LanguageOptionKey] = TraditionalChineseLocale };
            var plan = useCase.Plan(new ConversionRequest("decrypt-pdf", new[] { input }, Options: options, OutputOverride: outPath));
            var res = useCase.ExecuteAsync(plan, new MockPasswordInteraction(), progress: null).GetAwaiter().GetResult();

            Assert.True(res.Status == ConversionResultStatus.Succeeded, $"Expected Succeeded, got {res.Status}: {res.Error}");
            Assert.True(res.FileNotices.Count == 0, "Normal PDFsharp unlock must not emit fallback notice.");
        }
        finally
        {
            RestoreHistory(histPath, histBackup);
            CleanupBestEffort(tempDir, isDirectory: true);
        }
    }

    private static void CleanupBestEffort(string path, bool isDirectory)
    {
        try
        {
            if (isDirectory)
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException ex)
        {
            System.Diagnostics.Debug.WriteLine($"Best-effort cleanup skipped for {path}: {ex.Message}");
        }
    }
}
