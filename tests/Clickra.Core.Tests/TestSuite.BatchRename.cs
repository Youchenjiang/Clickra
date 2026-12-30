using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Clickra.Core.Application;
using Clickra.Core.Modules.File.BatchRename.Application;
using Clickra.Core.Modules.File.BatchRename.Domain;
using Clickra.Core.Modules.File.BatchRename.Processing;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private static void RunInTempDir(string prefix, Action<string> action)
    {
        string dir = Path.Combine(Path.GetTempPath(), prefix + "_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            action(dir);
        }
        finally
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
            catch (IOException)
            {
                // Ignore transient cleanup failures in test temp directory
            }
            catch (UnauthorizedAccessException)
            {
                // Ignore transient permission locks during test cleanup
            }
        }
    }

    public static void RegisterBatchRenameTests(TestRunner runner)
    {
        runner.Run("BatchRename: SafetyGuard validates filenames and flags reserved/invalid names", () =>
        {
            Assert.True(RenameSafetyGuard.ValidateFilename("valid_file-01.txt") == null, "Valid filename should return null.");
            Assert.True(RenameSafetyGuard.ValidateFilename("報告_2026.pdf") == null, "Valid CJK filename should return null.");

            Assert.True(RenameSafetyGuard.ValidateFilename("") != null, "Empty string should be invalid.");
            Assert.True(RenameSafetyGuard.ValidateFilename("   ") != null, "Whitespace should be invalid.");
            Assert.True(RenameSafetyGuard.ValidateFilename("invalid:name.txt") != null, "Colon should be invalid.");
            Assert.True(RenameSafetyGuard.ValidateFilename("invalid*name.txt") != null, "Asterisk should be invalid.");
            Assert.True(RenameSafetyGuard.ValidateFilename("invalid?name.txt") != null, "Question mark should be invalid.");
            Assert.True(RenameSafetyGuard.ValidateFilename("trailing_space ") != null, "Trailing space should be invalid.");
            Assert.True(RenameSafetyGuard.ValidateFilename("trailing_dot.") != null, "Trailing dot should be invalid.");

            // Windows reserved device names
            Assert.True(RenameSafetyGuard.ValidateFilename("CON") != null, "CON should be reserved.");
            Assert.True(RenameSafetyGuard.ValidateFilename("con.txt") != null, "CON.txt should be reserved.");
            Assert.True(RenameSafetyGuard.ValidateFilename("PRN.pdf") != null, "PRN.pdf should be reserved.");
            Assert.True(RenameSafetyGuard.ValidateFilename("AUX") != null, "AUX should be reserved.");
            Assert.True(RenameSafetyGuard.ValidateFilename("NUL.doc") != null, "NUL.doc should be reserved.");
            Assert.True(RenameSafetyGuard.ValidateFilename("com1.log") != null, "COM1.log should be reserved.");
            Assert.True(RenameSafetyGuard.ValidateFilename("Lpt2.dat") != null, "LPT2.dat should be reserved.");
        });

        runner.Run("BatchRename: Engine transforms prefix, suffix, numbering and case", () =>
        {
            string fakePath = @"C:\Fake\sample_document.TXT";

            // 1. Prefix and Suffix
            var opts1 = new BatchRenameOptions(Prefix: "CLICKRA_", Suffix: "_FINAL");
            Assert.Equal("CLICKRA_sample_document_FINAL.TXT", BatchRenameEngine.TransformName(fakePath, opts1, 1));

            // 2. Sequential Numbering (Suffix with padding 3)
            var opts2 = new BatchRenameOptions(
                Numbering: new NumberingOptions(StartIndex: 5, Step: 2, PaddingDigits: 3, Position: InsertPosition.Suffix, Separator: "-"));
            Assert.Equal("sample_document-005.TXT", BatchRenameEngine.TransformName(fakePath, opts2, 5));

            // 3. Sequential Numbering (Replace name)
            var opts3 = new BatchRenameOptions(
                Numbering: new NumberingOptions(StartIndex: 1, Step: 1, PaddingDigits: 2, Position: InsertPosition.ReplaceName));
            Assert.Equal("01.TXT", BatchRenameEngine.TransformName(fakePath, opts3, 1));

            // 4. Find & Replace
            var opts4 = new BatchRenameOptions(
                Replace: new ReplaceOptions(FindText: "document", ReplaceWith: "report"));
            Assert.Equal("sample_report.TXT", BatchRenameEngine.TransformName(fakePath, opts4, 1));

            // 5. Case & Extension transforms
            var opts5 = new BatchRenameOptions(
                CaseTransform: CaseTransformMode.UpperCase,
                ExtensionMode: ExtensionTransformMode.LowerCase);
            Assert.Equal("SAMPLE_DOCUMENT.txt", BatchRenameEngine.TransformName(fakePath, opts5, 1));

            var opts6 = new BatchRenameOptions(
                CaseTransform: CaseTransformMode.TitleCase,
                ExtensionMode: ExtensionTransformMode.Custom,
                CustomExtension: ".pdf");
            Assert.Equal("Sample_Document.pdf", BatchRenameEngine.TransformName(fakePath, opts6, 1));
        });

        runner.Run("BatchRename: Engine detects conflicts and duplicate targets", () =>
            RunInTempDir("clickra_test_rename", tempDir =>
            {
                string file1 = Path.Combine(tempDir, "file1.txt");
                string file2 = Path.Combine(tempDir, "file2.txt");
                string existingFile = Path.Combine(tempDir, "target.txt");

                File.WriteAllText(file1, "content 1");
                File.WriteAllText(file2, "content 2");
                File.WriteAllText(existingFile, "already here");

                // Both files try to rename to "01.txt" -> Duplicate target conflict
                var optsConflict = new BatchRenameOptions(
                    Numbering: new NumberingOptions(Position: InsertPosition.ReplaceName, StartIndex: 1, Step: 0));

                var planDuplicate = BatchRenameEngine.GeneratePlan(new[] { file1, file2 }, optsConflict);
                Assert.True(planDuplicate.Items.All(i => i.Status == RenameItemStatus.ConflictDuplicateTarget),
                    "Expected all items to have ConflictDuplicateTarget status.");
                Assert.False(planDuplicate.CanExecute, "Duplicate plan must not be executable.");

                // file1 tries to rename to "target.txt" which already exists on disk
                var optsExisting = new BatchRenameOptions(
                    Replace: new ReplaceOptions("file1", "target"));
                var planExisting = BatchRenameEngine.GeneratePlan(new[] { file1 }, optsExisting);
                Assert.True(planExisting.Items[0].Status == RenameItemStatus.ConflictExistingFile,
                    "Expected ConflictExistingFile status when target exists on disk.");
                Assert.False(planExisting.CanExecute, "Plan with disk conflict must not be executable.");
            }));

        runner.Run("BatchRename: Executor executes direct rename and reports progress", () =>
            RunInTempDir("clickra_test_rename_exec", tempDir =>
            {
                string f1 = Path.Combine(tempDir, "doc_a.txt");
                string f2 = Path.Combine(tempDir, "doc_b.txt");
                File.WriteAllText(f1, "A");
                File.WriteAllText(f2, "B");

                var opts = new BatchRenameOptions(
                    Prefix: "NEW_",
                    Numbering: new NumberingOptions(StartIndex: 1, Step: 1, PaddingDigits: 2, Position: InsertPosition.Suffix));

                var plan = BatchRenameEngine.GeneratePlan(new[] { f1, f2 }, opts);
                Assert.True(plan.CanExecute, "Plan should be executable.");
                Assert.Equal(2, plan.ValidCount);

                int progressCalls = 0;
                var progress = new Progress<BatchRenameProgress>(_ => progressCalls++);

                var result = BatchRenameExecutor.ExecuteAsync(plan, progress, CancellationToken.None).GetAwaiter().GetResult();
                Assert.True(result.Succeeded, "Execution should succeed.");
                Assert.Equal(2, result.TotalProcessed);

                Assert.False(File.Exists(f1), "Old file 1 should not exist.");
                Assert.False(File.Exists(f2), "Old file 2 should not exist.");
                Assert.True(File.Exists(Path.Combine(tempDir, "NEW_doc_a_01.txt")), "New file 1 must exist.");
                Assert.True(File.Exists(Path.Combine(tempDir, "NEW_doc_b_02.txt")), "New file 2 must exist.");
            }));

        runner.Run("BatchRename: Changing only upper or lower case renames the file", () =>
            RunInTempDir("clickra_test_rename_case", tempDir =>
            {
                string file = Path.Combine(tempDir, "Report.TXT");
                File.WriteAllText(file, "case");

                var opts = new BatchRenameOptions(
                    CaseTransform: CaseTransformMode.LowerCase,
                    ExtensionMode: ExtensionTransformMode.LowerCase);
                var plan = BatchRenameEngine.GeneratePlan(new[] { file }, opts);
                Assert.True(plan.Items[0].Status == RenameItemStatus.Valid, "A change of case is a change.");
                Assert.False(plan.RequiresTwoPhaseSwap, "A file does not swap names with itself.");

                var result = BatchRenameExecutor.ExecuteAsync(plan).GetAwaiter().GetResult();
                Assert.True(result.Succeeded, string.Join("; ", result.Errors));
                Assert.Equal("report.txt", Path.GetFileName(Directory.GetFiles(tempDir).Single()));
            }));

        runner.Run("BatchRename: Executor safely resolves two-phase cyclic swaps without data loss", () =>
            RunInTempDir("clickra_test_rename_swap", tempDir =>
            {
                // File A -> File B, File B -> File A (Swap!)
                string fA = Path.Combine(tempDir, "alpha.txt");
                string fB = Path.Combine(tempDir, "beta.txt");
                File.WriteAllText(fA, "Alpha Content");
                File.WriteAllText(fB, "Beta Content");

                // Manual items to test cyclic swap detection and execution
                var items = new List<RenameItem>
                {
                    new(fA, "alpha.txt", "beta.txt", fB, RenameItemStatus.Valid),
                    new(fB, "beta.txt", "alpha.txt", fA, RenameItemStatus.Valid)
                };

                var plan = new BatchRenamePlan(items);
                Assert.True(plan.RequiresTwoPhaseSwap, "Cyclic swap must require two-phase renaming.");
                Assert.True(plan.CanExecute, "Cyclic swap plan should be valid for execution.");

                var result = BatchRenameExecutor.ExecuteAsync(plan, null, CancellationToken.None).GetAwaiter().GetResult();
                Assert.True(result.Succeeded, "Swap execution should succeed.");
                Assert.Equal(2, result.TotalProcessed);

                // Contents should now be swapped safely
                Assert.Equal("Alpha Content", File.ReadAllText(fB));
                Assert.Equal("Beta Content", File.ReadAllText(fA));
            }));

        runner.Run("BatchRename: A swap that fails halfway puts every name back", () =>
            RunInTempDir("clickra_test_rename_undo", tempDir =>
            {
                string first = Path.Combine(tempDir, "first.txt");
                string second = Path.Combine(tempDir, "second.txt");
                string third = Path.Combine(tempDir, "third.txt");
                File.WriteAllText(first, "1");
                File.WriteAllText(second, "2");
                File.WriteAllText(third, "3");

                // The third name points into a folder that does not exist, so the last step cannot succeed.
                var plan = new BatchRenamePlan(
                [
                    new(first, "first.txt", "second.txt", second, RenameItemStatus.Valid),
                    new(second, "second.txt", "first.txt", first, RenameItemStatus.Valid),
                    new(third, "third.txt", "lost.txt", Path.Combine(tempDir, "missing", "lost.txt"), RenameItemStatus.Valid)
                ]);
                var result = BatchRenameExecutor.ExecuteAsync(plan, language: "en-US").GetAwaiter().GetResult();

                Assert.False(result.Succeeded, "The run must report the failure.");
                Assert.Equal(0, result.RenamedFiles.Count);
                Assert.True(result.Errors.Single().Contains("“third.txt”", StringComparison.Ordinal),
                    $"The error must name the file that failed, got '{result.Errors[0]}'.");
                Assert.Equal("1", File.ReadAllText(first));
                Assert.Equal("2", File.ReadAllText(second));
                Assert.Equal("3", File.ReadAllText(third));
                Assert.Equal(3, Directory.GetFileSystemEntries(tempDir).Length);
            }));

        runner.Run("BatchRename: BatchRenameUseCase resolves directory inputs", () =>
            RunInTempDir("clickra_test_rename_dir", tempDir =>
            {
                string f1 = Path.Combine(tempDir, "1.txt");
                string f2 = Path.Combine(tempDir, "2.txt");
                File.WriteAllText(f1, "1");
                File.WriteAllText(f2, "2");

                var files = BatchRenameUseCase.ResolveTargetFiles(new[] { tempDir });
                Assert.Equal(2, files.Count);
                Assert.Equal(Path.GetFullPath(f1), files[0]);
                Assert.Equal(Path.GetFullPath(f2), files[1]);
            }));

        runner.Run("BatchRename: Regex and case-sensitive replacement", () =>
        {
            string fakePath = @"C:\Fake\report_2026_FINAL.txt";

            // 1. Case-sensitive replace (misses if case does not match)
            var optsCaseMatch = new BatchRenameOptions(
                Replace: new ReplaceOptions(FindText: "final", ReplaceWith: "draft", IgnoreCase: false));
            Assert.Equal("report_2026_FINAL.txt", BatchRenameEngine.TransformName(fakePath, optsCaseMatch, 1));

            // 2. Case-insensitive replace (matches regardless of case)
            var optsCaseIgnore = new BatchRenameOptions(
                Replace: new ReplaceOptions(FindText: "final", ReplaceWith: "draft", IgnoreCase: true));
            Assert.Equal("report_2026_draft.txt", BatchRenameEngine.TransformName(fakePath, optsCaseIgnore, 1));

            // 3. Regex digits pattern
            var optsRegex = new BatchRenameOptions(
                Replace: new ReplaceOptions(FindText: @"\d+", ReplaceWith: "YEAR", UseRegex: true));
            Assert.Equal("report_YEAR_FINAL.txt", BatchRenameEngine.TransformName(fakePath, optsRegex, 1));

            // 4. Regex capture groups reordering
            var optsCapture = new BatchRenameOptions(
                Replace: new ReplaceOptions(FindText: @"(\w+)_\d+_(\w+)", ReplaceWith: "$2_$1", UseRegex: true));
            Assert.Equal("FINAL_report.txt", BatchRenameEngine.TransformName(fakePath, optsCapture, 1));
        });

        runner.Run("BatchRename: Timestamp and numbering position options", () =>
        {
            string fakePath = @"C:\Fake\invoice.pdf";

            // 1. Sequential numbering At Start / Prefix
            var optsNumPrefix = new BatchRenameOptions(
                Numbering: new NumberingOptions(StartIndex: 1, Step: 1, PaddingDigits: 3, Position: InsertPosition.Prefix, Separator: "_"));
            Assert.Equal("001_invoice.pdf", BatchRenameEngine.TransformName(fakePath, optsNumPrefix, 1));

            // 2. Sequential numbering At End / Suffix
            var optsNumSuffix = new BatchRenameOptions(
                Numbering: new NumberingOptions(StartIndex: 5, Step: 2, PaddingDigits: 2, Position: InsertPosition.Suffix, Separator: "-"));
            Assert.Equal("invoice-05.pdf", BatchRenameEngine.TransformName(fakePath, optsNumSuffix, 5));

            // 3. Timestamp options with Prefix
            var optsTimestamp = new BatchRenameOptions(
                Timestamp: new TimestampOptions(Format: "yyyyMMdd", Position: InsertPosition.Prefix, Separator: "_"));
            string transformed = BatchRenameEngine.TransformName(fakePath, optsTimestamp, 1);
            Assert.True(transformed.EndsWith("_invoice.pdf"), "Transformed name should end with '_invoice.pdf'.");
            Assert.Equal(8 + 1 + "invoice.pdf".Length, transformed.Length);
        });

        RegisterFolderRenameTests(runner);
    }

    private static void RegisterFolderRenameTests(TestRunner runner)
    {
        runner.Run("BatchRename: Selected folders are renamed themselves, not the files in them", () =>
            RunInTempDir("clickra_test_rename_folders", tempDir =>
            {
                const string noteName = "note.txt";
                string[] folders = ["第 10 週", "第 2 週", "v1.2"];
                foreach (string name in folders)
                {
                    Directory.CreateDirectory(Path.Combine(tempDir, name));
                    File.WriteAllText(Path.Combine(tempDir, name, noteName), name);
                }

                var targets = BatchRenameUseCase.ResolveTargets(
                    folders.Select(name => Path.Combine(tempDir, name) + Path.DirectorySeparatorChar));
                Assert.Equal("v1.2|第 2 週|第 10 週", string.Join('|', targets.Select(Path.GetFileName)));

                var opts = new BatchRenameOptions(
                    Numbering: new NumberingOptions(Position: InsertPosition.Prefix),
                    ExtensionMode: ExtensionTransformMode.Custom,
                    CustomExtension: "pdf");
                var plan = BatchRenameEngine.GeneratePlan(targets, opts);
                Assert.True(plan.Items.All(item => item.IsFolder), "Every item is a folder.");
                var result = BatchRenameExecutor.ExecuteAsync(plan).GetAwaiter().GetResult();

                Assert.True(result.Succeeded, string.Join("; ", result.Errors));
                Assert.Equal("v1.2", File.ReadAllText(Path.Combine(tempDir, "01_v1.2", noteName)));
                Assert.Equal("第 2 週", File.ReadAllText(Path.Combine(tempDir, "02_第 2 週", noteName)));
                Assert.Equal("第 10 週", File.ReadAllText(Path.Combine(tempDir, "03_第 10 週", noteName)));
                Assert.Equal(3, Directory.GetFileSystemEntries(tempDir).Length);
            }));

        runner.Run("BatchRename: Folders and files see each other's names as taken", () =>
            RunInTempDir("clickra_test_rename_folder_conflict", tempDir =>
            {
                string folder = Path.Combine(tempDir, "plan");
                Directory.CreateDirectory(folder);
                Directory.CreateDirectory(Path.Combine(tempDir, "result"));
                File.WriteAllText(Path.Combine(tempDir, "plan.txt"), "file");

                var toExisting = BatchRenameEngine.GeneratePlan(
                    [folder], new BatchRenameOptions(Replace: new ReplaceOptions("plan", "result")));
                Assert.True(toExisting.Items[0].Status == RenameItemStatus.ConflictExistingFile, "A folder with that name exists.");

                var toFile = BatchRenameEngine.GeneratePlan([folder], new BatchRenameOptions(Suffix: ".txt"));
                Assert.True(toFile.Items[0].Status == RenameItemStatus.ConflictExistingFile, "A file with that name exists.");

                var missing = BatchRenameEngine.GeneratePlan([Path.Combine(tempDir, "gone")], new BatchRenameOptions(Prefix: "x"));
                Assert.True(missing.Items[0].Status == RenameItemStatus.MissingSourceFile, "A missing folder is reported.");
            }));

        runner.Run("BatchRename: Folders can trade names, and change only their case", () =>
            RunInTempDir("clickra_test_rename_folder_swap", tempDir =>
            {
                const string innerName = "in.txt";
                string alpha = Path.Combine(tempDir, "alpha");
                string beta = Path.Combine(tempDir, "beta");
                Directory.CreateDirectory(alpha);
                Directory.CreateDirectory(beta);
                File.WriteAllText(Path.Combine(alpha, innerName), "first");
                File.WriteAllText(Path.Combine(beta, innerName), "second");

                var swap = new BatchRenamePlan(
                [
                    new(alpha, "alpha", "beta", beta, RenameItemStatus.Valid, IsFolder: true),
                    new(beta, "beta", "alpha", alpha, RenameItemStatus.Valid, IsFolder: true)
                ]);
                var result = BatchRenameExecutor.ExecuteAsync(swap).GetAwaiter().GetResult();
                Assert.True(result.Succeeded, string.Join("; ", result.Errors));
                Assert.Equal("second", File.ReadAllText(Path.Combine(alpha, innerName)));
                Assert.Equal("first", File.ReadAllText(Path.Combine(beta, innerName)));

                var upper = BatchRenameEngine.GeneratePlan([alpha], new BatchRenameOptions(CaseTransform: CaseTransformMode.UpperCase));
                var upperResult = BatchRenameExecutor.ExecuteAsync(upper).GetAwaiter().GetResult();
                Assert.True(upperResult.Succeeded, string.Join("; ", upperResult.Errors));
                Assert.True(Directory.GetDirectories(tempDir).Select(Path.GetFileName).Contains("ALPHA"), "The folder is now in upper case.");
            }));

        runner.Run("BatchRename: A folder is renamed together with a folder and a file inside it", () =>
            RunInTempDir("clickra_test_rename_nested", tempDir =>
            {
                string outer = Path.Combine(tempDir, "outer");
                string inner = Path.Combine(outer, "inner");
                string file = Path.Combine(inner, "file.txt");
                Directory.CreateDirectory(inner);
                File.WriteAllText(file, "deep");

                var targets = BatchRenameUseCase.ResolveTargets([outer, inner, file]);
                var plan = BatchRenameEngine.GeneratePlan(targets, new BatchRenameOptions(Prefix: "new_"));
                var result = BatchRenameExecutor.ExecuteAsync(plan).GetAwaiter().GetResult();

                Assert.True(result.Succeeded, string.Join("; ", result.Errors));
                string moved = Path.Combine(tempDir, "new_outer", "new_inner", "new_file.txt");
                Assert.Equal("deep", File.ReadAllText(moved));
                Assert.True(result.RenamedFiles.Any(r => r.OldPath == file && r.NewPath == moved),
                    "The result must say where the file is after its folders were renamed.");
            }));

        runner.Run("BatchRename: Folders go back to their names when a later one fails or the run is cancelled", () =>
            RunInTempDir("clickra_test_rename_folder_undo", tempDir =>
            {
                string outer = Path.Combine(tempDir, "outer");
                string inner = Path.Combine(outer, "inner");
                string blocked = Path.Combine(tempDir, "blocked");
                Directory.CreateDirectory(inner);
                Directory.CreateDirectory(blocked);
                var plan = new BatchRenamePlan(
                [
                    new(inner, "inner", "inner2", Path.Combine(outer, "inner2"), RenameItemStatus.Valid, IsFolder: true),
                    new(outer, "outer", "outer2", Path.Combine(tempDir, "outer2"), RenameItemStatus.Valid, IsFolder: true),
                    new(blocked, "blocked", "x", Path.Combine(tempDir, "missing", "x"), RenameItemStatus.Valid, IsFolder: true)
                ]);

                var failed = BatchRenameExecutor.ExecuteAsync(plan).GetAwaiter().GetResult();
                Assert.False(failed.Succeeded, "The last folder has nowhere to go.");
                Assert.True(Directory.Exists(inner) && Directory.Exists(blocked), "Every folder is back under its own name.");

                using var cancellation = new CancellationTokenSource();
                var cancelAfterFirst = new CallbackProgress<BatchRenameProgress>(_ => cancellation.Cancel());
                bool cancelled = false;
                try
                {
                    BatchRenameExecutor.ExecuteAsync(plan, cancelAfterFirst, cancellation.Token).GetAwaiter().GetResult();
                }
                catch (OperationCanceledException)
                {
                    cancelled = true;
                }
                Assert.True(cancelled, "Cancelling between two folders stops the run.");
                Assert.True(Directory.Exists(inner) && Directory.Exists(outer), "Cancelling puts the first folder back too.");
            }));

        runner.Run("BatchRename: The use case renames folders and the command line keeps renaming the files in them", () =>
            RunInTempDir("clickra_test_rename_usecase_folder", tempDir =>
            {
                string folder = Path.Combine(tempDir, "photos");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, "a.jpg"), "a");

                Assert.Equal("a.jpg", Path.GetFileName(BatchRenameUseCase.ResolveTargetFiles([folder]).Single()));

                var useCase = new BatchRenameUseCase();
                ConversionPlan plan = useCase.Plan(new ConversionRequest(
                    BatchRenameUseCase.CommandName,
                    [folder],
                    new Dictionary<string, object> { ["options"] = new BatchRenameOptions(Prefix: "2026_") }));
                ConversionResult result = useCase.ExecuteAsync(plan, new MockPasswordInteraction(), progress: null).GetAwaiter().GetResult();

                Assert.True(result.Status == ConversionResultStatus.Succeeded, result.Error ?? "The folder must be renamed.");
                Assert.True(File.Exists(Path.Combine(tempDir, "2026_photos", "a.jpg")), "The file moves along with its folder, under its own name.");
            }));
    }

    /// <summary>Reports at once on the calling thread, unlike Progress, so a test can act between two steps.</summary>
    private sealed class CallbackProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
