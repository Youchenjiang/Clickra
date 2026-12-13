using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Desktop.L10n;

namespace Clickra.Desktop.ViewModels;

public sealed class PrintCellViewModel
{
    public int PageNumber { get; }
    public PrintRect Cell { get; }
    public PrintRect Page { get; }
    public IImage? Thumbnail { get; set; }

    public PrintCellViewModel(int pageNumber, PrintRect cell, PrintRect page)
    {
        PageNumber = pageNumber;
        Cell = cell;
        Page = page;
    }
}

public sealed class PrintSheetViewModel
{
    public event Action? Invalidated;
    public float WidthPt { get; }
    public float HeightPt { get; }
    public bool Landscape { get; }
    public bool IsBack { get; }
    public bool Overflows { get; }
    public bool PageBorder { get; }
    public int PagesPerSheet { get; }
    public IReadOnlyList<PrintCellViewModel> Cells { get; }

    public PrintSheetViewModel(PrintSheet sheet, float widthPt, float heightPt, bool pageBorder, int pagesPerSheet)
    {
        WidthPt = widthPt;
        HeightPt = heightPt;
        Landscape = sheet.Landscape;
        IsBack = sheet.IsBack;
        Overflows = sheet.Cells.Any(c => c.Overflows);
        PageBorder = pageBorder;
        PagesPerSheet = pagesPerSheet;
        Cells = sheet.Cells.Select(c => new PrintCellViewModel(c.PageNumber, c.Cell, c.Page)).ToList();
    }

    public void NotifyInvalidated() => Invalidated?.Invoke();
}

public sealed class PrintPreviewFileItem
{
    public string FilePath { get; }
    public string FileName { get; }
    public int TotalPages { get; }
    public int SelectedPagesCount { get; }
    public IReadOnlyList<PrintSheetViewModel> Sheets { get; }
    public IReadOnlyList<PrintSheet> PlannedSheets { get; }

    public PrintPreviewFileItem(
        string filePath,
        int totalPages,
        int selectedPagesCount,
        IReadOnlyList<PrintSheetViewModel> sheets,
        IReadOnlyList<PrintSheet> plannedSheets)
    {
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        TotalPages = totalPages;
        SelectedPagesCount = selectedPagesCount;
        Sheets = sheets;
        PlannedSheets = plannedSheets;
    }
}

public sealed class PrintPreviewViewModel : ViewModelBase
{
    private IReadOnlyList<string> _filePaths = Array.Empty<string>();
    private IReadOnlyList<PrintPreviewFileItem> _files = Array.Empty<PrintPreviewFileItem>();
    private int _currentFileIndex;
    private int _currentSheetIndex;

    private int _copies = 1;
    private int _pagesPerSheet = 1;
    private bool _isDuplex;
    private bool _hasPrinters = true;
    private string _paperName = "A4";
    private bool _darkenText;
    private bool _grayscale;

    private CancellationTokenSource? _renderCts;
    private readonly Dictionary<(string File, int Page, bool Darken, bool Grayscale), IImage> _thumbnailCache = new();
    private readonly LinkedList<(string File, int Page, bool Darken, bool Grayscale)> _thumbnailLruList = new();
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S9422", Justification = "Project targets .NET 8.0 where System.Threading.Lock is not available.")]
    private readonly object _thumbnailLock = new();
    private const int MaxThumbnailCacheSize = 48;
    private const string CountParam = "count";

    private static readonly ConcurrentDictionary<(string Path, DateTime LastWriteUtc), IReadOnlyList<PrintPageSize>> _pageSizesCache = new();
    private CancellationTokenSource? _updateCts;
    private string? _missingGlyphWarningText;

    public ZoomPreviewViewModel Zoom { get; } = new();
    public bool IsPreviewOpen => Zoom.IsOpen;
    private CancellationTokenSource? _zoomCts;
    private int _zoomVersion;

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

    public Func<string, string?, PrintPageSizesResult>? CustomPageSizesReader { get; set; }

    public bool HasMultipleFiles => _files.Count > 1;
    public int FileCount => _files.Count;

    public int CurrentFileIndex
    {
        get => _currentFileIndex;
        private set
        {
            if (_currentFileIndex != value)
            {
                _currentFileIndex = value;
                _currentSheetIndex = 0;
                NotifyFileAndSheetChanged();
                TriggerThumbnailRendering();
            }
        }
    }

    public PrintPreviewFileItem? CurrentFile =>
        _currentFileIndex >= 0 && _currentFileIndex < _files.Count ? _files[_currentFileIndex] : null;

    public string CurrentFileName => CurrentFile?.FileName ?? "";

    public bool CanPreviousFile => _currentFileIndex > 0;
    public bool CanNextFile => _currentFileIndex < _files.Count - 1;

    public void PreviousFile()
    {
        if (CanPreviousFile) CurrentFileIndex--;
    }

    public void NextFile()
    {
        if (CanNextFile) CurrentFileIndex++;
    }

    public string FileIndicatorText =>
        _files.Count == 0 ? "" : Strings.F("ui_print_file_of", ("no", _currentFileIndex + 1), (CountParam, _files.Count));

    public string FileDetailsText
    {
        get
        {
            var cur = CurrentFile;
            if (cur is null) return "";
            if (cur.SelectedPagesCount == 0)
            {
                return Strings.Count("ui_print_file_skipped", cur.TotalPages);
            }
            if (cur.SelectedPagesCount < cur.TotalPages)
            {
                return Strings.F("ui_print_file_pages_selected", (CountParam, cur.TotalPages), ("selected", cur.SelectedPagesCount));
            }
            return Strings.Count("ui_print_file_pages", cur.TotalPages);
        }
    }

    public bool IsCurrentFileSkipped => CurrentFile is not null && CurrentFile.SelectedPagesCount == 0;

    public int CurrentSheetIndex
    {
        get => _currentSheetIndex;
        private set
        {
            if (_currentSheetIndex != value)
            {
                _currentSheetIndex = value;
                NotifySheetChanged();
                TriggerThumbnailRendering();
            }
        }
    }

    public IReadOnlyList<PrintSheetViewModel> CurrentSheets => CurrentFile?.Sheets ?? Array.Empty<PrintSheetViewModel>();
    public int SheetCount => CurrentSheets.Count;

    public PrintSheetViewModel? CurrentSheet =>
        _currentSheetIndex >= 0 && _currentSheetIndex < CurrentSheets.Count ? CurrentSheets[_currentSheetIndex] : null;

    public bool CanPreviousSheet => _currentSheetIndex > 0;
    public bool CanNextSheet => _currentSheetIndex < SheetCount - 1;

    public void PreviousSheet()
    {
        if (CanPreviousSheet) CurrentSheetIndex--;
    }

    public void NextSheet()
    {
        if (CanNextSheet) CurrentSheetIndex++;
    }

    public string SheetIndicatorText
    {
        get
        {
            if (SheetCount == 0 || CurrentSheet is null) return "";
            if (!_isDuplex)
            {
                return Strings.F("ui_print_sheet_of", ("no", _currentSheetIndex + 1), (CountParam, SheetCount));
            }

            int paperNo = (_currentSheetIndex / 2) + 1;
            int paperCount = (SheetCount + 1) / 2;
            string key = CurrentSheet.IsBack ? "ui_print_sheet_back_of" : "ui_print_sheet_front_of";
            return Strings.F(key, ("no", paperNo), (CountParam, paperCount));
        }
    }

    public string SheetDetailsText
    {
        get
        {
            var sheet = CurrentSheet;
            if (sheet is null) return "";
            if (sheet.Overflows)
            {
                return Strings.T("ui_print_outside_not_printed");
            }
            if (_pagesPerSheet > 1)
            {
                string multiKey = sheet.Landscape ? "ui_print_sheet_landscape_multi" : "ui_print_sheet_portrait_multi";
                return Strings.F(multiKey, ("paper", _paperName), (CountParam, _pagesPerSheet));
            }

            string orientation = Strings.T(sheet.Landscape ? "ui_print_landscape" : "ui_print_portrait");
            return Strings.F("ui_print_sheet_paper_orientation", ("paper", _paperName), ("orientation", orientation));
        }
    }

    public bool IsSheetOverflow => CurrentSheet?.Overflows == true;

    private string _summaryText = "";
    public string SummaryText => _summaryText;

    private string _skippedWarningText = "";
    public string SkippedWarningText => _skippedWarningText;
    public bool HasSkippedWarning => !string.IsNullOrEmpty(_skippedWarningText);

    private bool _canPrint;
    public bool CanPrint => _canPrint;

    private string _blockingText = "";
    public string BlockingText => _blockingText;

    public void Update(IReadOnlyList<string> filePaths, ActionOptionsViewModel options)
    {
        var newFiles = filePaths ?? Array.Empty<string>();
        bool filesChanged = !_filePaths.SequenceEqual(newFiles);
        _filePaths = newFiles;

        if (filesChanged)
        {
            ClearThumbnailCache();
        }

        _hasPrinters = options.HasPrinters;
        _copies = Math.Max(1, (int)options.Copies);
        _pagesPerSheet = options.PagesPerSheet;
        bool effectiveDuplex = options.CanDuplex && options.DuplexIndex > 0;
        _isDuplex = effectiveDuplex;
        _paperName = options.PaperIndex >= 0 && options.PaperIndex < options.PaperSizes.Count
            ? options.PaperSizes[options.PaperIndex]
            : "A4";

        UpdateStylingOptions(options.DarkenText, options.Grayscale);

        var paperDim = PaperSizeRegistry.GetDimensions(_paperName);
        float portW = Math.Min(paperDim.WidthPt, paperDim.HeightPt);
        float portH = Math.Max(paperDim.WidthPt, paperDim.HeightPt);

        var printOptions = CreatePrintOptions(options, effectiveDuplex);

        // Cancel previous background update if still in-flight
        _updateCts?.Cancel();
        _updateCts?.Dispose();
        var cts = new CancellationTokenSource();
        _updateCts = cts;
        var token = cts.Token;

        if (CustomPageSizesReader != null || AreAllPageSizesCached(_filePaths))
        {
            ApplyLayoutPlan(_filePaths, printOptions, portW, portH, options.PageBorder, effectiveDuplex);
        }
        else
        {
            WarmUpAndApplyLayoutPlan(_filePaths, printOptions, portW, portH, options.PageBorder, effectiveDuplex, token);
        }
    }

    private void UpdateStylingOptions(bool newDarken, bool newGrayscale)
    {
        if (newDarken != _darkenText || newGrayscale != _grayscale)
        {
            ClearThumbnailCache();
            _darkenText = newDarken;
            _grayscale = newGrayscale;
        }
    }

    private PrintPdfOptions CreatePrintOptions(ActionOptionsViewModel options, bool effectiveDuplex)
    {
        var duplexMode = effectiveDuplex
            ? (PrintDuplexMode)Math.Clamp(options.DuplexIndex, 0, 2)
            : PrintDuplexMode.Simplex;
        var orientationMode = (PrintOrientation)Math.Clamp(options.OrientationIndex, 0, 2);

        return new PrintPdfOptions(
            printerName: null,
            pageRange: options.PrintPages,
            copies: _copies,
            dpi: 300,
            fitToPage: options.ScaleModeIndex == 0,
            language: null,
            darkenText: _darkenText,
            darkenGamma: 2.2,
            duplex: duplexMode,
            paperSize: _paperName,
            orientation: orientationMode,
            pagesPerSheet: _pagesPerSheet,
            pageOrder: options.PageOrder,
            pageBorder: options.PageBorder,
            scale: options.ScaleMode,
            scalePercent: (int)options.ScalePercent,
            grayscale: _grayscale,
            collate: options.Collate);
    }

    private static bool AreAllPageSizesCached(IReadOnlyList<string> filePaths)
    {
        foreach (string file in filePaths)
        {
            if (!File.Exists(file)) continue;
            var lastWrite = File.GetLastWriteTimeUtc(file);
            if (!_pageSizesCache.ContainsKey((file, lastWrite)))
            {
                return false;
            }
        }
        return true;
    }

    private void WarmUpAndApplyLayoutPlan(
        IReadOnlyList<string> filePaths,
        PrintPdfOptions printOptions,
        float portW,
        float portH,
        bool pageBorder,
        bool effectiveDuplex,
        CancellationToken token)
    {
        var capturedFilePaths = filePaths.ToList();
        Task.Run(() =>
        {
            foreach (string file in capturedFilePaths)
            {
                if (token.IsCancellationRequested) return;
                if (File.Exists(file))
                {
                    var lastWrite = File.GetLastWriteTimeUtc(file);
                    _pageSizesCache.GetOrAdd((file, lastWrite), _ => PrintPreviewQuery.ReadAllPageSizes(file));
                }
            }

            if (!token.IsCancellationRequested)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        ApplyLayoutPlan(capturedFilePaths, printOptions, portW, portH, pageBorder, effectiveDuplex);
                    }
                });
            }
        }, token);
    }

    private void ApplyLayoutPlan(
        IReadOnlyList<string> filePaths,
        PrintPdfOptions printOptions,
        float portW,
        float portH,
        bool pageBorder,
        bool effectiveDuplex)
    {
        var fileItems = new List<PrintPreviewFileItem>(filePaths.Count);
        int totalSelectedPages = 0;
        int totalPaperSheets = 0;
        var skippedFiles = new List<string>();

        foreach (string file in filePaths)
        {
            var (pages, totalDocPages) = ResolveFilePageSizes(file, printOptions.PageRange);
            var plannedSheets = PrintLayoutPlanner.Plan(pages, portW, portH, printOptions);
            var sheetVms = CreateSheetViewModels(plannedSheets, portW, portH, pageBorder);

            int selCount = pages.Count;
            totalSelectedPages += selCount;
            if (selCount == 0)
            {
                skippedFiles.Add(Path.GetFileName(file));
            }

            int filePaperCount = PrintLayoutPlanner.PaperCount(plannedSheets, printOptions.Duplex);
            totalPaperSheets += filePaperCount * _copies;

            fileItems.Add(new PrintPreviewFileItem(file, totalDocPages, selCount, sheetVms, plannedSheets));
        }

        _files = fileItems;
        if (_currentFileIndex >= _files.Count) _currentFileIndex = Math.Max(0, _files.Count - 1);
        if (_currentSheetIndex >= SheetCount) _currentSheetIndex = Math.Max(0, SheetCount - 1);

        _summaryText = BuildSummaryText(totalSelectedPages, totalPaperSheets, effectiveDuplex);
        _skippedWarningText = BuildSkippedWarningText(skippedFiles);

        _canPrint = totalSelectedPages > 0 && _hasPrinters;
        _blockingText = totalSelectedPages == 0 && _files.Count > 0 ? Strings.T("ui_print_no_selected_pages") : "";

        NotifyAllProperties();
        TriggerThumbnailRendering();
    }

    private PrintPageSizesResult ResolveFilePageSizes(string file, string? pageRange)
    {
        if (CustomPageSizesReader != null)
        {
            return CustomPageSizesReader(file, pageRange);
        }

        IReadOnlyList<PrintPageSize> allPages = File.Exists(file)
            ? _pageSizesCache.GetOrAdd((file, File.GetLastWriteTimeUtc(file)), _ => PrintPreviewQuery.ReadAllPageSizes(file))
            : Array.Empty<PrintPageSize>();

        if (allPages.Count == 0)
        {
            return new PrintPageSizesResult(Array.Empty<PrintPageSize>(), 0);
        }

        List<int> resolvedPages = PrintLayoutPlanner.ResolvePageNumbers(pageRange, allPages.Count);
        var selected = new List<PrintPageSize>(resolvedPages.Count);
        foreach (int pNum in resolvedPages)
        {
            if (pNum >= 1 && pNum <= allPages.Count)
                selected.Add(allPages[pNum - 1]);
            else
                selected.Add(new PrintPageSize(pNum, 595.28f, 841.89f));
        }
        return new PrintPageSizesResult(selected, allPages.Count);
    }

    private List<PrintSheetViewModel> CreateSheetViewModels(
        IReadOnlyList<PrintSheet> plannedSheets,
        float portW,
        float portH,
        bool pageBorder)
    {
        var sheetVms = new List<PrintSheetViewModel>(plannedSheets.Count);
        foreach (var s in plannedSheets)
        {
            float w = s.Landscape ? portH : portW;
            float h = s.Landscape ? portW : portH;
            sheetVms.Add(new PrintSheetViewModel(s, w, h, pageBorder, _pagesPerSheet));
        }
        return sheetVms;
    }

    private string BuildSummaryText(int totalSelectedPages, int totalPaperSheets, bool effectiveDuplex)
    {
        var detailsList = new List<string>();
        if (_files.Count >= 2)
        {
            detailsList.Add(Strings.Count("ui_print_summary_files", _files.Count));
        }
        detailsList.Add(Strings.Count("ui_print_summary_pages", totalSelectedPages));
        if (_pagesPerSheet >= 2)
        {
            detailsList.Add(Strings.F("ui_print_summary_per_sheet", (CountParam, _pagesPerSheet)));
        }
        if (effectiveDuplex)
        {
            detailsList.Add(Strings.T("ui_print_summary_two_sided"));
        }
        if (_copies >= 2)
        {
            detailsList.Add(Strings.Count("ui_print_summary_copies", _copies));
        }

        string detailsJoined = Strings.List(detailsList);
        return Strings.Count("ui_print_summary", totalPaperSheets, ("details", detailsJoined), ("sheets", totalPaperSheets));
    }

    private static string BuildSkippedWarningText(IReadOnlyList<string> skippedFiles)
    {
        if (skippedFiles.Count == 1)
        {
            return Strings.F("ui_print_skipped_one", ("name", skippedFiles[0]));
        }
        if (skippedFiles.Count > 1)
        {
            return Strings.F("ui_print_skipped_many", ("names", Strings.ShortList(skippedFiles)));
        }
        return "";
    }

    private void NotifyAllProperties()
    {
        OnPropertyChanged(nameof(HasMultipleFiles));
        OnPropertyChanged(nameof(FileCount));
        OnPropertyChanged(nameof(CurrentFileIndex));
        OnPropertyChanged(nameof(CurrentFile));
        OnPropertyChanged(nameof(CurrentFileName));
        OnPropertyChanged(nameof(CanPreviousFile));
        OnPropertyChanged(nameof(CanNextFile));
        OnPropertyChanged(nameof(FileIndicatorText));
        OnPropertyChanged(nameof(FileDetailsText));
        OnPropertyChanged(nameof(IsCurrentFileSkipped));
        OnPropertyChanged(nameof(CurrentSheetIndex));
        OnPropertyChanged(nameof(CurrentSheets));
        OnPropertyChanged(nameof(SheetCount));
        OnPropertyChanged(nameof(CurrentSheet));
        OnPropertyChanged(nameof(CanPreviousSheet));
        OnPropertyChanged(nameof(CanNextSheet));
        OnPropertyChanged(nameof(SheetIndicatorText));
        OnPropertyChanged(nameof(SheetDetailsText));
        OnPropertyChanged(nameof(IsSheetOverflow));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(SkippedWarningText));
        OnPropertyChanged(nameof(HasSkippedWarning));
        OnPropertyChanged(nameof(CanPrint));
        OnPropertyChanged(nameof(BlockingText));
    }

    private void NotifyFileAndSheetChanged()
    {
        OnPropertyChanged(nameof(CurrentFileIndex));
        OnPropertyChanged(nameof(CurrentFile));
        OnPropertyChanged(nameof(CurrentFileName));
        OnPropertyChanged(nameof(CanPreviousFile));
        OnPropertyChanged(nameof(CanNextFile));
        OnPropertyChanged(nameof(FileIndicatorText));
        OnPropertyChanged(nameof(FileDetailsText));
        OnPropertyChanged(nameof(IsCurrentFileSkipped));
        NotifySheetChanged();
    }

    private void NotifySheetChanged()
    {
        OnPropertyChanged(nameof(CurrentSheetIndex));
        OnPropertyChanged(nameof(CurrentSheets));
        OnPropertyChanged(nameof(SheetCount));
        OnPropertyChanged(nameof(CurrentSheet));
        OnPropertyChanged(nameof(CanPreviousSheet));
        OnPropertyChanged(nameof(CanNextSheet));
        OnPropertyChanged(nameof(SheetIndicatorText));
        OnPropertyChanged(nameof(SheetDetailsText));
        OnPropertyChanged(nameof(IsSheetOverflow));
    }

    private void ClearThumbnailCache()
    {
        lock (_thumbnailLock)
        {
            _thumbnailCache.Clear();
            _thumbnailLruList.Clear();
        }
    }

    private void PutThumbnail((string File, int Page, bool Darken, bool Grayscale) key, IImage image)
    {
        lock (_thumbnailLock)
        {
            if (_thumbnailCache.ContainsKey(key))
            {
                _thumbnailLruList.Remove(key);
                _thumbnailLruList.AddLast(key);
                _thumbnailCache[key] = image;
                return;
            }

            if (_thumbnailCache.Count >= MaxThumbnailCacheSize)
            {
                var oldest = _thumbnailLruList.First?.Value;
                if (oldest.HasValue)
                {
                    _thumbnailLruList.RemoveFirst();
                    _thumbnailCache.Remove(oldest.Value);
                }
            }

            _thumbnailLruList.AddLast(key);
            _thumbnailCache[key] = image;
        }
    }

    private bool TryGetThumbnail((string File, int Page, bool Darken, bool Grayscale) key, out IImage? image)
    {
        lock (_thumbnailLock)
        {
            if (_thumbnailCache.TryGetValue(key, out var cached))
            {
                _thumbnailLruList.Remove(key);
                _thumbnailLruList.AddLast(key);
                image = cached;
                return true;
            }
        }
        image = null;
        return false;
    }

    private void TriggerThumbnailRendering()
    {
        _renderCts?.Cancel();
        _renderCts?.Dispose();
        _renderCts = null;
        MissingGlyphWarningText = null;

        var file = CurrentFile;
        var sheet = CurrentSheet;
        if (file is null || sheet is null) return;

        var needRendering = GatherCellsNeedingRendering(file, sheet);
        sheet.NotifyInvalidated();
        if (needRendering.Count == 0) return;

        var cts = new CancellationTokenSource();
        _renderCts = cts;
        var token = cts.Token;
        string filePath = file.FilePath;
        bool darken = _darkenText;
        bool grayscale = _grayscale;

        Task.Run(() =>
        {
            var accumulatedMissing = new HashSet<Clickra.Core.Rendering.MissingGlyphScript>();
            foreach (var cell in needRendering)
            {
                if (token.IsCancellationRequested) break;
                RenderAndCacheCellThumbnail(filePath, cell, sheet, darken, grayscale, accumulatedMissing, token);
            }
        }, token);
    }

    private List<PrintCellViewModel> GatherCellsNeedingRendering(PrintPreviewFileItem file, PrintSheetViewModel sheet)
    {
        var needRendering = new List<PrintCellViewModel>();
        foreach (var cell in sheet.Cells)
        {
            var key = (file.FilePath, cell.PageNumber, _darkenText, _grayscale);
            if (TryGetThumbnail(key, out var cached))
            {
                cell.Thumbnail = cached;
            }
            else
            {
                needRendering.Add(cell);
            }
        }
        return needRendering;
    }

    private void PostMissingGlyphWarning(HashSet<Clickra.Core.Rendering.MissingGlyphScript> scripts, CancellationToken token)
    {
        string warning = Clickra.Core.Rendering.MissingGlyphWarningFormatter.FormatUiWarning(
            Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language,
            scripts);
        Dispatcher.UIThread.Post(() =>
        {
            if (!token.IsCancellationRequested) MissingGlyphWarningText = warning;
        });
    }

    private void RenderAndCacheCellThumbnail(
        string filePath,
        PrintCellViewModel cell,
        PrintSheetViewModel sheet,
        bool darken,
        bool grayscale,
        HashSet<Clickra.Core.Rendering.MissingGlyphScript> accumulatedMissing,
        CancellationToken token)
    {
        try
        {
            var outcome = PrintPreviewQuery.RenderPageWithDiagnostics(filePath, cell.PageNumber, 600, darken, grayscale);
            if (outcome.Status == Clickra.Core.Rendering.PdfRenderStatus.RendererUnavailable)
            {
                string unavailableMsg = Strings.T("ui_pdf_renderer_unavailable");
                Dispatcher.UIThread.Post(() =>
                {
                    if (!token.IsCancellationRequested) MissingGlyphWarningText = unavailableMsg;
                });
                return;
            }

            if (outcome.HasMissingGlyphs)
            {
                bool added = false;
                foreach (var script in outcome.MissingScripts)
                {
                    added |= accumulatedMissing.Add(script);
                }
                if (added)
                {
                    PostMissingGlyphWarning(accumulatedMissing, token);
                }
            }

            using Clickra.Core.Rendering.IBitmapImage? img = outcome.Image;
            if (img is null) return;

            using var ms = new MemoryStream();
            Clickra.Core.Rendering.BitmapServiceProvider.Current.SaveToStream(
                img,
                ms,
                Clickra.Core.Rendering.ClickraImageFormat.Png);
            ms.Position = 0;
            var avaloniaBmp = new Avalonia.Media.Imaging.Bitmap(ms);
            var key = (filePath, cell.PageNumber, darken, grayscale);
            PutThumbnail(key, avaloniaBmp);

            if (!token.IsCancellationRequested)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        cell.Thumbnail = avaloniaBmp;
                        sheet.NotifyInvalidated();
                    }
                });
            }
        }
        catch
        {
            // Ignore decoding failures
        }
    }

    public void OpenZoom()
    {
        var sheet = CurrentSheet;
        if (sheet is null || sheet.WidthPt <= 0 || sheet.HeightPt <= 0) return;

        Zoom.Aspect = (double)sheet.HeightPt / sheet.WidthPt;
        Zoom.Title = SheetIndicatorText;
        Zoom.SubTitle = SheetDetailsText;
        Zoom.CanPrevious = CanPreviousSheet;
        Zoom.CanNext = CanNextSheet;
        Zoom.HasCustomAction = false;
        Zoom.OnPrevious = () =>
        {
            PreviousSheet();
            RefreshZoom();
        };
        Zoom.OnNext = () =>
        {
            NextSheet();
            RefreshZoom();
        };
        Zoom.OnClose = () =>
        {
            _zoomCts?.Cancel();
            _zoomCts?.Dispose();
            _zoomCts = null;
            _zoomRenderedWidth = 0;
            _zoomRequestedWidth = 0;
            Zoom.Image = null;
            Zoom.IsOpen = false;
            OnPropertyChanged(nameof(IsPreviewOpen));
        };
        Zoom.OnResolutionChanged = EnsureZoomResolution;

        Zoom.IsOpen = true;
        OnPropertyChanged(nameof(IsPreviewOpen));
        RefreshZoom();
    }

    private int _zoomRenderedWidth;
    private int _zoomRequestedWidth;
    private const int ZoomBaseRenderWidth = 1600;
    private const int ZoomMaxRenderWidth = 4800;

    private int ComputeZoomTargetWidth()
    {
        double needed = Math.Max(ZoomBaseRenderWidth, Zoom.NeededRenderWidth);
        return (int)Math.Clamp(Math.Ceiling(needed / 400.0) * 400, ZoomBaseRenderWidth, ZoomMaxRenderWidth);
    }

    private void EnsureZoomResolution()
    {
        var sheet = CurrentSheet;
        if (sheet is null || !Zoom.IsOpen) return;
        int currentTarget = Math.Max(_zoomRenderedWidth, _zoomRequestedWidth);
        if (currentTarget <= 0) return;
        double needed = Zoom.NeededRenderWidth;
        if (needed <= currentTarget * 1.05 || currentTarget >= ZoomMaxRenderWidth) return;
        int width = ComputeZoomTargetWidth();
        if (width > currentTarget)
        {
            RefreshZoom(preserveExistingImage: true);
        }
    }

    private void RefreshZoom(bool preserveExistingImage = false)
    {
        var sheet = CurrentSheet;
        if (sheet is null || !Zoom.IsOpen) return;

        _zoomCts?.Cancel();
        _zoomCts?.Dispose();
        var cts = new CancellationTokenSource();
        _zoomCts = cts;
        int version = ++_zoomVersion;
        int targetWidth = ComputeZoomTargetWidth();
        _zoomRequestedWidth = targetWidth;

        if (!preserveExistingImage)
        {
            _zoomRenderedWidth = 0;
            Zoom.Image = null;
        }
        Zoom.Aspect = (double)sheet.HeightPt / sheet.WidthPt;
        Zoom.Title = SheetIndicatorText;
        Zoom.SubTitle = SheetDetailsText;
        Zoom.CanPrevious = CanPreviousSheet;
        Zoom.CanNext = CanNextSheet;

        string? filePath = CurrentFile?.FilePath;
        bool darken = _darkenText;
        bool grayscale = _grayscale;

        Task.Run(() => RenderZoomSheetInBackground(sheet, filePath, targetWidth, darken, grayscale, version, cts), cts.Token);
    }

    private void RenderZoomSheetInBackground(
        PrintSheetViewModel sheet,
        string? filePath,
        int targetWidth,
        bool darken,
        bool grayscale,
        int version,
        CancellationTokenSource cts)
    {
        try
        {
            if (cts.IsCancellationRequested) return;

            var cellInputs = sheet.Cells.Select(c => (c.PageNumber, c.Cell, c.Page)).ToList();
            using Clickra.Core.Rendering.IBitmapImage? img = PrintPreviewQuery.RenderSheetImage(
                new PrintPreviewQuery.PrintSheetRenderRequest(
                    cellInputs,
                    sheet.WidthPt,
                    sheet.HeightPt,
                    targetWidth,
                    filePath ?? string.Empty,
                    darken,
                    grayscale,
                    sheet.PageBorder && sheet.PagesPerSheet > 1),
                out var missingScripts);
            if (missingScripts.Count > 0)
            {
                string warning = Clickra.Core.Rendering.MissingGlyphWarningFormatter.FormatUiWarning(
                    Clickra.Core.Modules.Sys.Settings.Application.SettingsController.Language,
                    missingScripts);
                Dispatcher.UIThread.Post(() =>
                {
                    if (!cts.IsCancellationRequested) MissingGlyphWarningText = warning;
                });
            }
            if (img is null || cts.IsCancellationRequested) return;
            using var ms = new MemoryStream();
            Clickra.Core.Rendering.BitmapServiceProvider.Current.SaveToStream(
                img,
                ms,
                Clickra.Core.Rendering.ClickraImageFormat.Png);
            ms.Position = 0;
                var avaloniaBmp = new Avalonia.Media.Imaging.Bitmap(ms);
                Dispatcher.UIThread.Post(() =>
                {
                    if (Zoom.IsOpen && version == _zoomVersion && CurrentSheet == sheet && !cts.IsCancellationRequested)
                    {
                        _zoomRenderedWidth = targetWidth;
                        Zoom.Image = avaloniaBmp;
                    }
                });
            }
            catch
            {
                // Ignore rendering failures
            }
        }, cts.Token);
    }

}
