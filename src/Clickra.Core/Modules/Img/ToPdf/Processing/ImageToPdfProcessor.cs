using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PdfSharp.Pdf;
using PdfSharp.Drawing;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Img.ToPdf.Processing;
using Clickra.Core.Rendering;

public class ImageToPdfProcessor : MultiFileProcessorBase
{
    private PdfDocument? _doc;
    private string? _outputPath;
    private string _language = "";
    private readonly List<IDisposable> _pageResources = new();

    public new void Process(List<string> files, string? outputPath, Dictionary<string, object>? options = null, Action<int, int, string>? onProgress = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(outputPath)) throw new ArgumentException("Output path is required for image to PDF conversion.");
        _outputPath = outputPath;
        _language = ExecutionLocalizationOptions.ReadLanguage(options);
        _doc = new PdfDocument();
        _pageResources.Clear();
        try
        {
            base.Process(files, outputPath, options, onProgress, cancellationToken);
        }
        finally
        {
            for (int i = 0; i < _pageResources.Count; i++)
            {
                _pageResources[i].Dispose();
            }
            _pageResources.Clear();
            _doc?.Dispose();
        }
    }

    protected override void ProcessFile(string filePath, int fileIndex, int totalFiles, Dictionary<string, object>? options, Action<int, int, string>? onProgress, CancellationToken cancellationToken)
    {
        onProgress?.Invoke((fileIndex * 100) + 50, totalFiles * 100, ExecutionLocalizationOptions.Text(_language, "core_image_progress_file", ("name", Path.GetFileName(filePath)), ("current", fileIndex + 1), ("total", totalFiles)));
        if (!System.IO.File.Exists(filePath)) throw new FileNotFoundException("Image file not found", filePath);

        var holder = LoadXImageSafely(filePath);
        _pageResources.Add(holder);
        var ximg = holder.Image;
        var page = _doc!.AddPage();

        double resolutionX = ximg.HorizontalResolution > 0 ? ximg.HorizontalResolution : 72.0;
        double resolutionY = ximg.VerticalResolution > 0 ? ximg.VerticalResolution : 72.0;

        page.Width = XUnit.FromPoint(ximg.PixelWidth * 72.0 / resolutionX);
        page.Height = XUnit.FromPoint(ximg.PixelHeight * 72.0 / resolutionY);

        using var gfx = XGraphics.FromPdfPage(page);
        gfx.DrawImage(ximg, 0, 0, page.Width.Point, page.Height.Point);
    }

    private sealed class XImageHolder : IDisposable
    {
        public XImage Image { get; }
        private readonly IDisposable? _underlyingStream;

        public XImageHolder(XImage image, IDisposable? underlyingStream = null)
        {
            Image = image;
            _underlyingStream = underlyingStream;
        }

        public void Dispose()
        {
            Image.Dispose();
            _underlyingStream?.Dispose();
        }
    }

    private static XImageHolder LoadXImageSafely(string filePath)
    {
        string ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext != ".heic" && ext != ".heif" && ext != ".hif")
        {
            try
            {
                return new XImageHolder(XImage.FromFile(filePath));
            }
            catch
            {
                // Fall back to WicImageHelper
            }
        }

        var bitmapService = BitmapServiceProvider.Current;
        using var bmp = bitmapService.LoadFromFile(filePath);
        var ms = new MemoryStream();
        bitmapService.SaveToStream(bmp, ms, ClickraImageFormat.Png);
        ms.Position = 0;
        var ximg = XImage.FromStream(ms);
        return new XImageHolder(ximg, ms);
    }

    protected override void OnAllFilesProcessed(string? outputPath, int totalFiles, Action<int, int, string>? onProgress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        onProgress?.Invoke(totalFiles * 100, totalFiles * 100, ExecutionLocalizationOptions.Text(_language, "core_image_to_pdf_saving"));
        _doc!.Save(outputPath!);
    }
}
