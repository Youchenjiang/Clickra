using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;
using PdfSharp.Pdf;
using SkiaSharp;

namespace Clickra.Desktop.Tests;

internal static class UiSmokeRunner
{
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
            AppBuilder.Configure<App>()
                .UseSkia()
                .UseHeadless(new AvaloniaHeadlessPlatformOptions
                {
                    UseHeadlessDrawing = false
                })
                .SetupWithoutStarting();

            string samplePdf = CreateSamplePdf(Path.Combine(fixtureDir, "sample.pdf"));
            string samplePdf2 = CreateSamplePdf(Path.Combine(fixtureDir, "sample2.pdf"));
            string sampleEncryptedPdf = CreateSamplePdf(Path.Combine(fixtureDir, "sample_enc.pdf"), password: "smoke");
            string samplePng = CreateSamplePng(Path.Combine(fixtureDir, "sample.png"));
            string samplePng2 = CreateSamplePng(Path.Combine(fixtureDir, "sample2.png"));
            string sampleDocx = Path.Combine(fixtureDir, "sample.docx");
            File.WriteAllText(sampleDocx, "stub");
            string sampleXlsx = Path.Combine(fixtureDir, "sample.xlsx");
            File.WriteAllText(sampleXlsx, "stub");
            string samplePptx = Path.Combine(fixtureDir, "sample.pptx");
            File.WriteAllText(samplePptx, "stub");
            string sampleMd = Path.Combine(fixtureDir, "sample.md");
            File.WriteAllText(sampleMd, "# Smoke\n\nHello");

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

                captured += CaptureMainWindowTabsAndActions(themeDir, samplePdf, samplePdf2, sampleEncryptedPdf, samplePng, samplePng2, sampleDocx, sampleXlsx, samplePptx, sampleMd);
                captured += CaptureCompactStatesAndOptions(themeDir, samplePdf);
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

    private static int CaptureMainWindowTabsAndActions(
        string themeDir,
        string samplePdf,
        string samplePdf2,
        string sampleEncryptedPdf,
        string samplePng,
        string samplePng2,
        string sampleDocx,
        string sampleXlsx,
        string samplePptx,
        string sampleMd)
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
                "compress-pdf", "merge-pdf", "split-pdf", "pdf2img", "translate-pdf", "decrypt-pdf", "print-pdf",
                "word2pdf", "excel2pdf", "ppt2pdf", "md2pdf", "md2word",
                "img2pdf", "img-merge", "img-stitch", "img-compress", "img-to-png", "batch-rename"
            ];

            foreach (string cmd in actionIds)
            {
                string[] inputs = cmd switch
                {
                    "merge-pdf" => [samplePdf, samplePdf2],
                    "decrypt-pdf" => [sampleEncryptedPdf],
                    "word2pdf" => [sampleDocx],
                    "excel2pdf" => [sampleXlsx],
                    "ppt2pdf" => [samplePptx],
                    "md2pdf" or "md2word" => [sampleMd],
                    "img-merge" or "img-stitch" => [samplePng, samplePng2],
                    "img2pdf" or "img-compress" or "img-to-png" => [samplePng],
                    _ => [samplePdf]
                };

                if (!vm.Convert.PrepareRerun(cmd, inputs))
                {
                    throw new InvalidOperationException($"PrepareRerun returned false for '{cmd}'.");
                }

                if (cmd == "decrypt-pdf" && !string.Equals(vm.Convert.SelectedAction?.Command, cmd, StringComparison.OrdinalIgnoreCase))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    while (sw.ElapsedMilliseconds < 3000 &&
                           !string.Equals(vm.Convert.SelectedAction?.Command, cmd, StringComparison.OrdinalIgnoreCase))
                    {
                        Dispatcher.UIThread.RunJobs();
                        ActionItemViewModel? decryptAction = vm.Convert.AvailableActions
                            .FirstOrDefault(a => string.Equals(a.Command, cmd, StringComparison.OrdinalIgnoreCase));
                        if (decryptAction is not null)
                        {
                            vm.Convert.SelectAction(decryptAction);
                            break;
                        }
                        System.Threading.Thread.Sleep(20);
                    }
                }

                if (!string.Equals(vm.Convert.SelectedAction?.Command, cmd, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Failed to open action page for '{cmd}'.");
                }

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

    private static int CaptureCompactStatesAndOptions(string themeDir, string samplePdf)
    {
        int count = 0;

        count += CaptureCompactOptionsScreen(themeDir, "compact_options_print", "print-pdf", [samplePdf], vm => vm.PreparePrintOptions(), 760, 620);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_rename", "batch-rename", [samplePdf], vm => vm.PrepareBatchRenameOptions(), 720, 520);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_markdown", "md2pdf", [samplePdf], vm => vm.PrepareMarkdownOptions(), 720, 500);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_split", "split-pdf", [samplePdf], vm => vm.PrepareSplitOptions(), 680, 480);

        count += CaptureCompactOptionsScreen(themeDir, "compact_state_options", "split-pdf", [samplePdf], vm => vm.PrepareSplitOptions(), 680, 480);

        System.Reflection.MethodInfo applyPreview = typeof(CompactProgressViewModel).GetMethod(
            "ApplyPreviewState",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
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

    private static void CaptureWindow(Window window, string outputPath)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();

        int width = Math.Max(1, (int)Math.Ceiling(window.Bounds.Width > 0 ? window.Bounds.Width : window.Width));
        int height = Math.Max(1, (int)Math.Ceiling(window.Bounds.Height > 0 ? window.Bounds.Height : window.Height));
        using var rtb = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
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

    private static void TryDeleteDirectory(string dir)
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
