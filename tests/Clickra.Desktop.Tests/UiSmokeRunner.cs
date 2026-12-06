using System;
using System.Collections.Generic;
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

namespace Clickra.Desktop.Tests;

internal static class UiSmokeRunner
{
    public static int Run(string outputRoot)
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
            string samplePng = CreateSamplePng(Path.Combine(fixtureDir, "sample.png"));
            string sampleDocx = Path.Combine(fixtureDir, "sample.docx");
            File.WriteAllText(sampleDocx, "stub");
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

                captured += CaptureMainWindowTabsAndActions(themeDir, samplePdf, samplePng, sampleDocx, sampleMd);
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
            try
            {
                if (Directory.Exists(fixtureDir))
                {
                    Directory.Delete(fixtureDir, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup of temp fixture dir.
            }
        }
    }

    private static int CaptureMainWindowTabsAndActions(
        string themeDir,
        string samplePdf,
        string samplePng,
        string sampleDocx,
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
                string input = cmd switch
                {
                    "word2pdf" or "excel2pdf" or "ppt2pdf" => sampleDocx,
                    "md2pdf" or "md2word" => sampleMd,
                    "img2pdf" or "img-merge" or "img-stitch" or "img-compress" or "img-to-png" => samplePng,
                    _ => samplePdf
                };

                if (!vm.Convert.PrepareRerun(cmd, [input]))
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

        count += CaptureCompactOptionsScreen(themeDir, "compact_options_print", "print-pdf", [samplePdf], 760, 620);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_rename", "batch-rename", [samplePdf], 720, 520);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_markdown", "md2pdf", [samplePdf], 720, 500);
        count += CaptureCompactOptionsScreen(themeDir, "compact_options_split", "split-pdf", [samplePdf], 680, 480);

        var stateProperty = typeof(CompactProgressViewModel).GetProperty(nameof(CompactProgressViewModel.State))
            ?? throw new InvalidOperationException("CompactProgressViewModel.State property not found.");

        foreach ((string name, CompactWindowState targetState) in new[]
                 {
                     ("compact_state_options", CompactWindowState.Options),
                     ("compact_state_waiting_engine", CompactWindowState.WaitingForEngine),
                     ("compact_state_missing_office", CompactWindowState.MissingOfficeTool),
                     ("compact_state_processing", CompactWindowState.Processing),
                     ("compact_state_needs_password", CompactWindowState.NeedsPassword),
                     ("compact_state_succeeded", CompactWindowState.Succeeded),
                     ("compact_state_failed", CompactWindowState.HasFailed)
                 })
        {
            var vm = new CompactProgressViewModel("compress-pdf", [samplePdf]);
            stateProperty.SetValue(vm, targetState);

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
        double width,
        double height)
    {
        var vm = new CompactProgressViewModel(command, files);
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
    }

    private static string CreateSamplePdf(string path)
    {
        using var doc = new PdfDocument();
        doc.AddPage();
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
}
