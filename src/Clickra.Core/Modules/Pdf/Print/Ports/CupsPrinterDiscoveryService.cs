#if !WINDOWS
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Clickra.Core.Modules.Pdf.Print.Ports;

/// <summary>
/// CUPS-backed printer discovery and capability service for macOS and Linux.
/// </summary>
internal static class CupsPrinterDiscoveryService
{
    private const int CommandTimeoutMs = 5000;
    private static readonly string[] TrustedCupsSearchDirs = ["/usr/bin", "/bin", "/usr/local/bin", "/opt/homebrew/bin"];

    public static string? ResolveCupsExecutable(string toolName)
    {
        if (string.IsNullOrWhiteSpace(toolName) ||
            toolName.Contains('/') ||
            toolName.Contains('\\') ||
            toolName.StartsWith('-'))
        {
            return null;
        }

        foreach (string dir in TrustedCupsSearchDirs)
        {
            string candidate = System.IO.Path.Combine(dir, toolName);
            if (System.IO.File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }

    private const string LpstatCommand = "lpstat";

    public static IReadOnlyList<string> GetInstalledPrinters()
    {
        var (exitE, outE, _) = RunCupsCommand(LpstatCommand, ["-e"]);
        string? eOut = exitE == 0 ? outE : null;
        string? aOut = null;
        if (string.IsNullOrWhiteSpace(eOut))
        {
            var (exitA, outA, _) = RunCupsCommand(LpstatCommand, ["-a"]);
            if (exitA == 0)
            {
                aOut = outA;
            }
        }
        return CupsPrintParser.ParseInstalledPrinters(eOut, aOut);
    }

    public static string? GetDefaultPrinter()
    {
        var (exit, stdout, _) = RunCupsCommand(LpstatCommand, ["-d"]);
        return exit == 0 ? CupsPrintParser.ParseDefaultPrinter(stdout) : null;
    }

    public static IReadOnlyList<string> GetSupportedPaperSizes(string? printerName)
    {
        string? target = !string.IsNullOrWhiteSpace(printerName) ? printerName.Trim() : GetDefaultPrinter();
        if (string.IsNullOrWhiteSpace(target) || !CupsPrintParser.IsValidPrinterName(target))
        {
            return CupsPrintParser.ParseSupportedPaperSizes(null);
        }

        var (exit, stdout, _) = RunCupsCommand("lpoptions", ["-p", target, "-l"]);
        return CupsPrintParser.ParseSupportedPaperSizes(exit == 0 ? stdout : null);
    }

    public static bool CanDuplex(string? printerName)
    {
        string? target = !string.IsNullOrWhiteSpace(printerName) ? printerName.Trim() : GetDefaultPrinter();
        if (string.IsNullOrWhiteSpace(target) || !CupsPrintParser.IsValidPrinterName(target))
        {
            return false;
        }

        var (exit, stdout, _) = RunCupsCommand("lpoptions", ["-p", target, "-l"]);
        return exit == 0 && CupsPrintParser.ParseCanDuplex(stdout);
    }

    public static (bool IsOfflineOrPaused, string Reason) GetPrinterState(string printerName)
    {
        if (string.IsNullOrWhiteSpace(printerName) || !CupsPrintParser.IsValidPrinterName(printerName))
        {
            return (false, string.Empty);
        }

        var (_, stdout, stderr) = RunCupsCommand("lpstat", ["-p", printerName.Trim()]);
        return CupsPrintParser.ParsePrinterState($"{stdout}\n{stderr}");
    }

    public static (int ExitCode, string Stdout, string Stderr) RunCupsCommand(string fileName, IReadOnlyList<string> args)
    {
        try
        {
            string? resolvedPath = ResolveCupsExecutable(fileName);
            if (resolvedPath is null)
            {
                // Fallback to fileName for testing environments where PATH has mock binaries
                resolvedPath = fileName;
            }

            var psi = new ProcessStartInfo
            {
                FileName = resolvedPath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.Environment["LC_ALL"] = "C";
            psi.Environment["LANG"] = "C";
            foreach (string arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            using Process? proc = Process.Start(psi);
            if (proc is null)
            {
                return (-1, string.Empty, $"Failed to start {fileName}");
            }

            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            if (!proc.WaitForExit(CommandTimeoutMs))
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
                return (-1, stdout, $"Timed out waiting for {fileName}");
            }

            return (proc.ExitCode, stdout, stderr);
        }
        catch (Exception ex) // skipcq: CS-R1008
        {
            return (-1, string.Empty, ex.Message);
        }
    }
}
#endif
