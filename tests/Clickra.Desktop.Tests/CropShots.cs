// Temporary, test branch only: pictures of the new screens.
using System.Diagnostics;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Rendering;
using Clickra.Desktop.ViewModels;
using Clickra.Desktop.Views;
using SkiaSharp;

namespace Clickra.Desktop.Tests;

internal static class CropShots
{
    internal static void Init()
    {
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "--crop-shots");
        if (at < 0) return;
        try { Run(args[at + 1], args[at + 2]); Environment.Exit(0); }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.Exit(1); }
    }

    private static void Run(string output, string language)
    {
        Directory.CreateDirectory(output);
        string dir = Directory.CreateTempSubdirectory("shots").FullName;
        Environment.SetEnvironmentVariable("CLICKRA_DATA_DIR", Path.Combine(dir, "data"));
        Environment.SetEnvironmentVariable("CLICKRA_REDUCE_MOTION", "1");
        SettingsController.Language = language;
        UiSmokeRunner.StartDrawingHost();
        Application.Current!.RequestedThemeVariant = ThemeVariant.Light;
        string[] photos = [Photo(Path.Combine(dir, "IMG_2041.jpg"), 0), Photo(Path.Combine(dir, "IMG_2042.jpg"), 1), Photo(Path.Combine(dir, "IMG_2043.jpg"), 2)];

        var compact = new CompactProgressViewModel("img-crop", [photos[0]]);
        compact.PrepareCropOptions();
        var small = new CompactProgressWindow { DataContext = compact, Width = 760, Height = 620 };
        small.Show();
        Wait(() => compact.Crop!.HasPreview);
        Save(small, "small-start");
        compact.Crop!.Frame = new AreaFrame(820, 420, 2860, 1950);
        Save(small, "small-framed");
        compact.Crop.RatioIndex = 2;
        Save(small, "small-square");
        Application.Current.RequestedThemeVariant = ThemeVariant.Dark;
        Save(small, "small-dark");
        Application.Current.RequestedThemeVariant = ThemeVariant.Light;
        small.Close();

        var vm = new MainWindowViewModel();
        var window = new MainWindow { DataContext = vm, Width = 960, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.Width = 960; window.Height = 700;
        vm.CurrentPage = MainPage.Convert;
        vm.Convert.AddFiles(photos);
        Wait(() => vm.Convert.AvailableActions.Count > 3);
        Save(window, "main-actions");
        UiSmokeRunner.OpenActionPage(vm, "rotate-right", photos);
        Save(window, "main-turn");
        UiSmokeRunner.OpenActionPage(vm, "img-crop", photos);
        Wait(() => vm.Convert.Crop is { HasPreview: true, CanShareArea: true });
        vm.Convert.Crop.Frame = new AreaFrame(820, 420, 2860, 1950);
        Save(window, "main-crop");
        window.Width = 760; window.Height = 520;
        Save(window, "main-crop-smallest");
        UiSmokeRunner.OpenActionPage(vm, "rotate-right", photos);
        Save(window, "main-turn-smallest");
        window.Width = 960; window.Height = 900;
        vm.CurrentPage = MainPage.Settings;
        Save(window, "settings");
        var expand = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Avalonia.Controls.Button>().FirstOrDefault(b => b.Name == "MenuExpandButton");
        expand?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Save(window, "settings-menu");
        window.Close();

        void Save(Avalonia.Controls.Window target, string name)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 500) { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); Thread.Sleep(20); }
            UiSmokeRunner.CaptureWindow(target, Path.Combine(output, $"{language}-{name}.png"), 1.5);
        }
    }

    private static void Wait(Func<bool> ready)
    {
        var watch = Stopwatch.StartNew();
        while (!ready())
        {
            if (watch.ElapsedMilliseconds > 20000) throw new TimeoutException();
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(20);
        }
    }

    private static string Photo(string path, int seed)
    {
        const int w = 4032, h = 3024;
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        SKCanvas c = surface.Canvas;
        using var sky = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 2000), [new SKColor(0x2C, 0x5F, 0x9E), new SKColor(0xF6, 0xC6, 0x8E)], SKShaderTileMode.Clamp) };
        c.DrawRect(0, 0, w, h, sky);
        using var sun = new SKPaint { Color = new SKColor(0xFF, 0xF1, 0xC9), IsAntialias = true };
        c.DrawCircle(1950 + seed * 300, 1150, 190, sun);
        (int y, uint color, double f)[] hills = [(1500, 0xFF7C8FB5, 2.1), (1750, 0xFF4F6C93, 3.3), (2050, 0xFF2F4C6B, 1.7)];
        foreach (var hill in hills)
        {
            using var path2 = new SKPath();
            path2.MoveTo(0, h);
            for (int x = 0; x <= w; x += 16)
                path2.LineTo(x, (float)(hill.y - 260 * Math.Abs(Math.Sin(x * hill.f / w * Math.PI + seed)) - 60 * Math.Sin(x / 130.0)));
            path2.LineTo(w, h);
            using var paint = new SKPaint { Color = new SKColor(hill.color), IsAntialias = true };
            c.DrawPath(path2, paint);
        }
        using var lake = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 2350), new SKPoint(0, h), [new SKColor(0xD8, 0xA8, 0x86), new SKColor(0x1E, 0x35, 0x52)], SKShaderTileMode.Clamp) };
        c.DrawRect(0, 2350, w, h - 2350, lake);
        using SKImage image = surface.Snapshot();
        using SKData data = image.Encode(SKEncodedImageFormat.Jpeg, 92);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }
}
