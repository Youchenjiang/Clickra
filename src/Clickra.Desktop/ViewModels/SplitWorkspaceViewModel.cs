using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

/// <summary>One page tile: thumbnail, number, which part it belongs to, and the gap after it.</summary>
public sealed class SplitPageViewModel(SplitWorkspaceViewModel owner, int number) : ViewModelBase
{
    private IImage? _thumbnail;
    private int _part;
    private bool _cutAfter;
    private double _aspect = 297.0 / 210.0; // height ÷ width; A4 portrait until the page is drawn

    /// <summary>Every tile is 108 high and as wide as the page's shape (spec 4.6): A4 portrait about 76, a 16:9 slide
    /// 192, so a landscape slide is not shrunk into a portrait box. Rows stay level because the height is fixed.</summary>
    public const double TileHeight = 108;
    public double TileWidth => Math.Clamp(Math.Round(TileHeight / _aspect), 60, 192);

    public int Number { get; } = number;
    public IImage? Thumbnail
    {
        get => _thumbnail;
        set
        {
            _thumbnail = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasThumbnail));
            if (value is { Size: { Width: > 0, Height: > 0 } size })
            {
                Aspect = size.Height / size.Width;
                owner.AdoptAspect(this); // pages not drawn yet take this shape, so the row does not jump page by page
            }
        }
    }

    internal double Aspect
    {
        get => _aspect;
        set
        {
            if (Math.Abs(_aspect - value) < 0.001) return;
            _aspect = value;
            OnPropertyChanged(nameof(TileWidth));
        }
    }
    public bool HasThumbnail => _thumbnail is not null;
    /// <summary>1-based part number; bands alternate two colours so neighbouring parts are told apart.</summary>
    public int Part { get => _part; set { _part = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsOddPart)); OnPropertyChanged(nameof(PartText)); } }
    public bool IsOddPart => _part % 2 != 0;
    public string PartText => Strings.F("ui_split_part", ("part", _part));
    public bool CutAfter { get => _cutAfter; set { _cutAfter = value; OnPropertyChanged(); OnPropertyChanged(nameof(GapTip)); } }
    public bool HasGap => Number < owner.TotalPages;
    /// <summary>Every gap can be clicked on a single file; in 每一頁／每 N 頁 that switches to custom cuts first.</summary>
    public bool CanEditGap => owner.IsSingleFile;
    public string GapTip => Strings.F(CutAfter ? "ui_split_gap_remove" : "ui_split_gap_add", ("page", Number));

    public void ToggleCut() => owner.ToggleCut(this);
    public void OpenPreview() => owner.OpenPreview(this);
    internal void RefreshGap() => OnPropertyChanged(nameof(CanEditGap));
}

/// <summary>
/// PDF 分割的工作區 (spec 4.6): three ways to split, page thumbnails with clickable gaps for custom cuts,
/// a colour band showing which part each page goes to, and the number of parts on the start button.
/// Custom cuts work on one file; with several PDFs only 「每一頁一份」 and 「每 N 頁一份」 apply.
/// </summary>
public sealed class SplitWorkspaceViewModel : ViewModelBase
{
    private int _mode = 1;
    private int _pagesPerPart = 2;
    private int _totalPages;
    private int _fileCount;
    private string _message = "";
    private string? _missingGlyphWarningText;
    private CancellationTokenSource? _thumbnailsCts;
    private readonly SortedSet<int> _cuts = []; // cut after these page numbers
    private readonly (string Before, string After) _everyPagesAround = Strings.Around("ui_split_every_n_pages_sentence", "n");

    public ObservableCollection<SplitPageViewModel> Pages { get; } = [];

    public int TotalPages => _totalPages;
    public bool IsSingleFile => _fileCount == 1;
    public string? MissingGlyphWarningText
    {
        get => _missingGlyphWarningText;
        private set
        {
            if (string.Equals(_missingGlyphWarningText, value, StringComparison.Ordinal)) return;
            _missingGlyphWarningText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasMissingGlyphWarning));
        }
    }
    public bool HasMissingGlyphWarning => !string.IsNullOrEmpty(_missingGlyphWarningText);

    /// <summary>0 = 自訂切點, 1 = 每一頁一份, 2 = 每 N 頁一份.</summary>
    public int Mode
    {
        get => _mode;
        set
        {
            if (value is < 0 or > 2 || value == _mode) return;
            if (value == 0 && !IsSingleFile) return; // custom cuts need one file
            _mode = value;
            ConvertedToCustom = false;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCustom));
            OnPropertyChanged(nameof(IsFixed));
            OnPropertyChanged(nameof(Hint));
            foreach (SplitPageViewModel page in Pages) page.RefreshGap();
            Recompute();
        }
    }
    public bool IsCustom => _mode == 0;
    public bool IsFixed => _mode == 2;

    public int PagesPerPart
    {
        get => _pagesPerPart;
        set
        {
            int clamped = Math.Clamp(value, 1, Math.Max(1, _totalPages));
            if (clamped == _pagesPerPart) return;
            _pagesPerPart = clamped;
            OnPropertyChanged();
            Recompute();
        }
    }

    public string Hint => _mode switch
    {
        0 => Strings.T("ui_split_click_between_pages_to_add"),
        1 => IsSingleFile ? Strings.T("ui_split_each_page_becomes_its_own") : Strings.F("ui_split_hint_each_page_many", ("count", _fileCount)),
        _ => IsSingleFile ? Strings.T("ui_split_click_between_pages_to_change") : Strings.F("ui_split_hint_fixed_many", ("count", _fileCount)),
    };

    /// <summary>Shown instead of the thumbnails (several files, or the PDF cannot be read).</summary>
    public string Message { get => _message; private set { _message = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasMessage)); } }
    public bool HasMessage => _message.Length > 0;

    public int PartCount { get; private set; }

    /// <summary>Custom mode with no cut yet would give one part, the same file again.</summary>
    public bool IsReady => !(IsCustom && _cuts.Count == 0);
    public string BlockingText => IsCustom && _cuts.Count == 0 ? Strings.T("ui_split_add_a_split_between_pages") : "";
    /// <summary>「每」 and 「頁一份」 around the page-count box, from one sentence 「每 {n} 頁一份」.</summary>
    public string EveryPagesBefore => _everyPagesAround.Before;
    public string EveryPagesAfter => _everyPagesAround.After;

    public string StartText => IsSingleFile && PartCount > 0 ? Strings.Count("ui_split_start_parts", PartCount) : Strings.T("ui_split_split");

    public void SetFiles(IReadOnlyList<string> files)
    {
        _thumbnailsCts?.Cancel();
        ClosePreview();
        ConvertedToCustom = false;
        _file = files.Count == 1 ? files[0] : "";
        _fileCount = files.Count;
        _cuts.Clear();
        Pages.Clear();
        _mode = IsSingleFile ? 0 : 1;
        _pagesPerPart = 2;
        _totalPages = 0;
        Message = "";

        if (IsSingleFile)
        {
            try { _totalPages = PdfPageCountQuery.Get(files[0]); }
            catch { _totalPages = 0; }
            if (_totalPages <= 0)
            {
                Message = PdfPageCountQuery.IsPasswordProtected(files[0])
                    ? Strings.T("ui_split_this_pdf_has_a_password")
                    : Strings.T("ui_split_cant_read_the_pages_of");
                _mode = 1;
            }
            for (int i = 1; i <= _totalPages; i++) Pages.Add(new SplitPageViewModel(this, i));
            if (_totalPages > 0) LoadThumbnails(files[0]);
        }
        else
        {
            Message = Strings.F("ui_split_many_files", ("count", files.Count));
        }

        OnPropertyChanged(string.Empty);
        Recompute();
    }

    /// <summary>
    /// Adds or removes the cut after a page. In 每一頁一份／每 N 頁一份 the current cuts are kept as custom cuts
    /// first, so one exception (e.g. "these two pages stay together") does not mean starting over.
    /// </summary>
    internal void ToggleCut(SplitPageViewModel page)
    {
        if (!IsSingleFile || !page.HasGap) return;
        if (!IsCustom)
        {
            _cuts.Clear();
            foreach (SplitPageViewModel p in Pages) if (p.CutAfter) _cuts.Add(p.Number);
            _mode = 0;
            ConvertedToCustom = true;
            OnPropertyChanged(nameof(Mode));
            OnPropertyChanged(nameof(IsCustom));
            OnPropertyChanged(nameof(IsFixed));
            OnPropertyChanged(nameof(Hint));
        }
        if (!_cuts.Remove(page.Number)) _cuts.Add(page.Number);
        Recompute();
        RefreshPreviewTexts();
    }

    private bool _convertedToCustom;
    /// <summary>Shown once after a gap click switched from 每 N 頁 to custom cuts.</summary>
    public bool ConvertedToCustom { get => _convertedToCustom; private set { _convertedToCustom = value; OnPropertyChanged(); } }

    // ----- 放大預覽 (spec 4.6, canvas ZoomFull): double-click a page; it covers the whole content area -----
    // ← → turn pages, Esc closes, Ctrl+wheel zooms. Zoom 1 = 整頁 (the whole page fits, the default); the steps are
    // ×1.25 like the 3.x preview, up to ×8; 符合寬度 is the zoom where the page fills the width.
    private string _file = "";
    private SplitPageViewModel? _preview;
    private CancellationTokenSource? _previewCts;
    private int _renderedWidth;
    private int _requestedRenderWidth;
    private const int PreviewBaseRenderWidth = 1600;
    private const int PreviewMaxRenderWidth = 4800;

    public ZoomPreviewViewModel Zoom { get; } = new();

    public bool IsPreviewOpen => Zoom.IsOpen;
    public IImage? PreviewImage
    {
        get => Zoom.Image;
        private set { Zoom.Image = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasPreviewImage)); }
    }
    public bool HasPreviewImage => Zoom.HasImage;
    public string PreviewTitle => Zoom.Title;
    public string PreviewPartText => Zoom.SubTitle;
    public bool PreviewHasGap => _preview?.HasGap == true;
    public bool PreviewIsCut => _preview?.CutAfter == true;

    public double PreviewPageWidth => Zoom.PageWidth;
    public double PreviewPageHeight => Zoom.PageHeight;
    public string PreviewZoomText => Zoom.ZoomText;

    public void TogglePreviewFit() => Zoom.ToggleFit();
    public void ZoomInPreview() => Zoom.ZoomIn();
    public void ZoomOutPreview() => Zoom.ZoomOut();

    public void DisposeThumbnails()
    {
        _thumbnailsCts?.Cancel();
        _thumbnailsCts?.Dispose();
        _thumbnailsCts = null;
        ClosePreview();
        if (Zoom.Image is IDisposable zoomImg)
        {
            zoomImg.Dispose();
            Zoom.Image = null;
        }
        foreach (SplitPageViewModel page in Pages)
        {
            if (page.Thumbnail is IDisposable img)
            {
                img.Dispose();
            }
            page.Thumbnail = null;
        }
        Pages.Clear();
    }

    internal void SetPreviewViewport(double width, double height, double renderScaling)
    {
        Zoom.SetViewport(width, height, renderScaling);
        EnsurePreviewResolution();
    }

    internal void OpenPreview(SplitPageViewModel page)
    {
        bool wasOpen = Zoom.IsOpen;
        _preview = page;
        if (!wasOpen) Zoom.SetZoom(1);
        _renderedWidth = 0;
        _requestedRenderWidth = 0;

        Zoom.Aspect = page.Aspect;
        Zoom.Image = page.Thumbnail;
        Zoom.Title = Strings.F("ui_preview_page_of", ("page", page.Number), ("total", _totalPages));
        Zoom.SubTitle = Strings.F("ui_preview_part_of", ("part", page.Part), ("total", PartCount));
        Zoom.CanPrevious = page.Number > 1;
        Zoom.CanNext = page.Number < _totalPages;
        Zoom.HasCustomAction = page.HasGap;
        Zoom.CustomActionText = Strings.T("ui_preview_split_after_this_page");
        Zoom.CustomActionActiveText = Strings.T("ui_preview_split_after_this_page_2");
        Zoom.CustomActionTooltip = Strings.T("ui_preview_click_again_to_remove_the");
        Zoom.IsCustomActionActive = page.CutAfter;
        Zoom.OnPrevious = PreviousPage;
        Zoom.OnNext = NextPage;
        Zoom.OnClose = ClosePreview;
        Zoom.OnCustomAction = TogglePreviewCut;
        Zoom.OnResolutionChanged = EnsurePreviewResolution;
        Zoom.IsOpen = true;

        OnPropertyChanged(nameof(IsPreviewOpen));
        RefreshPreviewTexts();
        int initialWidth = ComputeTargetRenderWidth();
        RenderPreview(initialWidth);
    }

    private int ComputeTargetRenderWidth()
    {
        double needed = Math.Max(PreviewBaseRenderWidth, Zoom.NeededRenderWidth);
        return (int)Math.Clamp(Math.Ceiling(needed / 400.0) * 400, PreviewBaseRenderWidth, PreviewMaxRenderWidth);
    }

    /// <summary>Renders again, larger, when zooming in or high-DPI scaling would show the current image blurred.</summary>
    private void EnsurePreviewResolution()
    {
        if (_preview is null || !Zoom.IsOpen) return;
        int currentTarget = Math.Max(_renderedWidth, _requestedRenderWidth);
        if (currentTarget <= 0) return;
        double needed = Zoom.NeededRenderWidth;
        if (needed <= currentTarget * 1.05 || currentTarget >= PreviewMaxRenderWidth) return;
        int width = ComputeTargetRenderWidth();
        if (width > currentTarget)
        {
            RenderPreview(width);
        }
    }

    private void RenderPreview(int width)
    {
        if (_preview is null) return;
        _requestedRenderWidth = width;
        _previewCts?.Cancel();
        var cts = new CancellationTokenSource();
        _previewCts = cts;
        string file = _file;
        int number = _preview.Number;
        _ = Task.Run(() =>
        {
            IImage? image = Render(file, number, width, null);
            if (image is null || cts.IsCancellationRequested) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (cts.IsCancellationRequested || _preview?.Number != number) return;
                _renderedWidth = width;
                PreviewImage = image;
            });
        }, cts.Token);
    }

    public void PreviousPage() => MovePreview(-1);
    public void NextPage() => MovePreview(1);
    public void ClosePreview()
    {
        _previewCts?.Cancel();
        _preview = null;
        _renderedWidth = 0;
        _requestedRenderWidth = 0;
        PreviewImage = null;
        Zoom.IsOpen = false;
        OnPropertyChanged(nameof(IsPreviewOpen));
    }
    public void TogglePreviewCut()
    {
        if (_preview is not null) ToggleCut(_preview);
        RefreshPreviewTexts();
    }

    private void MovePreview(int step)
    {
        if (_preview is null) return;
        int index = Math.Clamp(_preview.Number - 1 + step, 0, Pages.Count - 1);
        if (Pages[index] != _preview) OpenPreview(Pages[index]);
    }

    private void RefreshPreviewTexts()
    {
        OnPropertyChanged(nameof(PreviewTitle));
        OnPropertyChanged(nameof(PreviewPartText));
        OnPropertyChanged(nameof(PreviewHasGap));
        OnPropertyChanged(nameof(PreviewIsCut));
    }

    public Dictionary<string, object> BuildOptions() => new(StringComparer.Ordinal)
    {
        [SplitPdfUseCase.PagesOptionKey] = PdfSplitSpecBuilder.BuildSegmentSpec(_mode, _pagesPerPart, _totalPages, Segments()),
    };

    private List<(int Start, int End)> Segments()
    {
        var segments = new List<(int, int)>();
        int start = 1;
        foreach (int cut in _cuts)
        {
            segments.Add((start, cut));
            start = cut + 1;
        }
        if (_totalPages >= start) segments.Add((start, _totalPages));
        return segments;
    }

    private void Recompute()
    {
        int part = 1;
        for (int i = 0; i < Pages.Count; i++)
        {
            SplitPageViewModel page = Pages[i];
            bool cut = _mode switch
            {
                0 => _cuts.Contains(page.Number),
                1 => true,
                _ => page.Number % _pagesPerPart == 0,
            };
            page.Part = part;
            page.CutAfter = cut && page.HasGap;
            if (cut) part++;
        }

        PartCount = _totalPages <= 0 ? 0 : _mode switch
        {
            0 => _cuts.Count + 1,
            1 => _totalPages,
            _ => (_totalPages + _pagesPerPart - 1) / _pagesPerPart,
        };
        OnPropertyChanged(nameof(PartCount));
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(BlockingText));
        OnPropertyChanged(nameof(StartText));
    }

    /// <summary>Gives the shape of a drawn page to the following pages that are not drawn yet.</summary>
    internal void AdoptAspect(SplitPageViewModel drawn)
    {
        for (int i = drawn.Number; i < Pages.Count; i++)
            if (!Pages[i].HasThumbnail) Pages[i].Aspect = drawn.Aspect;
    }

    /// <summary>Thumbnails are rendered one by one in the background (spec 4.6: only this area scrolls).</summary>
    private void LoadThumbnails(string file)
    {
        var cts = new CancellationTokenSource();
        _thumbnailsCts = cts;
        MissingGlyphWarningText = null;
        List<SplitPageViewModel> pages = Pages.ToList();
        _ = Task.Run(() =>
        {
            var accumulatedMissing = new HashSet<Clickra.Core.Rendering.MissingGlyphScript>();
            foreach (SplitPageViewModel page in pages)
            {
                if (cts.IsCancellationRequested) return;
                // Like the 3.x splitter: draw at 660 px (the word overlay needs room for readable text, at 160 px
                // the words shrink to 3 px and run into each other), then scale down to the tile.
                IImage? image = Render(file, page.Number, ThumbnailRenderWidth, ThumbnailDecodeHeight, out var outcome);
                if (outcome.Status == Clickra.Core.Rendering.PdfRenderStatus.RendererUnavailable)
                {
                    string unavailableMsg = Strings.T("ui_pdf_renderer_unavailable");
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!cts.IsCancellationRequested) MissingGlyphWarningText = unavailableMsg;
                    });
                    return;
                }
                if (outcome.HasMissingGlyphs)
                {
                    bool added = false;
                    foreach (var script in outcome.MissingScripts)
                    {
                        if (accumulatedMissing.Add(script)) added = true;
                    }
                    if (added)
                    {
                        string warning = Clickra.Core.Rendering.MissingGlyphWarningFormatter.FormatUiWarning(
                            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language,
                            accumulatedMissing);
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (!cts.IsCancellationRequested) MissingGlyphWarningText = warning;
                        });
                    }
                }
                if (image is null) return; // rendering is not available here: keep the numbered tiles
                Dispatcher.UIThread.Post(() => page.Thumbnail = image);
            }
        }, cts.Token);
    }

    private const int ThumbnailRenderWidth = 660;
    private const int ThumbnailDecodeHeight = 216; // the 108 px tile at 200 % scaling

    /// <summary>Renders a page at <paramref name="size"/> px wide and, when <paramref name="decodeHeight"/> is given, keeps
    /// a high-quality copy scaled to that height (the tile's), so dozens of tiles do not hold full-size bitmaps and a
    /// landscape slide keeps enough pixels for its wider tile.</summary>
    private static IImage? Render(string file, int pageNumber, int size, int? decodeHeight) =>
        Render(file, pageNumber, size, decodeHeight, out _);

    private static IImage? Render(
        string file,
        int pageNumber,
        int size,
        int? decodeHeight,
        out Clickra.Core.Rendering.PdfPageRenderOutcome outcome)
    {
        outcome = new Clickra.Core.Rendering.PdfPageRenderOutcome(
            null,
            Clickra.Core.Rendering.PdfRenderStatus.Failed,
            new HashSet<Clickra.Core.Rendering.MissingGlyphScript>());
        try
        {
            outcome = PdfPageThumbnailQuery.RenderPageWithDiagnostics(file, pageNumber, size);
            using Clickra.Core.Rendering.IBitmapImage? bitmap = outcome.Image;
            if (bitmap is null) return null;

            int? decodeWidth = decodeHeight is int h && bitmap.Height > 0
                ? Math.Min(bitmap.Width, (int)Math.Ceiling((double)h * bitmap.Width / bitmap.Height))
                : null;
            using var stream = new MemoryStream();
            Clickra.Core.Rendering.BitmapServiceProvider.Current.SaveToStream(
                bitmap,
                stream,
                Clickra.Core.Rendering.ClickraImageFormat.Png);
            stream.Position = 0;
            return decodeWidth is int width
                ? Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, width, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality)
                : new Avalonia.Media.Imaging.Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }
}
