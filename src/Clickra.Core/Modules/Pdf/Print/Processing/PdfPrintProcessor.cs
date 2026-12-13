#if WINDOWS
using System.Drawing;
using System.Drawing.Printing;
#endif
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Core.Modules.Pdf.Print.Ports;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Core.Processors;
using Clickra.Core.Rendering;

namespace Clickra.Core.Modules.Pdf.Print.Processing;

/// <summary>
/// Direct streaming PDF printer: renders PDF pages on-the-fly and sends them to the Windows
/// Print Spooler via GDI+ PrintDocument. Page placement, multi-page grids, and sheet orientations
/// are strictly calculated by PrintLayoutPlanner.
/// </summary>
public static class PdfPrintProcessor
{
    public static bool Print(
        string pdfPath,
        PrintPdfOptions options,
        Action<int, int, string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        List<int> pagesToPrint = ValidateAndResolvePages(pdfPath, options);

#if WINDOWS
        using var printDoc = new PrintDocument
        {
            DocumentName = Path.GetFileNameWithoutExtension(pdfPath)
        };

        string effectiveLang = !string.IsNullOrWhiteSpace(options.Language) ? options.Language : "en";
        string defaultFontName = LocalizedUiFontSelector.GetTextFontName(effectiveLang);

        ConfigurePrinter(printDoc, options);
        var (portraitWidthPt, portraitHeightPt) = CalculatePortraitDimensions(printDoc);

        var pageSizes = CollectPageSizes(pdfPath, pagesToPrint);
        var sheets = PrintLayoutPlanner.Plan(pageSizes, portraitWidthPt, portraitHeightPt, options);
        if (sheets.Count == 0)
        {
            return true;
        }

        printDoc.DefaultPageSettings.Landscape = sheets[0].Landscape;
        if (options.Grayscale)
        {
            printDoc.DefaultPageSettings.Color = false;
        }

        var executionContext = new PrintExecutionContext(
            pdfPath,
            sheets,
            defaultFontName,
            options,
            portraitWidthPt,
            portraitHeightPt,
            progress,
            cancellationToken);
        AttachPrintEvents(printDoc, executionContext);

        printDoc.Print();
        progress?.Invoke(
            sheets.Count,
            sheets.Count,
            ExecutionLocalizationOptions.Text(options.Language ?? "", "core_print_sent"));
        return true;
#else
        return PrintUnix(pdfPath, pagesToPrint, options, progress, cancellationToken);
#endif
    }

    private static List<int> ValidateAndResolvePages(string pdfPath, PrintPdfOptions options)
    {
        if (!System.IO.File.Exists(pdfPath))
            throw new FileNotFoundException("PDF file not found", pdfPath);

        int totalDocPages = PdfPageCountQuery.Get(pdfPath);
        if (totalDocPages <= 0)
            throw new InvalidOperationException($"Unable to determine page count for '{pdfPath}'.");

        List<int> pagesToPrint = ResolvePageNumbers(options.PageRange, totalDocPages);
        if (pagesToPrint.Count == 0)
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(options.Language ?? "", "core_print_no_pages"));

        return pagesToPrint;
    }

#if WINDOWS
    private static (float PortraitWidthPt, float PortraitHeightPt) CalculatePortraitDimensions(PrintDocument printDoc)
    {
        PaperSize paper = printDoc.DefaultPageSettings.PaperSize;
        float paperWidthHundredths = paper.Width > 0 ? paper.Width : 827;
        float paperHeightHundredths = paper.Height > 0 ? paper.Height : 1169;
        float portraitWidthPt = Math.Min(paperWidthHundredths, paperHeightHundredths) * 0.72f;
        float portraitHeightPt = Math.Max(paperWidthHundredths, paperHeightHundredths) * 0.72f;
        return (portraitWidthPt, portraitHeightPt);
    }
#endif

    private static List<PrintPageSize> CollectPageSizes(string pdfPath, List<int> pagesToPrint)
    {
        var pageDimensions = ReadPageDimensions(pdfPath, pagesToPrint);
        var pageSizes = new List<PrintPageSize>(pagesToPrint.Count);
        foreach (int pageNum in pagesToPrint)
        {
            if (pageDimensions.TryGetValue(pageNum, out var dim) && dim.widthPt > 0 && dim.heightPt > 0)
            {
                pageSizes.Add(new PrintPageSize(pageNum, dim.widthPt, dim.heightPt));
            }
            else
            {
                pageSizes.Add(new PrintPageSize(pageNum, 595.28f, 841.89f));
            }
        }
        return pageSizes;
    }

#if WINDOWS
    private sealed record PrintExecutionContext(
        string PdfPath,
        IReadOnlyList<PrintSheet> Sheets,
        string DefaultFontName,
        PrintPdfOptions Options,
        float PortraitWidthPt,
        float PortraitHeightPt,
        Action<int, int, string>? Progress,
        CancellationToken CancellationToken);

    private static void AttachPrintEvents(PrintDocument printDoc, PrintExecutionContext ctx)
    {
        int currentSheetIndex = 0;
        int totalSheets = ctx.Sheets.Count;

        printDoc.QueryPageSettings += (sender, e) =>
        {
            if (currentSheetIndex < totalSheets)
            {
                var sheet = ctx.Sheets[currentSheetIndex];
                e.PageSettings.Landscape = sheet.Landscape;
                if (ctx.Options.Grayscale)
                {
                    e.PageSettings.Color = false;
                }
            }
        };

        printDoc.PrintPage += (sender, e) =>
        {
            if (ctx.CancellationToken.IsCancellationRequested)
            {
                e.Cancel = true;
                e.HasMorePages = false;
                return;
            }

            if (currentSheetIndex >= totalSheets)
            {
                e.HasMorePages = false;
                return;
            }

            var sheet = ctx.Sheets[currentSheetIndex];
            ctx.Progress?.Invoke(
                currentSheetIndex + 1,
                totalSheets,
                ExecutionLocalizationOptions.Text(
                    ctx.Options.Language ?? "",
                    "core_print_progress_sheet",
                    ("current", currentSheetIndex + 1),
                    ("total", totalSheets)));

            RenderAndDrawSheet(e, ctx.PdfPath, sheet, ctx.DefaultFontName, ctx.Options, ctx.PortraitWidthPt, ctx.PortraitHeightPt);

            currentSheetIndex++;
            e.HasMorePages = currentSheetIndex < totalSheets;
        };
    }

    private static void ConfigurePrinter(PrintDocument printDoc, PrintPdfOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.PrinterName))
        {
            printDoc.PrinterSettings.PrinterName = options.PrinterName;
        }

        if (!printDoc.PrinterSettings.IsValid)
        {
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(options.Language ?? "", "core_print_printer_unavailable", ("printer", printDoc.PrinterSettings.PrinterName)));
        }

        printDoc.PrinterSettings.Copies = (short)Math.Clamp(options.Copies, 1, 999);
        printDoc.PrinterSettings.Collate = options.Collate;
        printDoc.PrintController = new StandardPrintController(); // Suppress the default WinForms printing status dialog

        if (printDoc.PrinterSettings.CanDuplex)
        {
            printDoc.PrinterSettings.Duplex = options.Duplex switch
            {
                PrintDuplexMode.DuplexLongEdge => Duplex.Vertical,
                PrintDuplexMode.DuplexShortEdge => Duplex.Horizontal,
                _ => Duplex.Simplex
            };
        }

        PaperSize? targetPaper = FindTargetPaperSize(printDoc.PrinterSettings.PaperSizes, options.PaperSize);
        if (targetPaper != null)
        {
            printDoc.DefaultPageSettings.PaperSize = targetPaper;
        }

        printDoc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        printDoc.OriginAtMargins = false;
    }

    private static PaperSize? FindTargetPaperSize(PrinterSettings.PaperSizeCollection paperSizes, string? requestedPaper)
    {
        if (!string.IsNullOrWhiteSpace(requestedPaper))
        {
            foreach (PaperSize paper in paperSizes)
            {
                if (string.Equals(paper.PaperName, requestedPaper, StringComparison.OrdinalIgnoreCase))
                {
                    return paper;
                }
            }
        }

        foreach (PaperSize paper in paperSizes)
        {
            if (paper.Kind == PaperKind.A4)
            {
                return paper;
            }
        }

        return null;
    }

    private static void RenderAndDrawSheet(
        PrintPageEventArgs e,
        string pdfPath,
        PrintSheet sheet,
        string defaultFontName,
        PrintPdfOptions options,
        float portraitWidthPt,
        float portraitHeightPt)
    {
        if (e.Graphics == null) return;

        float sheetWidthPt = sheet.Landscape ? portraitHeightPt : portraitWidthPt;
        float sheetHeightPt = sheet.Landscape ? portraitWidthPt : portraitHeightPt;

        Rectangle pageBounds = e.PageBounds;
        float scaleX = sheetWidthPt > 0 ? (float)pageBounds.Width / sheetWidthPt : 1f;
        float scaleY = sheetHeightPt > 0 ? (float)pageBounds.Height / sheetHeightPt : 1f;

        float toGdiX(float xPt) => pageBounds.X + (xPt * scaleX);
        float toGdiY(float yPt) => pageBounds.Y + (yPt * scaleY);
        float toGdiW(float wPt) => wPt * scaleX;
        float toGdiH(float hPt) => hPt * scaleY;

        foreach (var cell in sheet.Cells)
        {
            int renderWidth = (int)Math.Round((cell.Page.Width / 72f) * options.Dpi);
            renderWidth = Math.Max(100, renderWidth);

            using Bitmap? pageBmp = PdfPageThumbnailRenderer.RenderPageFromFile(pdfPath, cell.PageNumber, renderWidth, defaultFontName);
            if (pageBmp == null) continue;

            if (options.DarkenText)
            {
                PdfContrastEnhancer.Enhance(pageBmp, options.DarkenGamma);
            }

            if (options.Grayscale)
            {
                PdfContrastEnhancer.ConvertToGrayscale(pageBmp);
            }

            var gdiCell = new RectangleF(toGdiX(cell.Cell.X), toGdiY(cell.Cell.Y), toGdiW(cell.Cell.Width), toGdiH(cell.Cell.Height));
            var gdiPage = new RectangleF(toGdiX(cell.Page.X), toGdiY(cell.Page.Y), toGdiW(cell.Page.Width), toGdiH(cell.Page.Height));

            var state = e.Graphics.Save();
            try
            {
                e.Graphics.SetClip(gdiCell);
                e.Graphics.DrawImage(pageBmp, gdiPage);

                if (options.PageBorder && options.PagesPerSheet >= 2)
                {
                    using var borderPen = new Pen(Color.FromArgb(180, 180, 180), Math.Max(0.5f, 0.5f * scaleX));
                    e.Graphics.DrawRectangle(borderPen, gdiPage.X, gdiPage.Y, gdiPage.Width, gdiPage.Height);
                }
            }
            finally
            {
                e.Graphics.Restore(state);
            }
        }
    }
#else
    private static bool PrintUnix(
        string pdfPath,
        List<int> pagesToPrint,
        PrintPdfOptions options,
        Action<int, int, string>? progress,
        CancellationToken cancellationToken)
    {
        string lang = options.Language ?? string.Empty;
        string? printerName = !string.IsNullOrWhiteSpace(options.PrinterName)
            ? options.PrinterName.Trim()
            : CupsPrinterDiscoveryService.GetDefaultPrinter()
                ?? CupsPrinterDiscoveryService.GetInstalledPrinters().FirstOrDefault();

        if (string.IsNullOrWhiteSpace(printerName))
        {
            throw new InvalidOperationException(ExecutionLocalizationOptions.Text(lang, "core_print_no_printers"));
        }

        var (isOffline, offlineReason) = CupsPrinterDiscoveryService.GetPrinterState(printerName);
        if (isOffline)
        {
            throw new InvalidOperationException(
                ExecutionLocalizationOptions.Text(lang, "core_print_printer_offline", ("printer", printerName)));
        }

        _ = offlineReason;
        cancellationToken.ThrowIfCancellationRequested();

        PaperDimension paperDim = PaperSizeRegistry.GetDimensions(options.PaperSize);
        float portraitWidthPt = Math.Min(paperDim.WidthPt, paperDim.HeightPt);
        float portraitHeightPt = Math.Max(paperDim.WidthPt, paperDim.HeightPt);

        var pageSizes = CollectPageSizes(pdfPath, pagesToPrint);
        var sheets = PrintLayoutPlanner.Plan(pageSizes, portraitWidthPt, portraitHeightPt, options);
        if (sheets.Count == 0)
        {
            return true;
        }

        if (!CupsPrintParser.IsValidPrinterName(printerName))
        {
            throw new ArgumentException($"Invalid or malicious printer name: '{printerName}'", nameof(options));
        }

        progress?.Invoke(
            1,
            sheets.Count,
            ExecutionLocalizationOptions.Text(lang, "core_print_progress_sheet", ("current", 1), ("total", sheets.Count)));

        System.IO.Directory.CreateDirectory(StorageRuntime.PrintTempDirectory);
        string tempPdf = System.IO.Path.Combine(StorageRuntime.PrintTempDirectory, $"clickra-print-{Guid.NewGuid():N}.pdf");
        try
        {
            CupsVectorPdfBuilder.Build(pdfPath, sheets, portraitWidthPt, portraitHeightPt, options, tempPdf);
            RestrictUnixTempFilePermissions(tempPdf);
            cancellationToken.ThrowIfCancellationRequested();

            string mappedMedia = CupsPrintParser.MapMediaOption(options.PaperSize);
            IReadOnlyList<string> supportedMedia = CupsPrinterDiscoveryService.GetSupportedPaperSizes(printerName);
            if (!CupsPrintParser.IsValidPaperSize(mappedMedia, supportedMedia))
            {
                throw new ArgumentException($"Invalid paper size: '{options.PaperSize}'", nameof(options));
            }

            var args = new List<string>
            {
                "-d", printerName,
                "-n", Math.Clamp(options.Copies, 1, 999).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-t", Path.GetFileNameWithoutExtension(pdfPath),
                "-o", options.Duplex switch
                {
                    PrintDuplexMode.DuplexLongEdge => "sides=two-sided-long-edge",
                    PrintDuplexMode.DuplexShortEdge => "sides=two-sided-short-edge",
                    _ => "sides=one-sided",
                },
                "-o", $"media={mappedMedia}",
            };
            if (options.Grayscale)
            {
                args.Add("-o");
                args.Add("print-color-mode=monochrome");
            }
            args.Add("--");
            args.Add(tempPdf);

            var (exitCode, stdout, stderr) = CupsPrinterDiscoveryService.RunCupsCommand("lp", args);
            if (exitCode != 0)
            {
                CupsFailureKind failure = CupsPrintParser.ClassifyLpFailure(exitCode, stderr, stdout);
                if (failure == CupsFailureKind.Offline)
                {
                    throw new InvalidOperationException(
                        ExecutionLocalizationOptions.Text(lang, "core_print_printer_offline", ("printer", printerName)));
                }

                string reason = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : $"exit {exitCode}";
                throw new InvalidOperationException(
                    ExecutionLocalizationOptions.Text(lang, "core_print_job_rejected", ("printer", printerName), ("reason", reason)));
            }

            progress?.Invoke(
                sheets.Count,
                sheets.Count,
                ExecutionLocalizationOptions.Text(lang, "core_print_sent"));
            return true;
        }
        finally
        {
            try
            {
                if (System.IO.File.Exists(tempPdf))
                {
                    System.IO.File.Delete(tempPdf);
                }
            }
            catch
            {
                // Best-effort temp cleanup
            }
        }
    }
#endif


    /// <summary>
    /// Reads the page size in points (width, height) as the page is displayed. PdfPig already
    /// applies /Rotate to Page.Width and Page.Height (its page factory transforms the media and
    /// crop boxes by the rotation), so they are used as they are.
    /// </summary>
    public static Dictionary<int, (float widthPt, float heightPt)> ReadPageDimensions(string pdfPath, IEnumerable<int> pages)
    {
        var result = new Dictionary<int, (float widthPt, float heightPt)>();
        try
        {
            using var doc = UglyToad.PdfPig.PdfDocument.Open(pdfPath);
            foreach (int pageNum in pages)
            {
                if (pageNum >= 1 && pageNum <= doc.NumberOfPages)
                {
                    var page = doc.GetPage(pageNum);
                    result[pageNum] = ((float)page.Width, (float)page.Height);
                }
            }
        }
        catch
        {
            // Unreadable PDF falls back to empty dictionary
        }
        return result;
    }

    /// <summary>
    /// Reads page orientation (true = landscape, false = portrait) for the specified pages.
    /// </summary>
    public static Dictionary<int, bool> ReadPageOrientations(string pdfPath, IEnumerable<int> pages)
    {
        var dimensions = ReadPageDimensions(pdfPath, pages);
        return dimensions.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.widthPt > kvp.Value.heightPt);
    }

    /// <summary>
    /// Parses page range specification (e.g., "1-3, 5, 8-10", "all", "") into sorted 1-based page numbers.
    /// </summary>
    public static List<int> ResolvePageNumbers(string? pageRange, int totalPages) =>
        PrintLayoutPlanner.ResolvePageNumbers(pageRange, totalPages);

    private static void RestrictUnixTempFilePermissions(string path)
    {
        if (OperatingSystem.IsWindows() || !System.IO.File.Exists(path))
        {
            return;
        }
        try
        {
            System.IO.File.SetUnixFileMode(path, System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite);
        }
        catch
        {
            // Best-effort file mode restriction
        }
    }
}
