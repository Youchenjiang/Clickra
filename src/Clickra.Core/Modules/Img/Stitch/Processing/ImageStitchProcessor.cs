using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Clickra.Core.Rendering;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Img.Stitch.Processing;

public class ImageStitchProcessor : MultiFileProcessorBase
{
    private readonly List<IBitmapImage> _images = new();
    private IBitmapImage? _stitched;
    private string _language = "";

    public new void Process(List<string> files, string? outputPath, Dictionary<string, object>? options = null, Action<int, int, string>? onProgress = null, CancellationToken cancellationToken = default)
    {
        if (files == null || files.Count == 0) throw new ArgumentException("The files list cannot be null or empty.", nameof(files));
        if (string.IsNullOrEmpty(outputPath)) throw new ArgumentException("Output path is required for image stitching.");

        _language = ExecutionLocalizationOptions.ReadLanguage(options);
        onProgress?.Invoke(10, files.Count * 100, ExecutionLocalizationOptions.Text(_language, "core_stitch_progress_reading"));
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            IBitmapService bitmapService = BitmapServiceProvider.Current;
            foreach (var f in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _images.Add(bitmapService.LoadFromFile(f));
            }

            base.Process(files, outputPath, options, onProgress, cancellationToken);
        }
        finally
        {
            _stitched?.Dispose();
            foreach (var img in _images)
            {
                try { img?.Dispose(); } catch { }
            }
        }
    }

    protected override void ProcessFile(string filePath, int fileIndex, int totalFiles, Dictionary<string, object>? options, Action<int, int, string>? onProgress, CancellationToken cancellationToken)
    {
        onProgress?.Invoke((fileIndex * 100) + 50, totalFiles * 100, ExecutionLocalizationOptions.Text(_language, "core_stitch_progress_image", ("current", fileIndex + 1), ("total", totalFiles)));
    }

    protected override void OnAllFilesProcessed(string? outputPath, int totalFiles, Action<int, int, string>? onProgress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        onProgress?.Invoke(totalFiles * 100, totalFiles * 100, ExecutionLocalizationOptions.Text(_language, "core_stitch_progress_saving"));
        IBitmapService bitmapService = BitmapServiceProvider.Current;
        _stitched = bitmapService.StitchVertical(_images);
        bitmapService.SaveToFile(_stitched, outputPath!, ClickraImageFormat.Png);
    }
}
