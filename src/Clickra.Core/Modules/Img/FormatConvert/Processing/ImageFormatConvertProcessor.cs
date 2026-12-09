using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Linq;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Img.FormatConvert.Processing;
using Clickra.Core.Rendering;
using Clickra.Core.Modules.Img.Shared.Infrastructure;

/// <summary>Converts an image file to a target format (png / jpg / webp / gif / heic).
/// The target format is supplied through the "format" option; files that are
/// already in the target format are skipped so the source is never overwritten.</summary>
    public class ImageFormatConvertProcessor : MultiFileProcessorBase
    {
        private const string ExtHeic = ".heic";
        private const string ExtWebp = ".webp";
        private const string CodecHeic = "heic";
        private const string CodecWebp = "webp";
        private const string HeifExtensionProductId = "9PMMSR1CGPWG";

        private string? _outputPath;
        private string _format = "";
        private string _language = ClickraSettings.DefaultEmpty;

        public new void Process(List<string> files, string? outputPath, Dictionary<string, object>? options = null, Action<int, int, string>? onProgress = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(outputPath)) throw new ArgumentException("Output path is required for image format conversion.");
            _outputPath = outputPath;
            _format = options is not null && options.TryGetValue("format", out var fmt) ? Convert.ToString(fmt) ?? "" : "";
            _language = ExecutionLocalizationOptions.ReadLanguage(options);
            if (string.IsNullOrWhiteSpace(_format)) throw new ArgumentException("The 'format' option is required for image format conversion.");
            base.Process(files, outputPath, options, onProgress, cancellationToken);
        }

        protected override void ProcessFile(string filePath, int fileIndex, int totalFiles, Dictionary<string, object>? options, Action<int, int, string>? onProgress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            onProgress?.Invoke((fileIndex * 100) + 50, totalFiles * 100, ExecutionLocalizationOptions.Text(_language, "core_image_progress_file", ("name", Path.GetFileName(filePath)), ("current", fileIndex + 1), ("total", totalFiles)));

            if (!System.IO.File.Exists(filePath)) throw new FileNotFoundException("Image file not found", filePath);

            string sourceExt = Path.GetExtension(filePath).ToLowerInvariant();
            string targetExt = "." + _format.TrimStart('.').ToLowerInvariant();
            if (sourceExt == targetExt)
            {
                onProgress?.Invoke((fileIndex * 100) + 100, totalFiles * 100, ExecutionLocalizationOptions.Text(_language, "core_image_already_target", ("name", Path.GetFileName(filePath)), ("format", _format.TrimStart('.').ToUpperInvariant())));
                return;
            }

            IBitmapService bitmapService = BitmapServiceProvider.Current;
            if (WicImageHelper.IsHeifExtension(sourceExt) && !bitmapService.IsHeicDecoderAvailable())
            {
                throw new NotSupportedException(Localize("error_heic_decoder_missing", _language));
            }

            if (string.Equals(_format, CodecHeic, StringComparison.OrdinalIgnoreCase))
            {
                SaveAsHeic(filePath, _outputPath!, _language);
            }
            else if (string.Equals(_format, CodecWebp, StringComparison.OrdinalIgnoreCase))
            {
                using IBitmapImage image = bitmapService.LoadFromFile(filePath);
                bitmapService.SaveToFile(image, _outputPath!, ClickraImageFormat.Webp, 90, _language);
            }
            else
            {
                ClickraImageFormat targetFormat = ToClickraImageFormat(_format);
                using IBitmapImage image = bitmapService.LoadFromFile(filePath);
                bitmapService.SaveToFile(image, _outputPath!, targetFormat, quality: 0, _language);
            }
        }

        private static string Localize(string key, string language) => Localization.T(key, language);

        /// <summary>
        /// Saves the image as HEIC using Windows WIC / WinRT (Microsoft HEIF Encoder).
        /// When a Windows HEIF/HEIC extension is present it is used directly; otherwise this throws
        /// with a localized, actionable message rather than producing a non-conformant file.
        /// </summary>
        public static void SaveAsHeic(string inputPath, string outputPath, string language = "")
        {
            if (!IsHeicEncodingSupported())
            {
                throw new NotSupportedException(Localize("error_heic_codec_missing", language));
            }
            IBitmapService bitmapService = BitmapServiceProvider.Current;
            using IBitmapImage image = bitmapService.LoadFromFile(inputPath);
            bitmapService.SaveToFile(image, outputPath, ClickraImageFormat.Heic, 90, language);
        }

        /// <summary>Saves an already-loaded image as HEIC with an explicit encoder quality (1-100).</summary>
        public static void SaveAsHeic(System.Drawing.Image image, string outputPath, long quality, string language = "")
        {
            if (!IsHeicEncodingSupported())
            {
                throw new NotSupportedException(Localize("error_heic_codec_missing", language));
            }
            WicImageHelper.SaveAsHeic(image, outputPath, quality, language);
        }

        /// <summary>Whether the system exposes a HEIF/HEIC encoder (Microsoft HEIF Encoder in WIC/WinRT).</summary>
        public static bool IsHeicEncodingSupported() => BitmapServiceProvider.Current.IsHeicEncoderAvailable();

        /// <summary>Whether WebP output is available.</summary>
        public static bool IsWebpEncodingSupported() => BitmapServiceProvider.Current.IsWebpEncoderAvailable();

        /// <summary>The codec a target format must encode with ("heic" or "webp"); null for
        /// formats GDI+ encodes out of the box (png/jpg/gif) and unknown formats.</summary>
        public static string? GetRequiredCodec(string format) => format.TrimStart('.').ToLowerInvariant() switch
        {
            CodecHeic => CodecHeic,
            CodecWebp => null,
            "png" or "jpg" or "jpeg" or "gif" => null,
            _ => null
        };

        /// <summary>Microsoft Store URI of the free extension that provides the given codec;
        /// null when the codec needs no Store install.</summary>
        public static Uri? GetCodecStoreUri(string codec) => codec.ToLowerInvariant() switch
        {
            CodecHeic => BuildStoreUri(HeifExtensionProductId),
            _ => null
        };

        private static Uri BuildStoreUri(string productId) => new($"ms-windows-store://pdp/?productid={productId}");

        /// <summary>The codec the command needs for these files but the system lacks, or null
        /// when every output can be encoded. Covers img-to-heic / img-to-webp targets and
        /// HEIC source decoding for any image format conversion.</summary>
        public static string? GetMissingCodecForCommand(string command, IEnumerable<string> files)
        {
            // HEIC/HEIF aliases all route through the same Windows decoder.
            if (!BitmapServiceProvider.Current.IsHeicDecoderAvailable() && files.Any(f => WicImageHelper.IsHeifExtension(Path.GetExtension(f))))
            {
                return CodecHeic;
            }

            string? codec = string.Equals(command, "img-to-heic", StringComparison.OrdinalIgnoreCase) ? CodecHeic : null;

            return codec switch
            {
                CodecHeic => IsHeicEncodingSupported() ? null : CodecHeic,
                _ => null
            };
        }

        public static ClickraImageFormat ToClickraImageFormat(string format) => format.TrimStart('.').ToLowerInvariant() switch
        {
            "png" => ClickraImageFormat.Png,
            "jpg" or "jpeg" => ClickraImageFormat.Jpeg,
            "webp" => ClickraImageFormat.Webp,
            "gif" => ClickraImageFormat.Gif,
            "heic" => ClickraImageFormat.Heic,
            _ => throw new NotSupportedException($"Unsupported target image format: {format}")
        };

        /// <summary>Maps target formats handled by GDI+ to their encoder; modern formats
        /// such as WebP and HEIC use their dedicated conversion paths instead.</summary>
        public static ImageFormat ToImageFormat(string format) => format.TrimStart('.').ToLowerInvariant() switch
        {
            "png" => ImageFormat.Png,
            "jpg" or "jpeg" => ImageFormat.Jpeg,
            "gif" => ImageFormat.Gif,
            _ => throw new NotSupportedException($"Unsupported target image format: {format}")
        };

        /// <summary>The canonical output extension for a target format name (e.g. "jpeg" → ".jpg").</summary>
        public static string ToOutputExtension(string format) => format.TrimStart('.').ToLowerInvariant() switch
        {
            "png" => ".png",
            "jpg" or "jpeg" => ".jpg",
            CodecWebp => ExtWebp,
            "gif" => ".gif",
            CodecHeic => ExtHeic,
            _ => throw new NotSupportedException($"Unsupported target image format: {format}")
        };
    }
