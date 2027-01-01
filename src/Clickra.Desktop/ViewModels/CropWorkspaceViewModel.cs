using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Clickra.Core.Modules.Img.Crop.Application;
using Clickra.Core.Rendering;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

/// <summary>
/// 裁切圖片的工作區: one picture at a time with a frame around the part to keep. Every picture can have its own
/// frame; pictures of one size can share one. Pictures without a frame are left out.
/// </summary>
public sealed class CropWorkspaceViewModel : ViewModelBase
{
    private const int PreviewSide = 1600;

    /// <summary>Width ÷ height behind each choice after 自由 and 和原圖一樣.</summary>
    private static readonly double[] FixedRatios = [1, 4.0 / 3, 3.0 / 4, 16.0 / 9, 9.0 / 16];

    private sealed class Picture(string path)
    {
        public string Path { get; } = path;
        public int Width { get; set; }
        public int Height { get; set; }
        public AreaFrame? Frame { get; set; }
    }

    private IReadOnlyList<Picture> _pictures = [];
    private int _index;
    private IImage? _preview;
    private string _message = "";
    private int _ratio;
    private bool _canShareArea;
    private bool _sharesArea;
    private CancellationTokenSource _filesCts = new();
    private CancellationTokenSource _previewCts = new();

    public static IReadOnlyList<string> RatioChoices { get; } =
    [
        Strings.T("ui_crop_ratio_free"), Strings.T("ui_crop_ratio_original"), Strings.T("ui_crop_ratio_square"),
        "4:3", "3:4", "16:9", "9:16",
    ];

    public void SetFiles(IReadOnlyList<string> files)
    {
        Close();
        _pictures = files.Select(file => new Picture(file)).ToList();
        _ratio = 0;
        _canShareArea = _sharesArea = false;
        if (_pictures.Count > 1) _ = CompareSizesAsync(files, _filesCts.Token);
        Show(0);
        OnPropertyChanged(string.Empty);
    }

    /// <summary>Stops loading and frees the picture on screen.</summary>
    public void Close()
    {
        _filesCts.Cancel();
        _filesCts.Dispose();
        _filesCts = new CancellationTokenSource();
        _previewCts.Cancel();
        Preview = null;
        _pictures = [];
        _index = 0;
    }

    // ----- the picture on screen -----
    private Picture? Current => _index < _pictures.Count ? _pictures[_index] : null;

    public IImage? Preview
    {
        get => _preview;
        private set
        {
            var previous = _preview as IDisposable;
            _preview = value;
            Notify(nameof(Preview), nameof(HasPreview), nameof(IsLoading));
            previous?.Dispose();
        }
    }

    public bool HasPreview => _preview is not null;
    public bool IsLoading => !HasPreview && !HasMessage;

    /// <summary>Shown in place of a picture that cannot be cropped.</summary>
    public string Message
    {
        get => _message;
        private set
        {
            _message = value;
            Notify(nameof(Message), nameof(HasMessage), nameof(IsLoading));
        }
    }

    public bool HasMessage => _message.Length > 0;
    public double PictureWidth => Current?.Width ?? 0;
    public double PictureHeight => Current?.Height ?? 0;

    public bool HasSeveral => _pictures.Count > 1;
    public string FileName => Path.GetFileName(Current?.Path ?? "");
    public string PositionText => Strings.F("ui_crop_image_of", ("current", _index + 1), ("total", _pictures.Count));
    public bool CanPrevious => _index > 0;
    public bool CanNext => _index < _pictures.Count - 1;

    public void Previous()
    {
        if (CanPrevious) Show(_index - 1);
    }

    public void Next()
    {
        if (CanNext) Show(_index + 1);
    }

    private void Show(int index)
    {
        _index = index;
        _previewCts.Cancel();
        _previewCts.Dispose();
        _previewCts = new CancellationTokenSource();
        Preview = null;
        Message = "";
        if (Current is { } picture) _ = LoadPreviewAsync(picture, _previewCts.Token);
        NotifyFrame();
        Notify(nameof(FileName), nameof(PositionText), nameof(CanPrevious), nameof(CanNext));
    }

    private async Task LoadPreviewAsync(Picture picture, CancellationToken cancellationToken)
    {
        string problem = Strings.T("ui_crop_cant_open_this_image");
        Bitmap? bitmap = null;
        (int Width, int Height) size = default;
        await Task.Run(() =>
        {
            try
            {
                if (ImagePreviewQuery.HasSeveralPictures(picture.Path))
                {
                    problem = Strings.F("error_image_several_pictures", ("name", Path.GetFileName(picture.Path)));
                    return;
                }
                ImagePreview preview = ImagePreviewQuery.Load(picture.Path, PreviewSide);
                using var png = new MemoryStream(preview.Png);
                bitmap = new Bitmap(png);
                size = (preview.Width, preview.Height);
            }
            catch (Exception)
            {
                // The sentence above says what the person can act on; running the action logs the cause.
            }
        }, CancellationToken.None);

        Dispatcher.UIThread.Post(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                bitmap?.Dispose();
                return;
            }
            if (bitmap is null)
            {
                Message = problem;
                return;
            }
            (picture.Width, picture.Height) = size;
            Notify(nameof(PictureWidth), nameof(PictureHeight));
            Preview = bitmap;
            NotifyFrame();
        });
    }

    // ----- the frame -----
    /// <summary>The part to keep, in pixels of the picture; null while the whole picture is kept.</summary>
    public AreaFrame? Frame
    {
        get => Current?.Frame;
        set
        {
            if (Current is not { Width: > 0 } picture || picture.Frame == value) return;
            AreaFrame? frame = value is { } area && IsPart(area.ToPixels(picture.Width, picture.Height), picture) ? area : null;
            foreach (Picture target in _sharesArea ? _pictures : [picture]) target.Frame = frame;
            NotifyFrame();
        }
    }

    private static bool IsPart(PixelArea area, Picture picture) => area.Width < picture.Width || area.Height < picture.Height;

    public bool HasFrame => Frame is not null;
    public void ClearFrame() => Frame = null;

    /// <summary>How to draw a frame, and then how much it keeps.</summary>
    public string Hint
    {
        get
        {
            if (Current is not { Width: > 0, Frame: { } frame } picture) return Strings.T("ui_crop_drag_to_choose");
            PixelArea area = frame.ToPixels(picture.Width, picture.Height);
            return Strings.F("ui_crop_size", ("width", area.Width), ("height", area.Height));
        }
    }

    public int RatioIndex
    {
        get => _ratio;
        set
        {
            _ratio = Math.Clamp(value, 0, RatioChoices.Count - 1);
            if (Ratio is > 0 and var ratio && Current is { Width: > 0 } picture)
                Frame = (picture.Frame ?? AreaFrame.Whole(picture.Width, picture.Height)).Fit(ratio);
            Notify(nameof(RatioIndex), nameof(Ratio));
        }
    }

    /// <summary>Width ÷ height the frame keeps, or 0 when it can have any shape.</summary>
    public double Ratio => _ratio switch
    {
        0 => 0,
        1 => PictureHeight > 0 ? PictureWidth / PictureHeight : 0,
        _ => FixedRatios[_ratio - 2],
    };

    // ----- one frame for all -----
    /// <summary>Only pictures of one size can share a frame; the same numbers mean something else in any other.</summary>
    public bool CanShareArea => _canShareArea;

    public bool SharesArea
    {
        get => _sharesArea;
        set
        {
            _sharesArea = value && _canShareArea;
            if (_sharesArea)
            {
                AreaFrame? frame = (Current is { Frame: not null } ? Current : _pictures.FirstOrDefault(picture => picture.Frame is not null))?.Frame;
                foreach (Picture picture in _pictures) picture.Frame = frame;
            }
            OnPropertyChanged();
            NotifyFrame();
        }
    }

    private async Task CompareSizesAsync(IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        bool same = false;
        try
        {
            same = await Task.Run(() => ImagePreviewQuery.HaveSameSize(files, cancellationToken), cancellationToken);
        }
        catch (Exception)
        {
            // A file that cannot be read keeps its own message; the others get a frame each.
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (!same || cancellationToken.IsCancellationRequested) return;
            _canShareArea = true;
            OnPropertyChanged(nameof(CanShareArea));
            SharesArea = GetFramed().Count <= 1; // frames drawn in the meantime stay as they are
        });
    }

    // ----- start -----
    private List<Picture> GetFramed() => _pictures.Where(picture => picture.Frame is not null).ToList();

    public bool IsReady => _pictures.Any(picture => picture.Frame is not null);

    public string StartText => IsReady ? Strings.Count("ui_crop_start", GetFramed().Count) : Strings.T("ui_crop_frame_first");

    /// <summary>The pictures that have a frame, in order.</summary>
    public IReadOnlyList<string> GetFiles() => GetFramed().ConvertAll(picture => picture.Path);

    /// <summary>One area per file of <see cref="GetFiles"/>, or a single one they all share.</summary>
    public Dictionary<string, object> BuildOptions()
    {
        // A shared frame is given for a picture that was opened, because only those have a known size.
        IEnumerable<Picture> sources = _sharesArea ? _pictures.Where(picture => picture.Width > 0).Take(1) : GetFramed();
        return ImageCropOptions.Create(sources.Select(picture => CropArea.FromShare(
            picture.Frame!.ToPixels(picture.Width, picture.Height), picture.Width, picture.Height)));
    }

    private void NotifyFrame() => Notify(nameof(Frame), nameof(HasFrame), nameof(Hint), nameof(Ratio), nameof(IsReady), nameof(StartText));

    private void Notify(params string[] names)
    {
        foreach (string name in names) OnPropertyChanged(name);
    }
}
