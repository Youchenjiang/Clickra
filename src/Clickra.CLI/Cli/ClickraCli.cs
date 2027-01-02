using Clickra.Core.Modules.Sys.Settings.Application;
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Clickra.Core;
using Clickra.Core.Application;
using Clickra.Core.Modules.Img.Compression.Application;
using Clickra.Core.Modules.Img.Crop.Application;
using Clickra.Core.Modules.Img.Merge.Application;
using Clickra.Core.Modules.Img.Stitch.Application;
using Clickra.Core.Modules.Img.ToPdf.Application;
using Clickra.Core.Modules.Img.Turn.Application;
using Clickra.Core.Modules.Doc.ChineseText.Application;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Modules.Doc.WordMarkdown.Application;
using Clickra.Core.Modules.Pdf.Compression.Application;
using Clickra.Core.Modules.Pdf.Decrypt.Application;
using Clickra.Core.Modules.Pdf.Merge.Application;
using Clickra.Core.Modules.Pdf.Print.Application;
using Clickra.Core.Modules.Pdf.Rotate.Application;
using Clickra.Core.Modules.Pdf.Split.Application;
using Clickra.Core.Modules.Pdf.ToImage.Application;
using Clickra.Core.Modules.Pdf.ToMarkdown.Application;
using Clickra.Core.Modules.Pdf.ToPptx.Application;
using Clickra.Core.Modules.Pdf.Translation.Application;
using Clickra.Core.Presentation.Convert;
using Clickra.Core.Processors;

namespace Clickra;

partial class ClickraCli
{
        private const string ErrorProcessingFailedKey = "error_processing_failed";

        /// <summary>Immutable options captured before CLI command dispatch begins.</summary>
        internal sealed record DispatchOptions(
            bool Quiet,
            string OutputDir,
            string? OutputDirOverride,
            bool HasCliLevel,
            string CompressionLevel,
            bool HasPagesOption,
            string PagesOption,
            string? PrinterOption = null,
            int CopiesOption = 1,
            bool FitToPageOption = true,
            bool DarkenOption = false,
            string? DuplexOption = null,
            string? PaperSizeOption = null,
            string? OrientationOption = null,
            bool KeepWordsOption = false,
            string? AreaOption = null);

        static void ShowWarning(string msg, string title) =>
            Console.WriteLine($"[Warning] {title}: {msg}");

        internal static void PrintSplitPdfUsage()
        {
            Console.WriteLine("Usage: Clickra split-pdf --pages <range> [options] <file.pdf...>");
            Console.WriteLine("  --pages <range> / -p <range>  Page range to extract (e.g. 1-3,5) [required]");
            Console.WriteLine("  --out-dir <dir> / -o <dir>    Write output PDFs to directory");
        }

        /// <summary>CLI entry point: delegates the whole startup pipeline (console
        /// attachment, dashboard launch, argument parsing and dispatch) to
        /// <see cref="ClickraStartup"/>.</summary>
        [STAThread]
        static void Main(string[] args)
        {
            if (!OperatingSystem.IsWindows())
            {
                Clickra.Core.Rendering.PdfiumFallbackFontProvider.Register(() =>
                {
                    using var stream = typeof(ClickraCli).Assembly.GetManifestResourceStream("Clickra.CLI.Assets.NotoSansTC-Regular.ttf");
                    if (stream is null) return null;
                    using var ms = new MemoryStream();
                    stream.CopyTo(ms);
                    return ms.ToArray();
                });
            }
            ClickraStartup.Run(args);
        }

        /// <summary>Compresses each PDF in quiet mode, printing progress to the console.</summary>
        private static void HandleCompressPdfQuiet(List<string> files, string outputDir, bool hasCliLevel, string compressionLevel)
        {
            IReadOnlyDictionary<string, object>? options = hasCliLevel
                ? new Dictionary<string, object>
                {
                    [CompressPdfUseCase.LevelOptionKey] = compressionLevel
                }
                : null;
            RunQuietUseCase(
                CompressPdfUseCase.CommandName,
                files,
                options,
                outputDir,
                observer: new QuietCompressObserver(files));
        }

        /// <summary>Translates each PDF in quiet mode, saving render debug logs and a health
        /// report per file; sets the exit code when any file fails.</summary>
        private static void HandleTranslatePdfQuiet(List<string> files, string outputDir)
        {
            string targetLang = SettingsController.TranslationTargetLanguage;
            bool translationFailed = false;
            for (int i = 0; i < files.Count; i++)
            {
                var f = files[i];
                if (!File.Exists(f))
                {
                    Console.WriteLine($"[Warning] {Loc("cli_warn_file_missing_skip", f, i + 1, files.Count)}");
                    translationFailed = true;
                    continue;
                }

                string dbgLog = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(f) + "_renderdbg.log");
                string healthReport = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(f) + "_translated_health.json");
                ClickraDebug.Clear();
                Console.WriteLine($"[Progress] {Loc("cli_progress_translating_pdf_start", Path.GetFileName(f), i + 1, files.Count)}");
                WriteConsoleProgress(0, 100, Loc("cli_progress_translating_pdf", Path.GetFileName(f), i + 1, files.Count));
                var progress = new SynchronousProgress<ConversionProgress>(state =>
                    WriteConsoleProgress(state.Current, state.Total, state.Message));
                ConversionResult result = ExecuteUseCase(
                    TranslatePdfUseCase.CommandName,
                    new[] { f },
                    new Dictionary<string, object>
                    {
                        [TranslatePdfUseCase.TargetLanguageOptionKey] = targetLang
                    },
                    outputDir,
                    progress);

                if (result.Status == ConversionResultStatus.Succeeded)
                {
                    WriteConsoleProgress(100, 100, Loc("cli_progress_translating_pdf_done", Path.GetFileName(f), i + 1, files.Count));
                    FinishConsoleProgressLine();
                    ClickraDebug.SaveTo(dbgLog);
                    Console.WriteLine($"[Debug] Render log: {dbgLog} ({ClickraDebug.GetLinesSnapshot().Count} entries)");
                    continue;
                }

                translationFailed = true;
                FinishConsoleProgressLine();
                if (result.FailureKind == ConversionFailureKind.DirectoryNotFound)
                {
                    Console.WriteLine($"[Warning] {Loc("cli_warn_translate_dir_vanished", f)}");
                }
                else if (result.FailureKind == ConversionFailureKind.FileNotFound)
                {
                    Console.WriteLine($"[Warning] {Loc("cli_warn_translate_file_vanished", f)}");
                }
                else
                {
                    ClickraDebug.SaveTo(dbgLog);
                    Console.WriteLine($"[Error] {Loc("cli_err_translate_failed", f, result.Error ?? "")}");
                    Console.WriteLine($"[Debug] Health report: {healthReport}");
                }
            }
            if (translationFailed) Environment.ExitCode = 1;
        }

        /// <summary>Routes a command to the office, PDF or image dispatcher and reports
        /// unknown commands.</summary>
        internal static void DispatchCommandSwitch(
            string command,
            List<string> files,
            DispatchOptions options)
        {
            if (DispatchOfficeCommand(command, files, options)) return;
            if (DispatchMarkdownCommand(command, files, options.Quiet, options.OutputDir, options.OutputDirOverride)) return;
            if (DispatchChineseCommand(command, files, options)) return;
            if (DispatchPageCommand(command, files, options)) return;
            if (DispatchPdfCommand(command, files, options)) return;
            if (DispatchImageCommand(command, files, options.Quiet, options.OutputDir, options.OutputDirOverride)) return;

            ReportUnknownCommand(command);
        }

        /// <summary>Says that the command does not exist and lets the process end with an error code.</summary>
        internal static void ReportUnknownCommand(string command)
        {
            Console.WriteLine(Loc("cli_err_prefix") + Loc("cli_err_unknown_command", command));
            Console.WriteLine("Run 'Clickra --help' for the list of commands.");
            Environment.ExitCode = 1;
        }

        /// <summary>Handles local Markdown conversion without requiring an Office engine.</summary>
        private static bool DispatchMarkdownCommand(string command, List<string> files, bool quiet, string outputDir, string? outputDirOverride)
        {
            if (!ConversionExecutionController.HasCapability(command, ConversionCapability.MarkdownOptions)) return false;

            string[] allowed = ConvertCommandRegistry.GetAllowedExtensions(command);
            ValidateExtensions(files, command, quiet, allowed);
            RequireMinFiles(files, command, ConvertCommandRegistry.GetMinFiles(command), quiet);
            HandleMarkdownQuiet(command, files, outputDir, outputDirOverride);
            return true;
        }

        private static void HandleMarkdownQuiet(
            string command,
            IReadOnlyList<string> files,
            string outputDir,
            string? outputDirOverride)
            => RunQuietUseCase(
                command,
                files,
                MarkdownPdfOptions.Create(),
                string.IsNullOrWhiteSpace(outputDirOverride) ? null : outputDir);

        /// <summary>Handles the conversion between Simplified and Traditional Chinese.</summary>
        private static bool DispatchChineseCommand(string command, List<string> files, DispatchOptions options)
        {
            if (command is not (ChineseConversionUseCase.TraditionalCommand or ChineseConversionUseCase.SimplifiedCommand)) return false;

            ValidateExtensions(files, command, options.Quiet, ConvertCommandRegistry.GetAllowedExtensions(command));
            RequireMinFiles(files, command, ConvertCommandRegistry.GetMinFiles(command), options.Quiet);
            RunQuietUseCase(
                command,
                files,
                new Dictionary<string, object> { [ChineseConversionOptions.WordingKey] = !options.KeepWordsOption },
                options.OutputDir);
            return true;
        }

        /// <summary>Handles the commands that turn PDF files and pictures, and the ones that mirror or crop pictures.</summary>
        private static bool DispatchPageCommand(string command, List<string> files, DispatchOptions options)
        {
            Dictionary<string, object>? useCaseOptions = null;
            switch (command)
            {
                case RotateUseCase.RightCommand or RotateUseCase.LeftCommand or RotateUseCase.HalfCommand:
                case ImageFlipUseCase.HorizontalCommand or ImageFlipUseCase.VerticalCommand:
                    break;
                case ImageCropUseCase.CommandName when string.IsNullOrWhiteSpace(options.AreaOption):
                    Console.WriteLine("[Error] img-crop requires --area <left,top,width,height>, in pixels or percent, e.g. 0,0,800,600 or 10%,10%,80%,80%.");
                    Environment.ExitCode = 1;
                    return true;
                case ImageCropUseCase.CommandName:
                    useCaseOptions = new() { [ImageCropOptions.AreaKey] = options.AreaOption };
                    break;
                default:
                    return false;
            }

            ValidateExtensions(files, command, options.Quiet, ConvertCommandRegistry.GetAllowedExtensions(command));
            RequireMinFiles(files, command, ConvertCommandRegistry.GetMinFiles(command), options.Quiet);
            RunQuietUseCase(command, files, useCaseOptions, options.OutputDirOverride ?? options.OutputDir);
            return true;
        }

        /// <summary>Handles office-conversion commands (ppt2pdf, word2pdf, excel2pdf) and word2md.</summary>
        private static bool DispatchOfficeCommand(string command, List<string> files, DispatchOptions options)
        {
            bool quiet = options.Quiet;
            switch (command)
            {
                case "ppt2pdf":
                    ValidateExtensions(files, command, quiet, ".pptx", ".ppt");
                    HandleOfficeToPdfQuiet(command, files);
                    return true;
                case "word2pdf":
                    ValidateExtensions(files, command, quiet, ".docx", ".doc");
                    HandleOfficeToPdfQuiet(command, files);
                    return true;
                case WordToMarkdownUseCase.CommandName:
                    ValidateExtensions(files, command, quiet, ".docx", ".doc");
                    RunQuietUseCase(command, files, null, string.IsNullOrWhiteSpace(options.OutputDirOverride) ? null : options.OutputDir);
                    return true;
                case "excel2pdf":
                    ValidateExtensions(files, command, quiet, ".xlsx", ".xls");
                    HandleOfficeToPdfQuiet(command, files);
                    return true;
                default:
                    return false;
            }
        }

        private static void HandleOfficeToPdfQuiet(string command, IReadOnlyList<string> files)
            => RunQuietUseCase(command, files, null, outputDir: null);

        /// <summary>Handles PDF commands (merge, compress, split, translate, decrypt, print).</summary>
        private static bool DispatchPdfCommand(
            string command,
            List<string> files,
            DispatchOptions options)
        {
            switch (command)
            {
                case "merge-pdf":
                    return DispatchPdfCase(command, files, options.Quiet, 2,
                        () => HandleMergePdfQuiet(files, options.OutputDir));
                case "compress-pdf":
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => HandleCompressPdfQuiet(files, options.OutputDir, options.HasCliLevel, options.CompressionLevel));
                case "split-pdf":
                    if (!options.HasPagesOption)
                    {
                        Console.WriteLine("[Error] split-pdf requires --pages <range> (or -p <range>) in CLI mode.");
                        PrintSplitPdfUsage();
                        Environment.ExitCode = 1;
                        return true;
                    }
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => HandleSplitPdfQuiet(files, options.OutputDir, options.PagesOption));
                case "translate-pdf":
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => HandleTranslatePdfQuiet(files, options.OutputDir));
                case "decrypt-pdf":
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => HandleDecryptPdfQuiet(files, options.OutputDir));
                case "print-pdf":
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => HandlePrintPdfQuiet(files, options));
                case "pdf2img":
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => HandlePdf2ImgQuiet(files, options));
                case PdfToPptxUseCase.CommandName:
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => HandlePdf2PptxQuiet(files, options));
                case PdfToMarkdownUseCase.CommandName:
                    return DispatchPdfCase(command, files, options.Quiet, 1,
                        () => RunQuietUseCase(command, files, null, options.OutputDir));
                default:
                    return false;
            }
        }

        /// <summary>Validates a PDF command's arguments, then runs the quiet handler;
        /// returns true (the command was consumed).</summary>
        private static bool DispatchPdfCase(string command, List<string> files, bool quiet, int minFiles, Action quietAction)
        {
            ValidateExtensions(files, command, quiet, ".pdf");
            RequireMinFiles(files, command, minFiles, quiet);
            quietAction();
            return true;
        }

        /// <summary>Runs merge-pdf in quiet mode, preserving the shared output directory.</summary>
        private static void HandleMergePdfQuiet(List<string> files, string outputDir)
            => RunQuietUseCase(MergePdfUseCase.CommandName, files, null, outputDir);

        /// <summary>Runs the split-pdf command in quiet mode, writing one output file per input.</summary>
        private static void HandleSplitPdfQuiet(List<string> files, string outputDir, string pagesOption)
        {
            var interaction = new DelegateConversionInteraction(
                (_, _, _, _) => Task.FromResult<string?>(null),
                (_, _, _) => Task.FromResult<string?>(pagesOption),
                (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));
            RunQuietUseCase(
                SplitPdfUseCase.CommandName,
                files,
                new Dictionary<string, object>
                {
                    [SplitPdfUseCase.PagesOptionKey] = pagesOption
                },
                outputDir,
                interaction,
                new QuietSplitObserver(files));
        }

        /// <summary>Runs the print-pdf command in quiet mode, streaming to the specified printer.</summary>
        private static void HandlePrintPdfQuiet(List<string> files, DispatchOptions cliOptions)
        {
            PrintDuplexMode duplex = PrintDuplexMode.Simplex;
            if (!string.IsNullOrWhiteSpace(cliOptions.DuplexOption))
            {
                if (Enum.TryParse<PrintDuplexMode>(cliOptions.DuplexOption, true, out var parsedDx))
                    duplex = parsedDx;
                else if (cliOptions.DuplexOption.Equals("long", StringComparison.OrdinalIgnoreCase) || cliOptions.DuplexOption.Equals("vertical", StringComparison.OrdinalIgnoreCase))
                    duplex = PrintDuplexMode.DuplexLongEdge;
                else if (cliOptions.DuplexOption.Equals("short", StringComparison.OrdinalIgnoreCase) || cliOptions.DuplexOption.Equals("horizontal", StringComparison.OrdinalIgnoreCase))
                    duplex = PrintDuplexMode.DuplexShortEdge;
            }

            PrintOrientation orientation = PrintOrientation.Auto;
            if (!string.IsNullOrWhiteSpace(cliOptions.OrientationOption))
            {
                orientation = PrintPdfOptions.ParseOrientation(cliOptions.OrientationOption);
            }

            var options = new PrintPdfOptions(
                cliOptions.PrinterOption,
                cliOptions.PagesOption,
                cliOptions.CopiesOption,
                200,
                cliOptions.FitToPageOption,
                SettingsPresentationController.Shared.Language,
                cliOptions.DarkenOption,
                2.2,
                duplex,
                cliOptions.PaperSizeOption,
                orientation).ToDictionary();

            RunQuietUseCase(
                PrintPdfUseCase.CommandName,
                files,
                options,
                StoragePathController.GetOutputDirectory(files[0]));
        }

        /// <summary>Runs the pdf2img command in quiet mode.</summary>
        private static void HandlePdf2ImgQuiet(List<string> files, DispatchOptions cliOptions)
        {
            var planOptions = new Dictionary<string, object>();
            if (!string.IsNullOrEmpty(cliOptions.PagesOption))
            {
                planOptions[PdfToImageOptions.PagesOptionKey] = cliOptions.PagesOption;
            }
            RunQuietUseCase(PdfToImageUseCase.CommandName, files, planOptions, cliOptions.OutputDir);
        }

        /// <summary>Runs the pdf2pptx command in quiet mode.</summary>
        private static void HandlePdf2PptxQuiet(List<string> files, DispatchOptions cliOptions)
            => RunQuietUseCase(
                PdfToPptxUseCase.CommandName,
                files,
                new Dictionary<string, object> { [PdfToPptxOptions.PagesOptionKey] = cliOptions.PagesOption },
                cliOptions.OutputDir);

        /// <summary>Handles image conversion, merge and stitching commands.</summary>
        private static bool DispatchImageCommand(string command, List<string> files, bool quiet, string outputDir, string? outputDirOverride)
        {
            string[] allowed = ConvertCommandRegistry.GetAllowedExtensions(command);
            switch (command)
            {
                case "img2pdf":
                    ValidateExtensions(files, command, quiet, allowed);
                    RequireMinFiles(files, command, 1, quiet);
                    HandleImg2PdfQuiet(files, outputDir);
                    return true;
                case "img-merge":
                    ValidateExtensions(files, command, quiet, allowed);
                    RequireMinFiles(files, command, 2, quiet);
                    HandleImgMergeQuiet(files, outputDir);
                    return true;
                case "img-stitch":
                    ValidateExtensions(files, command, quiet, allowed);
                    RequireMinFiles(files, command, 2, quiet);
                    HandleImgStitchQuiet(files, outputDir);
                    return true;
                case "img-compress":
                    ValidateExtensions(files, command, quiet, allowed);
                    RequireMinFiles(files, command, ConvertCommandRegistry.GetMinFiles(command), quiet);
                    HandleImgCompressQuiet(files, outputDirOverride ?? outputDir);
                    return true;
                case "img-to-png":
                case "img-to-jpg":
                case "img-to-webp":
                case "img-to-gif":
                case "img-to-heic":
                    return DispatchImageFormatCommand(command, files, quiet, outputDir);
                default:
                    return false;
            }
        }

        /// <summary>Validates and dispatches one of the img-to-* format conversion commands.</summary>
        private static bool DispatchImageFormatCommand(string command, List<string> files, bool quiet, string outputDir)
        {
            string[] allowed = ConvertCommandRegistry.GetAllowedExtensions(command);
            ValidateExtensions(files, command, quiet, allowed);
            RequireMinFiles(files, command, ConvertCommandRegistry.GetMinFiles(command), quiet);

            HandleImageFormatQuiet(command, files, outputDir);

            return true;
        }

        /// <summary>Converts images to the requested format in quiet mode using one shared output directory.</summary>
        private static void HandleImageFormatQuiet(string command, List<string> files, string outputDir)
            => RunQuietUseCase(command, files, null, outputDir);

        /// <summary>Merges images into one PDF in quiet mode.</summary>
        private static void HandleImgMergeQuiet(List<string> files, string outputDir)
            => RunQuietUseCase(ImgMergeUseCase.CommandName, files, null, outputDir);

        /// <summary>Stitches images into one PNG in quiet mode.</summary>
        private static void HandleImgStitchQuiet(List<string> files, string outputDir)
            => RunQuietUseCase(ImgStitchUseCase.CommandName, files, null, outputDir);

        /// <summary>Compresses images in quiet mode using one shared output directory.</summary>
        private static void HandleImgCompressQuiet(List<string> files, string outputDir)
            => RunQuietUseCase(ImgCompressUseCase.CommandName, files, null, outputDir);

        /// <summary>Converts each image to its own PDF in quiet mode.</summary>
        private static void HandleImg2PdfQuiet(List<string> files, string outputDir)
        {
            RunQuietUseCase(
                Img2PdfUseCase.CommandName,
                files,
                null,
                outputDir,
                observer: new QuietImg2PdfObserver(files),
                reportProgress: false);

            Console.WriteLine($"[Progress] {Loc("cli_progress_converting_image_saving")}");
        }

        /// <summary>Removes the password from each PDF in quiet mode, translating
        /// password errors into a localized message.</summary>
        private static void HandleDecryptPdfQuiet(List<string> files, string outputDir)
        {
            string passwordError = Localization.T(
                "error_pdf_password_quiet",
                SettingsController.Language);
            var interaction = new DelegateConversionInteraction(
                (_, _, _, _) => Task.FromException<string?>(new InvalidOperationException(passwordError)),
                (_, _, _) => Task.FromResult<string?>(null),
                (_, _, _) => Task.FromResult<IReadOnlyDictionary<string, object>?>(null));
            RunQuietUseCase(
                DecryptPdfUseCase.CommandName,
                files,
                null,
                outputDir,
                interaction,
                new QuietDecryptObserver(files));
        }

        private static void RunQuietUseCase(
            string command,
            IReadOnlyList<string> files,
            IReadOnlyDictionary<string, object>? options,
            string? outputDir,
            IConversionInteraction? interaction = null,
            IConversionExecutionObserver? observer = null,
            bool reportProgress = true)
        {
            IProgress<ConversionProgress>? progress = reportProgress
                ? new SynchronousProgress<ConversionProgress>(state =>
                    WriteConsoleProgress(state.Current, state.Total, state.Message))
                : null;

            try
            {
                var validFiles = files.Where(f => !string.IsNullOrWhiteSpace(f)).ToList();
                RequireMinFiles(validFiles, command, 1, quiet: true);
                ConversionResult result = ExecuteUseCase(
                    command,
                    validFiles,
                    options,
                    outputDir,
                    progress,
                    interaction,
                    observer);

                if (reportProgress)
                    FinishConsoleProgressLine();

                if (result.Status != ConversionResultStatus.Succeeded)
                    throw new InvalidOperationException(result.Error ?? Loc(ErrorProcessingFailedKey));
                foreach (FileNoticeInfo notice in result.FileNotices)
                    Console.WriteLine($"[Notice] {Path.GetFileName(notice.Path)}: {notice.Message}");
            }
            catch
            {
                if (reportProgress)
                    FinishConsoleProgressLine();
                throw;
            }
        }

        private static ConversionResult ExecuteUseCase(
            string command,
            IReadOnlyList<string> files,
            IReadOnlyDictionary<string, object>? options,
            string? outputDir,
            IProgress<ConversionProgress>? progress = null,
            IConversionInteraction? interaction = null,
            IConversionExecutionObserver? observer = null)
        {
            _ = ConversionUseCases.GetRequired(command);
            ConversionPlan plan = ConversionExecutionService.Plan(
                command,
                files,
                options,
                outputOverride: outputDir,
                TrackTaskLifecycle: false);

            return ConversionExecutionService.Execute(
                plan,
                interaction,
                progress,
                observer);
        }

        private sealed class QuietDecryptObserver(IReadOnlyList<string> files) : IConversionExecutionObserver
        {
            public void OnTaskStarted(string taskId) { }

            public void OnFileStarting(int fileIndex) =>
                Console.WriteLine($"[Progress] {Loc("cli_progress_decrypting_pdf", Path.GetFileName(files[fileIndex]), fileIndex + 1, files.Count)}");
        }

        private sealed class QuietSplitObserver(IReadOnlyList<string> files) : IConversionExecutionObserver
        {
            public void OnTaskStarted(string taskId) { }

            public void OnFileStarting(int fileIndex) =>
                Console.WriteLine($"[Progress] {Loc("cli_progress_splitting_pdf", Path.GetFileName(files[fileIndex]), fileIndex + 1, files.Count)}");
        }

        private sealed class QuietCompressObserver(IReadOnlyList<string> files) : IConversionExecutionObserver
        {
            public void OnTaskStarted(string taskId) { }

            public void OnFileStarting(int fileIndex) =>
                Console.WriteLine($"[Progress] {Loc("cli_progress_compressing_pdf", Path.GetFileName(files[fileIndex]), fileIndex + 1, files.Count)}");
        }

        private sealed class QuietImg2PdfObserver(IReadOnlyList<string> files) : IConversionExecutionObserver
        {
            public void OnTaskStarted(string taskId) { }

            public void OnFileStarting(int fileIndex) =>
                Console.WriteLine($"[Progress] {Loc("cli_progress_converting_image", Path.GetFileName(files[fileIndex]), fileIndex + 1, files.Count)}");
        }

        private sealed class SynchronousProgress<T>(Action<T> report) : IProgress<T>
        {
            public void Report(T value) => report(value);
        }
    }
