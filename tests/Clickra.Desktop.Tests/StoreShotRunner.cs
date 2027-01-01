using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Desktop.L10n;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;
using SkiaSharp;

namespace Clickra.Desktop.Tests;

/// <summary>
/// Draws the main window for the Microsoft Store listing (<c>--store-shots &lt;dir&gt; &lt;language&gt;</c>,
/// run for all five languages by scripts/store_shots.ps1). The window reads its language once at start-up,
/// so one run makes the pictures of one language. The sample files are made here and hold no personal data.
/// </summary>
internal static class StoreShotRunner
{
    // 1152 x 720 drawn at 5/3 gives 1920 x 1200; the Store asks for at least 1366 x 768.
    private const double WindowWidth = 1152;
    private const double WindowHeight = 720;
    private const double Scale = 5.0 / 3.0;
    private const int SlideWidth = 960;
    private const int SlideHeight = 540;
    private const int WaitMilliseconds = 30000;
    private const int SettleMilliseconds = 500; // buttons fade to their new colour in 0.1 s

    /// <summary>The start of the file names in packaging/store_assets/screenshots, and the sample files of one language.</summary>
    private sealed record Sample(string Prefix, string Slides, string Report, string Budget, string Paper, string[] Titles);

    private static readonly SKColor[] SlideColors =
        [new(0x2F, 0x5D, 0x8C), new(0x3C, 0x8D, 0x7A), new(0xC9, 0x7B, 0x3A), new(0x7A, 0x5B, 0x9E), new(0xB8, 0x4F, 0x5E), new(0x4A, 0x6F, 0x5B)];

    private static Sample SampleFor(string language) => language switch
    {
        "zh-TW" => new("tw", "產品簡報", "年度報告", "預算表", "研究論文", ["產品簡報", "市場現況", "使用者需求", "解決方法", "時程規劃", "下一步"]),
        "zh-CN" => new("cn", "产品简报", "年度报告", "预算表", "研究论文", ["产品简报", "市场现状", "用户需求", "解决方法", "时间安排", "下一步"]),
        "ja-JP" => new("ja", "製品紹介", "年次報告書", "予算表", "研究論文", ["製品紹介", "市場の現状", "利用者の要望", "解決方法", "スケジュール", "次のステップ"]),
        "ko-KR" => new("ko", "제품 소개", "연간 보고서", "예산표", "연구 논문", ["제품 소개", "시장 현황", "사용자 요구", "해결 방법", "일정", "다음 단계"]),
        "en-US" => new("en", "Product overview", "Annual report", "Budget", "Research paper", ["Product overview", "The market", "What users need", "Our answer", "Timeline", "Next steps"]),
        _ => throw new ArgumentException($"No Store pictures are defined for '{language}'.", nameof(language))
    };

    public static int HandleCliAndCleanup(string[] args, int index, string suiteTempRoot)
    {
        string sampleDir = Path.Combine(Path.GetTempPath(), $"clickra-store-shots-{Guid.NewGuid():N}");
        try
        {
            if (index + 2 >= args.Length)
            {
                throw new ArgumentException("Usage: --store-shots <output directory> <language, e.g. en-US>");
            }

            Directory.CreateDirectory(args[index + 1]);
            Directory.CreateDirectory(sampleDir);
            int count = Capture(args[index + 1], args[index + 2], sampleDir);
            Console.WriteLine($"[Store shots] Saved {count} pictures for {args[index + 2]} under {args[index + 1]}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Store shots] FAILED: {ex}");
            return 1;
        }
        finally
        {
            UiSmokeRunner.TryDeleteDirectory(sampleDir);
            UiSmokeRunner.TryDeleteDirectory(suiteTempRoot);
        }
    }

    private static int Capture(string outputDir, string language, string sampleDir)
    {
        Sample sample = SampleFor(language);
        Environment.SetEnvironmentVariable("CLICKRA_REDUCE_MOTION", "1");
        SettingsController.Language = language;
        SettingsController.LastOpenedVersion = ExternalOpen.AppVersion; // as after a fresh installation: no "new" marks
        SettingsController.MarkdownTheme = MarkdownPdfOptions.ThemeAcademic;
        UiSmokeRunner.StartDrawingHost();
        if (!string.Equals(Strings.Language, language, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The window opened in {Strings.Language}, not {language}.");
        }
        if (Application.Current is not null)
        {
            Application.Current.RequestedThemeVariant = ThemeVariant.Light;
        }

        string slides = CreateSlides(Path.Combine(sampleDir, sample.Slides + ".pdf"), sample.Titles);
        string report = CreateSlides(Path.Combine(sampleDir, sample.Report + ".pdf"), sample.Titles[..4]);
        string budget = CreateSlides(Path.Combine(sampleDir, sample.Budget + ".pdf"), sample.Titles[..2]);
        string paper = Path.Combine(sampleDir, sample.Paper + ".md");
        File.WriteAllText(paper, "# " + sample.Paper);

        var vm = new MainWindowViewModel();
        var window = new MainWindow { DataContext = vm, Width = WindowWidth, Height = WindowHeight };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.Width = WindowWidth; // the window fits itself to the screen when it opens
            window.Height = WindowHeight;
            vm.CurrentPage = MainPage.Convert;
            Save("main");

            vm.Convert.AddFiles([slides]);
            WaitUntil(() => vm.Convert.AvailableActions.Count > 1, "the list of actions");
            Save("actions");

            UiSmokeRunner.OpenActionPage(vm, "split-pdf", [slides]);
            SplitWorkspaceViewModel split = vm.Convert.Split;
            WaitUntil(() => split.Pages.Count == sample.Titles.Length && split.Pages.All(p => p.HasThumbnail), "the pages to split");
            split.Pages[1].ToggleCut();
            split.Pages[3].ToggleCut();
            WaitUntil(() => vm.Convert.CanStart, "splitting to be ready");
            Save("split");

            UiSmokeRunner.OpenActionPage(vm, "merge-pdf", [report, slides, budget]);
            WaitUntil(() => vm.Convert.Order.Items.Count == 3 && vm.Convert.Order.Items.All(i => i.Detail.Length > 0), "the page counts to merge");
            WaitUntil(() => vm.Convert.CanStart, "merging to be ready");
            Save("merge");

            UiSmokeRunner.OpenActionPage(vm, "md2pdf", [paper]);
            WaitUntil(() => vm.Convert.CanStart, "Markdown to be ready");
            Save("markdown");
        }
        finally
        {
            window.Close();
        }
        return 5;

        void Save(string name)
        {
            Settle();
            UiSmokeRunner.CaptureWindow(window, Path.Combine(outputDir, $"{sample.Prefix}-{name}.png"), Scale);
        }
    }

    /// <summary>Lets colour changes finish; a picture taken during one shows a button that looks switched off.</summary>
    private static void Settle()
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < SettleMilliseconds)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(20);
        }
    }

    private static void WaitUntil(Func<bool> isReady, string what)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            if (isReady())
            {
                return;
            }
            if (watch.ElapsedMilliseconds > WaitMilliseconds)
            {
                throw new TimeoutException($"Gave up waiting for {what}.");
            }
            Thread.Sleep(20);
        }
    }

    /// <summary>Slides with a title, lines for the text and a small chart, so the page pictures are easy to tell apart.</summary>
    private static string CreateSlides(string path, string[] titles)
    {
        using SKTypeface typeface = SKFontManager.Default.MatchCharacter(null, SKFontStyle.Bold, [Strings.Language], titles[0][0])
            ?? throw new InvalidOperationException($"This computer has no font for {Strings.Language}.");
        using var font = new SKFont(typeface, 64);
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var line = new SKPaint { Color = new SKColor(0xC9, 0xCE, 0xD6), IsAntialias = true };

        using SKDocument document = SKDocument.CreatePdf(path);
        for (int page = 0; page < titles.Length; page++)
        {
            SKCanvas canvas = document.BeginPage(SlideWidth, SlideHeight);
            using var accent = new SKPaint { Color = SlideColors[page % SlideColors.Length], IsAntialias = true };
            if (page == 0)
            {
                canvas.DrawRect(0, 0, SlideWidth, SlideHeight, accent);
                canvas.DrawText(titles[page], 80, 300, font, white);
            }
            else
            {
                canvas.DrawText(titles[page], 80, 130, font, accent);
                for (int row = 0; row < 4; row++)
                {
                    canvas.DrawRoundRect(80, 210 + row * 60, 380 - row * 45, 22, 11, 11, line);
                }
                for (int bar = 0; bar < 4; bar++)
                {
                    float height = 90 + (bar * 3 + page * 5) % 7 * 28;
                    canvas.DrawRect(560 + bar * 80, 450 - height, 52, height, accent);
                }
            }
            document.EndPage();
        }
        document.Close();
        return path;
    }
}
