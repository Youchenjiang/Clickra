using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Updates.Application;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;
using PdfSharp.Pdf;
using SkiaSharp;

namespace Clickra.Desktop.Tests;

internal static class UiSmokeRunner
{
    private const string CropCommand = "img-crop";

    private sealed record SmokeFixtures(
        string Pdf,
        string Pdf2,
        string EncryptedPdf,
        string Png,
        string Png2,
        string Docx,
        string Xlsx,
        string Pptx,
        string Markdown);

    public static int HandleCliAndCleanup(string[] args, int uiSmokeIdx, string suiteTempRoot)
    {
        string outDir = uiSmokeIdx + 1 < args.Length
            ? args[uiSmokeIdx + 1]
            : Path.Combine(Directory.GetCurrentDirectory(), "tmp", "ui-smoke");
        try
        {
            return RunUiSmoke(outDir);
        }
        finally
        {
            TryDeleteDirectory(suiteTempRoot);
        }
    }

    public static int RunUiSmoke(string outputRoot)
    {
        Directory.CreateDirectory(outputRoot);
        string fixtureDir = Path.Combine(Path.GetTempPath(), $"clickra-ui-smoke-{Guid.NewGuid():N}");
        Directory.CreateDirectory(fixtureDir);

        try
        {
            StartDrawingHost();

            SmokeFixtures fixtures = CreateFixtures(fixtureDir);

            int captured = 0;
            foreach (ThemeVariant theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                string themeName = theme == ThemeVariant.Dark ? "dark" : "light";
                string themeDir = Path.Combine(outputRoot, themeName);
                Directory.CreateDirectory(themeDir);

                if (Application.Current is not null)
                {
                    Application.Current.RequestedThemeVariant = theme;
                }

                captured += CaptureMainWindowTabsAndActions(themeDir, fixtures);
                captured += CaptureNewMarksAndUpdateHint(themeDir, fixtures.Png);
                captured += CaptureCompactStatesAndOptions(themeDir, fixtures.Pdf, fixtures.Png);
            }

            Console.WriteLine($"[UI Smoke] Captured {captured} screenshots under {outputRoot}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[UI Smoke] FAILED: {ex}");
            return 1;
        }
        finally
        {
            TryDeleteDirectory(fixtureDir);
        }
    }

    /// <summary>Starts Avalonia with real Skia drawing, so a window can be saved as a picture.</summary>
    internal static void StartDrawingHost() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false
            })
            .SetupWithoutStarting();

    private static SmokeFixtures CreateFixtures(string fixtureDir)
    {
        string docx = Path.Combine(fixtureDir, "sample.docx");
        File.WriteAllText(docx, "stub");
        string xlsx = Path.Combine(fixtureDir, "sample.xlsx");
        File.WriteAllText(xlsx, "stub");
        string pptx = Path.Combine(fixtureDir, "sample.pptx");
        File.WriteAllText(pptx, "stub");
        string md = Path.Combine(fixtureDir, "sample.md");
        File.WriteAllText(md, "# Smoke\n\nHello");

        return new SmokeFixtures(
            CreateSamplePdf(Path.Combine(fixtureDir, "sample.pdf")),
            CreateSamplePdf(Path.Combine(fixtureDir, "sample2.pdf")),
            CreateSamplePdf(Path.Combine(fixtureDir, "sample_enc.pdf"), password: "smoke"),
            CreateSamplePng(Path.Combine(fixtureDir, "sample.png")),
            CreateSamplePng(Path.Combine(fixtureDir, "sample2.png")),
            docx,
            xlsx,
            pptx,
            md);
    }

    private static int CaptureMainWindowTabsAndActions(string themeDir, SmokeFixtures fixtures)
    {
        int count = 0;
        var vm = new MainWindowViewModel();
        var window = new MainWindow
        {
            DataContext = vm,
            Width = 960,
            Height = 660
        };
        window.Show();

        try
        {
            vm.CurrentPage = MainPage.Convert;
            CaptureWindow(window, Path.Combine(themeDir, "main_tab_convert.png"));
            count++;

            vm.CurrentPage = MainPage.History;
            CaptureWindow(window, Path.Combine(themeDir, "main_tab_history.png"));
            count++;

            vm.CurrentPage = MainPage.Settings;
            CaptureWindow(window, Path.Combine(themeDir, "main_tab_settings.png"));
            count++;

            vm.CurrentPage = MainPage.Convert;
            string[] actionIds =
            [
                "compress-pdf", "merge-pdf", "split-pdf", "pdf2img", "pdf2pptx", "pdf2md", "translate-pdf", "decrypt-pdf", "print-pdf",
                "word2pdf", "excel2pdf", "ppt2pdf", "md2pdf", "md2word", "word2md", "to-traditional",
                "img2pdf", "img-merge", "img-stitch", "rotate-right", CropCommand, "img-compress", "img-to-png", "batch-rename"
            ];

            foreach (string cmd in actionIds)
            {
                OpenActionPage(vm, cmd, ResolveInputsForCommand(cmd, fixtures));
                CaptureWindow(window, Path.Combine(themeDir, $"action_{cmd}.png"));
                count++;
            }
        }
        finally
        {
            window.Close();
        }

        return count;
    }

    /// <summary>The window after an update from 4.6, as on a Mac with a newer version to download.</summary>
    private static int CaptureNewMarksAndUpdateHint(string themeDir, string samplePng)
    {
        SettingsController.LastOpenedVersion = "4.6.0";
        SettingsController.NewFeatureMarks = "";
        var services = new DesktopServices { Platform = DesktopPlatform.MacOS, Releases = new NewerRelease() };
        var vm = new MainWindowViewModel(null, services);
        var window = new MainWindow { DataContext = vm, Width = 960, Height = 660 };
        window.Show();
        try
        {
            vm.Convert.AddFiles([samplePng]);
            CaptureWindow(window, Path.Combine(themeDir, "main_new_marks.png"));
            vm.CurrentPage = MainPage.Settings;
            CaptureWindow(window, Path.Combine(themeDir, "main_settings_macos.png"));
        }
        finally
        {
            window.Close();
        }
        return 2;
    }

    private sealed class NewerRelease : IReleaseCheck
    {
        public Task<string?> FindNewerAsync(string version) => Task.FromResult<string?>("99.1.0");
    }

    private static string[] ResolveInputsForCommand(string cmd, SmokeFixtures fixtures) => cmd switch
    {
        "merge-pdf" => [fixtures.Pdf, fixtures.Pdf2],
        "decrypt-pdf" => [fixtures.EncryptedPdf],
        "word2pdf" or "word2md" or "to-traditional" => [fixtures.Docx],
        "excel2pdf" => [fixtures.Xlsx],
        "ppt2pdf" => [fixtures.Pptx],
        "md2pdf" or "md2word" => [fixtures.Markdown],
        "img-merge" or "img-stitch" => [fixtures.Png, fixtures.Png2],
        "img2pdf" or "img-compress" or "img-to-png" or "rotate-right" or CropCommand => [fixtures.Png],
        _ => [fixtures.Pdf]
    };

    internal static void OpenActionPage(MainWindowViewModel vm, string cmd, string[] inputs)
    {
        if (!vm.Convert.PrepareRerun(cmd, inputs))
        {
            throw new InvalidOperationException($"PrepareRerun returned false for '{cmd}'.");
        }

        if (cmd == "decrypt-pdf" &&
            !string.Equals(vm.Convert.SelectedAction?.Command, cmd, StringComparison.OrdinalIgnoreCase))
        {
            WaitForAsyncActionSelection(vm.Convert, cmd);
        }

        if (!string.Equals(vm.Convert.SelectedAction?.Command, cmd, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Failed to open action page for '{cmd}'.");
        }

        if (cmd == CropCommand) WaitForPicture(vm.Convert.Crop);
    }

    private static void WaitForPicture(CropWorkspaceViewModel crop)
    {
        var sw = Stopwatch.StartNew();
        while (!crop.HasPreview && sw.ElapsedMilliseconds < 3000)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }
    }

    private static void WaitForAsyncActionSelection(ConvertViewModel convertVm, string cmd)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 3000)
        {
            Dispatcher.UIThread.RunJobs();
            ActionItemViewModel? action = convertVm.AvailableActions
                .FirstOrDefault(a => string.Equals(a.Command, cmd, StringComparison.OrdinalIgnoreCase));
            if (action is not null)
            {
                convertVm.SelectAction(action);
                return;
            }
            Thread.Sleep(20);
        }
    }

    [SuppressMessage(
        "SonarQube",
        "S3011",
        Justification = "UI smoke runner invokes internal preview helper without modifying production assemblies on chore branch.")]
    private static int CaptureCompactStatesAndOptions(string themeDir, string samplePdf, string samplePng)
    {
        int count = 0;

        count += CaptureCompactOptionsScreen(themeDir, "compact_options_print", "print-pdf", [samplePdf], vm => vm.PreparePrintOptions(), 760, 620);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_rename", "batch-rename", [samplePdf], vm => vm.PrepareBatchRenameOptions(), 720, 520);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_markdown", "md2pdf", [samplePdf], vm => vm.PrepareMarkdownOptions(), 720, 500);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_split", "split-pdf", [samplePdf], vm => vm.PrepareSplitOptions(), 680, 480);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_pdf2img", "pdf2img", [samplePdf], vm => vm.PreparePdfToImageOptions(), 620, 420);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_crop", CropCommand, [samplePng], vm => vm.PrepareCropOptions(), 760, 620);

        count += CaptureCompactOptionsScreen(themeDir, "compact_state_options", "split-pdf", [samplePdf], vm => vm.PrepareSplitOptions(), 680, 480);

        MethodInfo applyPreview = typeof(CompactProgressViewModel).GetMethod(
            "ApplyPreviewState",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("CompactProgressViewModel.ApplyPreviewState not found.");

        foreach ((string name, CompactWindowState targetState) in new[]
                 {
                     ("compact_state_waiting_engine", CompactWindowState.WaitingForEngine),
                     ("compact_state_missing_office", CompactWindowState.MissingOfficeTool),
                     ("compact_state_processing", CompactWindowState.Processing),
                     ("compact_state_needs_password", CompactWindowState.NeedsPasswordSingle),
                     ("compact_state_succeeded", CompactWindowState.Succeeded),
                     ("compact_state_failed", CompactWindowState.HasFailed)
                 })
        {
            var vm = new CompactProgressViewModel("compress-pdf", [samplePdf]);
            applyPreview.Invoke(vm, [targetState]);

            var win = new CompactProgressWindow
            {
                DataContext = vm,
                Width = 460,
                Height = 280
            };
            win.Show();
            try
            {
                CaptureWindow(win, Path.Combine(themeDir, $"{name}.png"));
                count++;
            }
            finally
            {
                win.Close();
            }
        }

        return count;
    }

    private static int CaptureCompactOptionsScreen(
        string themeDir,
        string fileName,
        string command,
        string[] files,
        Action<CompactProgressViewModel> prepareOptions,
        double width,
        double height)
    {
        var vm = new CompactProgressViewModel(command, files);
        prepareOptions(vm);
        if (vm.Crop is { } crop) WaitForPicture(crop);
        var win = new CompactProgressWindow
        {
            DataContext = vm,
            Width = width,
            Height = height
        };
        win.Show();
        try
        {
            CaptureWindow(win, Path.Combine(themeDir, $"{fileName}.png"));
            return 1;
        }
        finally
        {
            win.Close();
        }
    }

    /// <summary>Saves the window as a PNG. <paramref name="scale"/> draws it sharper, as on a high-DPI display.</summary>
    internal static void CaptureWindow(Window window, string outputPath, double scale = 1)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        int width = Math.Max(1, (int)Math.Ceiling(scale * (window.Bounds.Width > 0 ? window.Bounds.Width : window.Width)));
        int height = Math.Max(1, (int)Math.Ceiling(scale * (window.Bounds.Height > 0 ? window.Bounds.Height : window.Height)));
        using var rtb = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96 * scale, 96 * scale));
        rtb.Render(window);
        rtb.Save(outputPath, new PngBitmapEncoderOptions());

        if (!File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
        {
            throw new InvalidOperationException($"Screenshot '{outputPath}' was empty or not created.");
        }

        using SKBitmap? decoded = SKBitmap.Decode(outputPath);
        if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0 || !HasVisibleVariation(decoded))
        {
            throw new InvalidOperationException($"Screenshot '{outputPath}' rendered blank or uniform content.");
        }
    }

    private static bool HasVisibleVariation(SKBitmap bitmap)
    {
        SKColor first = bitmap.GetPixel(0, 0);
        int stepX = Math.Max(1, bitmap.Width / 40);
        int stepY = Math.Max(1, bitmap.Height / 40);
        for (int y = 0; y < bitmap.Height; y += stepY)
        {
            for (int x = 0; x < bitmap.Width; x += stepX)
            {
                if (bitmap.GetPixel(x, y) != first)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static string CreateSamplePdf(string path, string? password = null)
    {
        using var doc = new PdfDocument();
        doc.AddPage();
        if (!string.IsNullOrEmpty(password))
        {
            doc.SecuritySettings.UserPassword = password;
            doc.SecuritySettings.OwnerPassword = password;
        }
        doc.Save(path);
        return path;
    }

    private static string CreateSamplePng(string path)
    {
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.Clear(System.Drawing.Color.SteelBlue);
        }
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return path;
    }

    internal static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of temp directory.
        }
    }
}
