using Clickra.Core.Application;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Sys.Settings.Application;
using Clickra.Core.Modules.Sys.Settings.Presentation;
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Clickra.Core;
using Clickra.Core.Processors;

namespace Clickra;

/// <summary>Owns the process startup pipeline: console attachment, font
/// initialization, CLI argument parsing and dispatch.</summary>
internal static partial class ClickraStartup
{
    private const string CommandSummary = "Commands: ppt2pdf, word2pdf, excel2pdf, md2pdf, md2word, word2md, to-traditional, to-simplified, merge-pdf, compress-pdf, translate-pdf, decrypt-pdf, split-pdf, print-pdf, pdf2img, pdf2pptx, pdf2md, img2pdf, img-merge, img-stitch, rotate-right, rotate-left, rotate-180, flip-horizontal, flip-vertical, img-crop, img-to-png, img-to-jpg, img-to-webp, img-to-gif, img-to-heic, batch-rename";

    /// <summary>Runs the CLI pipeline, delegating command execution to
    /// <see cref="ClickraCli"/>.</summary>
    public static void Run(string[] args)
    {
        ClickraLog.Source = "cli";
        ClickraLog.Info("Startup", $"args={args.Length}");
        try
        {
            RunCore(args);
        }
        finally
        {
            ClickraLog.Info("Exit", $"exitCode={Environment.ExitCode}");
            ClickraLog.Flush();
        }
    }

    private static void RunCore(string[] args)
    {
        ClickraCli.AttachParentConsoleForCli(args);
        InitializeProcessEnvironment();
        if (HandleMetaCommand(args)) return;

        var argList = args.ToList();
        var cliOpts = ParseOptions(argList);

        if (TryHandleTargetFileDrop(args, argList)) return;

        if (argList.Count > 0 && !ConvertCommandRegistry.IsKnownCommand(argList[0]))
        {
            ClickraCli.ReportUnknownCommand(argList[0]);
            return;
        }

        if (argList.Count < 2)
        {
            PrintUsage();
            Environment.ExitCode = 1;
            return;
        }

        string command = argList[0].ToLowerInvariant();
        var files = ClickraCli.ExpandDirectoryArguments(
                command,
                argList.Skip(1).Where(f => !int.TryParse(f, out _)))
            .OrderBy(f => f)
            .ToList();
        if (files.Count == 0)
        {
            Console.WriteLine(ClickraCli.Loc("cli_err_prefix") + ClickraCli.Loc("cli_err_no_files_found", command));
            Environment.ExitCode = 1;
            return;
        }

        ExecuteConversionDispatch(command, files, cliOpts);
    }

    private static bool TryHandleTargetFileDrop(string[] args, List<string> argList)
    {
        if (argList.Count == 0 || ConvertCommandRegistry.IsKnownCommand(argList[0]))
            return false;

        if (!File.Exists(argList[0]) && !Directory.Exists(argList[0]))
            return false;

        var targetFiles = argList.Where(f => File.Exists(f) || Directory.Exists(f)).ToList();
        if (targetFiles.Count == 0)
            return false;

        if (TryDelegateToLauncher(args))
            return true;

        Console.WriteLine("[Warning] No command specified. Specify a command to run in headless CLI mode.");
        PrintUsage();
        Environment.ExitCode = 1;
        return true;
    }

    private static void ExecuteConversionDispatch(string command, List<string> files, RawCliOptions cliOpts)
    {
        string startTimeStr = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
        try
        {
            string outputDir = string.IsNullOrWhiteSpace(cliOpts.OutputDirOverride)
                ? StoragePathController.GetOutputDirectory(files[0])
                : Path.GetFullPath(cliOpts.OutputDirOverride);
            if (!string.IsNullOrWhiteSpace(cliOpts.OutputDirOverride))
            {
                Directory.CreateDirectory(outputDir);
            }
            var dispatchOptions = new ClickraCli.DispatchOptions(
                cliOpts.Quiet,
                outputDir,
                cliOpts.OutputDirOverride,
                cliOpts.HasCliLevel,
                cliOpts.CompressionLevel,
                cliOpts.HasPagesOption,
                cliOpts.PagesOption,
                cliOpts.PrinterOption,
                cliOpts.CopiesOption,
                cliOpts.FitToPageOption,
                cliOpts.DarkenOption,
                cliOpts.DuplexOption,
                cliOpts.PaperSizeOption,
                cliOpts.OrientationOption,
                cliOpts.KeepWordsOption,
                cliOpts.AreaOption);
            ClickraCli.DispatchCommandSwitch(command, files, dispatchOptions);
        }
        catch (ClickraCli.CliUsageException)
        {
            Environment.ExitCode = 1;
        }
        catch (Exception ex)
        {
            ReportDispatchError(command, startTimeStr, cliOpts.Quiet, ex);
        }
    }

    /// <summary>Configures the PDF font resolver; best-effort so a failure must
    /// never abort the process (PdfSharp falls back to its default resolver).</summary>
    private static void InitializeProcessEnvironment()
    {
        try { PdfSharp.Fonts.GlobalFontSettings.FontResolver = new ClickraFontResolver(); }
        catch (Exception ex) { ClickraLog.Warn("Startup", "Font resolver init failed", ex); }
    }

    /// <summary>Reports a dispatch failure: records it in the history when running
    /// quiet, prints the error, and waits for a key press in interactive mode.</summary>
    private static void ReportDispatchError(string command, string startTimeStr, bool quiet, Exception ex)
    {
        ClickraLog.Error(string.IsNullOrWhiteSpace(command) ? "Dispatch" : command, ex.Message, ex);
        if (quiet)
        {
            try
            {
                ConversionTaskLifecycle.RecordDispatchFailure(command, ex.Message, startTimeStr);
            }
            catch (Exception recordEx) { ClickraLog.Warn("Dispatch", "Failed to record the failed job", recordEx); }
        }
        Console.WriteLine($"Error: {ex.Message}");
        Console.WriteLine(ex.StackTrace);
        // Headless callers must be able to distinguish a failed conversion from success.
        Environment.ExitCode = 1;
    }

    internal sealed record RawCliOptions(
        bool Quiet,
        string? OutputDirOverride,
        bool HasCliLevel,
        string CompressionLevel,
        bool HasPagesOption,
        string PagesOption,
        string? PrinterOption,
        int CopiesOption,
        bool FitToPageOption,
        bool DarkenOption,
        string? DuplexOption,
        string? PaperSizeOption,
        string? OrientationOption,
        bool KeepWordsOption,
        string? AreaOption);

    /// <summary>Parses and removes global CLI options (quiet mode, output directory,
    /// compression level, page range, printer, copies, duplex, and paper size) from the argument list.</summary>
    private static RawCliOptions ParseOptions(List<string> argList)
    {
        bool quiet = true;
        if (argList.Contains("--quiet")) { argList.Remove("--quiet"); }
        if (argList.Contains("--no-ui")) { argList.Remove("--no-ui"); }
        if (argList.Contains("--headless")) { argList.Remove("--headless"); }
        if (argList.Contains("--show-ui"))
        {
            Console.WriteLine("[Warning] --show-ui is no longer supported; Clickra CLI runs in headless mode.");
            argList.Remove("--show-ui");
        }

        string? outputDirOverride = ClickraCli.ExtractOptionValue(argList, "--out-dir", "-o", "--out");
        bool hasCliLevel = argList.Contains("--level") || argList.Contains("--compression-level");
        string compressionLevel = ClickraCli.ExtractOptionValue(argList, "--level", "--compression-level") ?? "balanced";
        string? rawPagesOption = ClickraCli.ExtractOptionValue(argList, "--pages", "-p");
        bool hasPagesOption = !string.IsNullOrWhiteSpace(rawPagesOption);
        string pagesOption = rawPagesOption ?? "all";
        string? printerOption = ClickraCli.ExtractOptionValue(argList, "--printer", "-m");
        string? copiesStr = ClickraCli.ExtractOptionValue(argList, "--copies", "-c");
        int copiesOption = int.TryParse(copiesStr, out int cVal) ? Math.Max(1, cVal) : 1;
        bool fitToPageOption = !argList.Contains("--no-fit");
        if (argList.Contains("--no-fit")) argList.Remove("--no-fit");
        bool darkenOption = argList.Contains("--darken");
        if (darkenOption) argList.Remove("--darken");
        string? duplexOption = ClickraCli.ExtractOptionValue(argList, "--duplex", "-d");
        string? paperSizeOption = ClickraCli.ExtractOptionValue(argList, "--paper", "--paper-size");
        string? orientationOption = ClickraCli.ExtractOptionValue(argList, "--orientation", "--orient");

        bool keepWordsOption = argList.Remove("--keep-words");
        string? areaOption = ClickraCli.ExtractOptionValue(argList, "--area");

        return new RawCliOptions(
            quiet,
            outputDirOverride,
            hasCliLevel,
            compressionLevel,
            hasPagesOption,
            pagesOption,
            printerOption,
            copiesOption,
            fitToPageOption,
            darkenOption,
            duplexOption,
            paperSizeOption,
            orientationOption,
            keepWordsOption,
            areaOption);
    }

    /// <summary>Prints the CLI usage text to the console.</summary>
    private static void PrintUsage()
    {
        Console.WriteLine("Usage: Clickra <command> [options] <file...>");
        Console.WriteLine("Options: --headless / --quiet / --no-ui  (Run in background without GUI)");
        Console.WriteLine("         --show-ui          (Deprecated; CLI always runs in headless mode)");
        Console.WriteLine("         --info / --diagnostics (Print system environment and engine diagnostics)");
        Console.WriteLine("         --out-dir <dir> / -o <dir> / --out <dir>  (Write outputs to directory)");
        Console.WriteLine("         --level <small|balanced|high>  (PDF compression level)");
        Console.WriteLine("         --pages <range> / -p <range>  (Page range for print/split)");
        Console.WriteLine("         --printer <name> / -m <name>  (Printer name for PDF print)");
        Console.WriteLine("         --copies <count> / -c <count> (Number of print copies)");
        Console.WriteLine("         --duplex <simplex|long|short> (Duplex printing mode)");
        Console.WriteLine("         --paper <name>     (Paper size name for print, e.g. A4, Letter)");
        Console.WriteLine("         --orientation <auto|portrait|landscape> (Print orientation)");
        Console.WriteLine("         --darken           (Darken text and enhance contrast for print)");
        Console.WriteLine("         --keep-words       (to-traditional/to-simplified: change only characters, not words such as 软件/軟體)");
        Console.WriteLine("         --area <left,top,width,height>  (img-crop: the part to keep, in pixels or percent, e.g. 0,0,800,600 or 10%,10%,80%,80%)");
        Console.WriteLine("         batch-rename       (Batch rename files with numbering, regex, case conversion)");
        Console.WriteLine(CommandSummary);
    }

    /// <summary>Handles the version and visual-splitter pseudo-commands;
    /// returns true when one of them consumed the invocation.</summary>
    private static bool HandleMetaCommand(string[] args)
    {
        if (TryHandleBatchRenameArgs(args)) return true;
        if (TryHandleHelpArgs(args)) return true;
        if (TryHandleDiagnosticsArgs(args)) return true;
        if (TryHandleVersionOrNoArgs(args)) return true;
        if (TryHandleVisualSplitterArgs(args)) return true;

        return false;
    }

    private static bool TryHandleHelpArgs(string[] args)
    {
        if (args.Any(arg =>
                arg.Equals("--help", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-h", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("help", StringComparison.OrdinalIgnoreCase)))
        {
            PrintUsage();
            return true;
        }
        return false;
    }

    private static bool TryHandleDiagnosticsArgs(string[] args)
    {
        if (args.Any(arg =>
                arg.Equals("--info", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--diagnostics", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-i", StringComparison.OrdinalIgnoreCase)))
        {
            PrintPlatformDiagnostics();
            return true;
        }
        return false;
    }

    private static bool TryHandleVersionOrNoArgs(string[] args)
    {
        if (args.Length == 0)
        {
            if (TryDelegateToLauncher(args))
                return true;
            PrintUsage();
            return true;
        }

        if (args[0] == "-v" || args[0] == "--version")
        {
            var version = typeof(ClickraCli).Assembly.GetName().Version?.ToString(3) ?? "Unknown";
            Console.WriteLine($"Clickra v{version} (Modern Shell Edition)");
            Console.WriteLine("Author: Youchen Jiang");
            Console.WriteLine(CommandSummary);
            return true;
        }

        return false;
    }

    /// <summary>Opens the visual splitter for the first PDF when --visual-splitter or
    /// --splitter is passed; returns true when either flag consumed the invocation.</summary>
    private static bool TryHandleVisualSplitterArgs(string[] args)
    {
        if (!args[0].Equals("--visual-splitter", StringComparison.OrdinalIgnoreCase) &&
            !args[0].Equals("--splitter", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Console.WriteLine("[Warning] Visual splitter GUI is not supported in headless CLI mode. Use split-pdf --pages <range> <file.pdf>.");
        ClickraCli.PrintSplitPdfUsage();
        Environment.ExitCode = 1;
        return true;
    }

    /// <summary>Prints host platform, runtime environment, and detected conversion engines.</summary>
    private static void PrintPlatformDiagnostics()
    {
        var version = typeof(ClickraCli).Assembly.GetName().Version?.ToString(3) ?? "Unknown";
        Console.WriteLine($"Clickra v{version} (Universal Cross-Platform Edition)");
        Console.WriteLine($"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        Console.WriteLine($"Framework: {RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"Process Architecture: {RuntimeInformation.ProcessArchitecture}");
        Console.WriteLine($"Platform: {GetPlatformName()}");

        var office = SettingsPresentationController.Shared.GetOfficeReadiness();
        var lo = SettingsPresentationController.Shared.GetLibreOfficeState();

        Console.WriteLine();
        Console.WriteLine("Engines:");
        Console.WriteLine($"  - Microsoft Office: {(office.MicrosoftReady ? "Ready (COM)" : "Not Available")}");
        Console.WriteLine($"  - LibreOffice: {FormatLibreOfficeDetails(lo)}");
        Console.WriteLine($"  - Preferred Engine: {office.PreferredReadyEngine}");

        Console.WriteLine();
        Console.WriteLine("Capabilities:");
        Console.WriteLine("  - Headless CLI: Available");
        Console.WriteLine($"  - Console Interactive: {(!Console.IsOutputRedirected ? "Yes" : "No (Redirected)")}");
    }

    private static string GetPlatformName()
    {
        if (OperatingSystem.IsWindows()) return "Windows";
        if (OperatingSystem.IsLinux()) return "Linux";
        if (OperatingSystem.IsMacOS()) return "macOS";
        return "Other";
    }

    private static string FormatLibreOfficeDetails(LibreOfficePresentationState lo)
    {
        if (!lo.IsReady)
        {
            return "Not Found";
        }
        if (string.IsNullOrWhiteSpace(lo.InstalledVersion))
        {
            return $"Ready at {lo.ResolvedPath}";
        }
        return $"Ready ({lo.InstalledVersion}) at {lo.ResolvedPath}";
    }

    // ------------------------------------------------------------------
    // Launch routing: ClickraLauncher is the single L0 UI router.
    // When invoked directly without routing, delegate to ClickraLauncher.exe.
    // ------------------------------------------------------------------

    private const string RoutedEnvironmentVariable = "CLICKRA_LAUNCHER_ROUTED";

    /// <summary>
    /// Delegates UI invocation to ClickraLauncher.exe (the single L0 launch router)
    /// unless this process was already dispatched by ClickraLauncher.
    /// Returns true if delegated to ClickraLauncher; false to continue in NativeAOT mode.
    /// </summary>
    private static bool TryDelegateToLauncher(string[] args)
    {
        if (Environment.GetEnvironmentVariable(RoutedEnvironmentVariable) == "1")
            return false;

        string launcher = Path.Combine(AppContext.BaseDirectory, "ClickraLauncher.exe");
        if (!File.Exists(launcher))
            return false;

        try
        {
            var psi = new ProcessStartInfo(launcher) { UseShellExecute = false };
            foreach (string arg in args)
                psi.ArgumentList.Add(arg);
            using var proc = Process.Start(psi);
            return proc is not null;
        }
        catch
        {
            return false;
        }
    }
}
