using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Clickra.Core.Modules.Img.Crop.Application;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Rendering;
using Clickra.Desktop.Controls;
using Clickra.Desktop.ViewModels;
using SkiaSharp;

namespace Clickra.Desktop.Tests;

static partial class TestSuite
{
    private const string RotateCard = "rotate-right";
    private const string FirstPicture = "a.png";

    public static void RegisterRotateAndCropTests(TestRunner runner)
    {
        runner.Run("Rotate and flip: one card stands for every direction", TestTurnOptions);
        runner.Run("Rotate and flip: with a PDF among the files there is nothing to flip", TestTurnCardWithPdf);
        runner.Run("Crop: pictures of one size share a frame until the user says otherwise", TestCropSharedFrame);
        runner.Run("Crop: pictures of different sizes get a frame each and the rest are left out", TestCropOwnFrames);
        runner.Run("Crop: a file that is no picture says so and cannot be framed", TestCropUnreadablePicture);
        runner.Run("Crop: a chosen shape fits into the picture", TestCropRatio);
        runner.Run("Crop: the frame follows the mouse and the arrow keys", TestAreaSelectorInput);
        runner.Run("Crop: the main window saves only the framed part", TestCropFlow);
        runner.Run("Crop: the small window runs the framed pictures", TestCompactCrop);
    }

    private static string SavePicture(string directory, string name, int width, int height)
    {
        string path = Path.Combine(directory, name);
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.SteelBlue);
        using SKImage image = surface.Snapshot();
        using SKData data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static void RunWithPictures(Action<string> body)
    {
        string directory = Directory.CreateTempSubdirectory("clickra-crop").FullName;
        OutputDirectoryPreference output = SettingsController.OutputDirectory;
        try
        {
            SettingsController.OutputDirectory = new OutputDirectoryPreference(
                OutputDirectoryKind.Custom, Directory.CreateDirectory(Path.Combine(directory, "out")).FullName);
            body(directory);
        }
        finally
        {
            SettingsController.OutputDirectory = output;
            TryDeleteDir(directory);
        }
    }

    private static void TestTurnOptions()
    {
        var options = new ActionOptionsViewModel();
        options.Reset(RotateCard);
        options.CanFlip = true;
        Assert.True(options.IsTurn && options.IsReady && !options.HasDefaults, "A direction is chosen from the start.");

        var resolved = new List<string>();
        for (int index = 0; index < ActionOptionsViewModel.TurnCommands.Count; index++)
        {
            options.TurnIndex = index;
            resolved.Add(options.ResolveCommand(RotateCard));
        }
        Assert.Equal("rotate-right rotate-left rotate-180 flip-horizontal flip-vertical", string.Join(' ', resolved));

        options.SetTargetFromCommand("flip-horizontal");
        Assert.Equal(3, options.TurnIndex);
        Assert.True(resolved.All(command => ConvertActionCatalog.GetCardCommand(command) == RotateCard), "All of them open this card.");
    }

    private static void TestTurnCardWithPdf() => RunWithPictures(directory => RunOnUiThread(_ =>
    {
        string picture = SavePicture(directory, "photo.png", 40, 20);
        string document = CreateValidPdf(Path.Combine(directory, "report.pdf"));
        var convert = new ConvertViewModel();

        Assert.True(convert.PrepareRerun("rotate-left", [picture, document]), "Both files can be rotated.");
        string mixedTitle = convert.SelectedAction!.Name;
        Assert.Equal(RotateCard, convert.SelectedAction.Command);
        Assert.Equal(1, convert.Options.TurnIndex);
        Assert.True(!convert.Options.CanFlip && convert.CanStart, "Pages cannot be flipped.");
        string left = convert.StartButtonText;
        convert.Options.TurnIndex = 0;
        Assert.True(convert.StartButtonText != left, "The start button names the chosen direction.");

        convert.PrepareRerun(RotateCard, [picture]);
        Assert.True(convert.Options.CanFlip, "Pictures can.");
        Assert.True(convert.SelectedAction.Name != mixedTitle, "The card names flipping only where it is offered.");
        return System.Threading.Tasks.Task.CompletedTask;
    }));

    private static void TestCropSharedFrame() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        string[] files = [SavePicture(directory, FirstPicture, 40, 20), SavePicture(directory, "b.png", 40, 20)];
        var crop = new CropWorkspaceViewModel();
        crop.SetFiles(files);
        await WaitUntilAsync(() => crop.HasPreview && crop.CanShareArea, ct);
        Assert.True(crop.SharesArea && !crop.IsReady && crop.GetFiles().Count == 0, "Nothing is cropped before a frame is drawn.");

        crop.Frame = new AreaFrame(10, 5, 30, 15);
        Assert.Equal(2, crop.GetFiles().Count);
        Assert.Equal("25%,25%,50%,50%", crop.BuildOptions()[ImageCropOptions.AreaKey]?.ToString());

        crop.SharesArea = false;
        crop.ClearFrame();
        Assert.Equal(files[1], crop.GetFiles().Single());

        crop.SharesArea = true;
        Assert.Equal(2, crop.GetFiles().Count);
        crop.Frame = AreaFrame.Whole(40, 20);
        Assert.True(!crop.IsReady && !crop.HasFrame, "The whole picture is not a part of it.");
        crop.Close();
    }));

    private static void TestCropOwnFrames() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        string[] files =
        [
            SavePicture(directory, FirstPicture, 40, 20), SavePicture(directory, "b.png", 20, 40), SavePicture(directory, "c.png", 30, 30),
        ];
        var crop = new CropWorkspaceViewModel();
        crop.SetFiles(files);
        await WaitUntilAsync(() => crop.HasPreview, ct);
        crop.Frame = new AreaFrame(0, 0, 20, 20);
        crop.Next();
        await WaitUntilAsync(() => crop.HasPreview, ct);
        Assert.Equal(20.0, crop.PictureWidth);
        Assert.True(!crop.HasFrame && !crop.CanShareArea && crop.CanPrevious && crop.CanNext, "The next picture starts without a frame.");
        crop.Frame = new AreaFrame(0, 10, 20, 20);

        Assert.Equal(string.Join('|', files[..2]), string.Join('|', crop.GetFiles()));
        Assert.Equal("0%,0%,50%,100%;0%,25%,100%,25%", crop.BuildOptions()[ImageCropOptions.AreaKey]?.ToString());
        crop.Close();
    }));

    private static void TestCropUnreadablePicture() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        string broken = Path.Combine(directory, "broken.png");
        File.WriteAllText(broken, "not a picture");
        var crop = new CropWorkspaceViewModel();
        crop.SetFiles([broken]);
        await WaitUntilAsync(() => crop.HasMessage, ct);
        crop.Frame = new AreaFrame(0, 0, 5, 5);
        Assert.True(!crop.IsLoading && !crop.IsReady, "There is nothing to frame.");
        crop.Close();
    }));

    private static void TestCropRatio() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        var crop = new CropWorkspaceViewModel();
        crop.SetFiles([SavePicture(directory, FirstPicture, 40, 20)]);
        await WaitUntilAsync(() => crop.HasPreview, ct);

        crop.RatioIndex = 2; // square
        Assert.Equal(new AreaFrame(10, 0, 30, 20), crop.Frame!);
        crop.RatioIndex = 1; // like the picture
        Assert.Equal(2.0, crop.Ratio);
        crop.RatioIndex = 0;
        Assert.True(crop.Ratio == 0 && crop.HasFrame, "Any shape: the frame stays as it is.");
        crop.Close();
    }));

    private static void TestAreaSelectorInput() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        var crop = new CropWorkspaceViewModel();
        crop.SetFiles([SavePicture(directory, FirstPicture, 40, 20)]);
        await WaitUntilAsync(() => crop.HasPreview, ct);
        var selector = new AreaSelector { Picture = crop.Preview, PictureWidth = 40, PictureHeight = 20 };
        var window = new Window { Width = 420, Height = 220, Content = selector };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Rect picture = selector.PictureBounds;
            Point At(double x, double y) => selector.TranslatePoint(
                new Point(picture.X + picture.Width * x / 40, picture.Y + picture.Height * y / 20), window) ?? default;
            void Drag(Point from, Point to)
            {
                window.MouseDown(from, MouseButton.Left, RawInputModifiers.None);
                window.MouseMove(to, RawInputModifiers.LeftMouseButton);
                window.MouseUp(to, MouseButton.Left, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
            }
            void Expect(AreaFrame expected, string step)
            {
                AreaFrame frame = selector.Frame ?? new AreaFrame(0, 0, 0, 0);
                double off = new[] { frame.Left - expected.Left, frame.Top - expected.Top, frame.Right - expected.Right, frame.Bottom - expected.Bottom }
                    .Max(Math.Abs);
                Assert.True(off < 0.3, $"{step}: expected {expected}, got {selector.Frame}.");
            }

            Drag(At(40, 20), At(30, 10));
            Expect(new AreaFrame(0, 0, 30, 10), "Dragging a corner");
            Drag(At(15, 5), At(20, 12));
            Expect(new AreaFrame(5, 7, 35, 17), "Dragging inside");
            Drag(At(2, 2), At(2, 2));
            Expect(new AreaFrame(5, 7, 35, 17), "A click outside");
            selector.Ratio = 1;
            Drag(At(2, 2), At(6, 8));
            Expect(new AreaFrame(2, 2, 8, 8), "Drawing a square");

            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Expect(new AreaFrame(3, 2, 9, 8), "An arrow key");
            selector.Ratio = 0;
            window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown, null);
            Expect(new AreaFrame(3, 2, 9, 9), "An arrow key with Shift");
        }
        finally
        {
            window.Close();
            crop.Close();
        }
    }));

    private static void TestCropFlow() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        string framed = SavePicture(directory, "framed.png", 40, 20), other = SavePicture(directory, "other.png", 20, 20);
        var convert = new ConvertViewModel();
        convert.AddFiles([framed, other]);
        SelectCommand(convert, ImageCropUseCase.CommandName);
        await WaitUntilAsync(() => convert.Crop.HasPreview, ct);
        Assert.True(convert.IsCropAction && !convert.IsOptionsAction && !convert.CanStart, "A frame has to be drawn first.");

        convert.Crop.Frame = new AreaFrame(10, 5, 30, 15);
        Assert.True(convert.CanStart, "Ready with one frame.");
        await convert.StartConversionAsync();
        await WaitUntilAsync(() => convert.QueueItems[0].IsCompleted, ct);

        Assert.True(convert.QueueItems[0].Entry.Succeeded, "Cropping must succeed.");
        AssertOnlyOutput(directory, 20, 10);
    }));

    private static void TestCompactCrop() => RunWithPictures(directory => RunOnUiThread(async ct =>
    {
        string framed = SavePicture(directory, "framed.png", 40, 20), other = SavePicture(directory, "other.png", 20, 20);
        var compact = new CompactProgressViewModel(ImageCropUseCase.CommandName, [other, framed]);
        compact.PrepareCropOptions();
        Assert.True(compact.IsCropOptions && !compact.CanStartOptions, "The small window waits for a frame.");
        CropWorkspaceViewModel crop = compact.Crop!;
        crop.Next();
        await WaitUntilAsync(() => crop.HasPreview, ct);
        crop.Frame = new AreaFrame(10, 5, 30, 15);
        Assert.True(compact.CanStartOptions, "Ready with one frame.");

        compact.ConfirmOptions();
        Assert.Equal(framed, compact.Files.Single());
        await WaitUntilAsync(() => compact.IsSucceeded, ct);
        AssertOnlyOutput(directory, 20, 10);
    }));

    private static void AssertOnlyOutput(string directory, int width, int height)
    {
        string output = Directory.GetFiles(Path.Combine(directory, "out")).Single();
        using SKCodec codec = SKCodec.Create(output);
        Assert.Equal($"{width} x {height}", $"{codec.Info.Width} x {codec.Info.Height}");
    }
}
