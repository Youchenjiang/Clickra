using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Clickra.Core.Application;
using Clickra.Shared;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private static readonly string[] OneFolder = ["folder"];

    public static void RegisterFolderMenuTests(TestRunner runner)
    {
        runner.Run("Folder menu: a folder offers the conversions that fit some of its files", () =>
        {
            MenuSelection folder = SelectFolders(new() { [".docx"] = 2, [".PDF"] = 1, [".txt"] = 5 });

            Assert.True(folder.Fits("word2pdf") && folder.Fits(CompressPdfCommand), "Word files and a PDF can be converted.");
            Assert.True(folder.Fits("word2md"), "Word files can become Markdown.");
            Assert.True(folder.Fits("pdf2md"), "The PDF can become Markdown.");
            Assert.True(folder.Fits("to-traditional"), "Word and text files can change their Chinese.");
            Assert.True(folder.Fits("rotate-right"), "The PDF can be turned.");
            Assert.False(folder.Fits(MergePdfCommand), "One PDF cannot be merged.");
            Assert.False(folder.Fits("img2pdf") || folder.Fits("ppt2pdf"), "There are no pictures or slides.");
            Assert.False(folder.Fits("batch-rename"), "Windows already renames a single folder.");
            Assert.False(SelectFolders([]).Fits("word2pdf"), "An empty folder offers nothing.");
        });

        runner.Run("Folder menu: a format conversion skips files that already have the format", () =>
        {
            Assert.False(SelectFolders(new() { [".png"] = 3 }).Fits("img-to-png"), "PNG to PNG is not a conversion.");
            Assert.True(SelectFolders(new() { [".png"] = 3, [".jpg"] = 1 }).Fits("img-to-png"), "The JPG can become a PNG.");
        });

        runner.Run("Folder menu: selected files must all fit, and count together with the folders", () =>
        {
            var inFolders = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [".pdf"] = 1 };
            Assert.True(new MenuSelection([WorkspacePdfFile], OneFolder, inFolders).Fits(MergePdfCommand), "One PDF outside and one inside make two.");
            Assert.False(new MenuSelection(["a.docx"], OneFolder, inFolders).Fits(CompressPdfCommand), "A selected Word file is no PDF.");
            Assert.True(new MenuSelection(["a.docx"], OneFolder, inFolders).Fits("batch-rename"), "A file and a folder can be renamed together.");
            Assert.False(new MenuSelection(["a.docx"], OneFolder, InFolders: null).Fits(CompressPdfCommand), "Not knowing the folder does not change the file.");
        });

        runner.Run("Folder menu: files alone follow the same rules as before", () =>
        {
            Assert.True(new MenuSelection(["a.PDF", "b.pdf"], [], null).Fits(MergePdfCommand), "Two PDFs can be merged.");
            Assert.False(new MenuSelection([WorkspacePdfFile], [], null).Fits(MergePdfCommand), "One PDF cannot be merged.");
            Assert.False(new MenuSelection([WorkspacePdfFile, "b.txt"], [], null).Fits(CompressPdfCommand), "Every file has to be a PDF.");
            Assert.False(new MenuSelection(["noextension"], [], null).Fits(CompressPdfCommand), "A file without an extension is no PDF.");
            Assert.False(new MenuSelection(["a.txt"], [], null).Fits("batch-rename"), "Renaming starts at two items.");
            Assert.True(new MenuSelection([], [], null).IsEmpty, "Nothing is selected.");
            MenuSelection mixed = new([WorkspacePdfFile, "b.JPG"], [], null);
            Assert.True(mixed.Fits("rotate-right") && mixed.Fits("rotate-left") && mixed.Fits("rotate-180"), "A PDF and a picture can be turned together.");
            Assert.False(mixed.Fits("flip-horizontal") || mixed.Fits("img-crop"), "Mirroring and cropping are for pictures only.");
        });

        runner.Run("Folder menu: the count leaves out subfolders, hidden files and Office lock files", () =>
            RunInTempDir("clickra_test_folder_menu", tempDir =>
            {
                WriteFolderSample(tempDir);
                var counts = FolderMenuScan.CountByExtension([tempDir], TimeSpan.FromSeconds(30));
                Assert.True(counts?[".docx"] == 1, "The lock file is not counted as a document.");
                Assert.True(counts?[".pdf"] == 3, "Hidden files and files in subfolders are not counted.");
            }));

        runner.Run("Folder menu: a slow folder shows every conversion instead of holding up the menu", () =>
        {
            using var release = new ManualResetEventSlim();
            int listings = 0;
            Func<string, IEnumerable<string>> slowFolder = _ =>
            {
                Interlocked.Increment(ref listings);
                release.Wait(TimeSpan.FromSeconds(30));
                return [WorkspacePdfFile];
            };

            string[] folders = ["slow-" + Guid.NewGuid().ToString("N")];
            var patience = TimeSpan.FromMilliseconds(50);
            var watch = Stopwatch.StartNew();
            for (int command = 0; command < 32; command++)
            {
                var counts = FolderMenuScan.CountByExtension(folders, patience, slowFolder);
                Assert.True(counts is null, "The folder is not counted yet.");
                Assert.True(new MenuSelection([], folders, counts).Fits("word2pdf"), "A command is not hidden before the count is known.");
            }
            release.Set();
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"All 32 commands share one wait, took {watch.ElapsedMilliseconds} ms.");
            SpinWait.SpinUntil(() => Volatile.Read(ref listings) > 0, TimeSpan.FromSeconds(10));
            Assert.Equal(1, listings);
        });

        runner.Run("Folder menu: a folder that cannot be read offers nothing", () =>
        {
            var counts = FolderMenuScan.CountByExtension(
                ["unreadable-" + Guid.NewGuid().ToString("N")],
                TimeSpan.FromSeconds(30),
                _ => throw new UnauthorizedAccessException());
            Assert.True(counts?.Count == 0, "Nothing is found, and it is known in time.");
        });

        runner.Run("Folder contents: a folder becomes its fitting files in the order a file manager shows", () =>
            RunInTempDir("clickra_test_folder_files", tempDir =>
            {
                WriteFolderSample(tempDir);
                string outside = Path.Combine(tempDir, "elsewhere.docx");
                var files = ConvertCommandRegistry.ExpandDirectoryArguments(MergePdfCommand, [tempDir, outside]);
                Assert.Equal("第 1 章.pdf|第 2 章.PDF|第 10 章.pdf|elsewhere.docx", string.Join('|', files.Select(Path.GetFileName)));
                Assert.Equal(0, ConvertCommandRegistry.ListFolder(Path.Combine(tempDir, "missing")).Count);
            }));

        runner.Run("Folder contents: numbers in names are ordered by value", () =>
        {
            string[] names = ["b1", "a10", "a2", "a", "A02b", "a2-1", "10", "9"];
            Assert.Equal("9|10|a|a2|a2-1|A02b|a10|b1", string.Join('|', names.Order(NaturalPathComparer.Instance)));
        });
    }

    private static MenuSelection SelectFolders(Dictionary<string, int> inFolders) =>
        new([], OneFolder, new Dictionary<string, int>(inFolders, StringComparer.OrdinalIgnoreCase));

    private static void WriteFolderSample(string folder)
    {
        foreach (string name in new[] { "第 10 章.pdf", "第 2 章.PDF", "第 1 章.pdf", "report.docx", "~$report.docx", ".hidden.pdf" })
        {
            File.WriteAllText(Path.Combine(folder, name), name);
        }
        File.SetAttributes(Path.Combine(folder, ".hidden.pdf"), FileAttributes.Hidden);
        Directory.CreateDirectory(Path.Combine(folder, "sub"));
        File.WriteAllText(Path.Combine(folder, "sub", "inner.pdf"), "inner");
    }
}
