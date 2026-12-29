using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Text;
using System.Threading;
using Clickra.Core;
using Clickra.Core.Modules.Doc.Shared.Application;
using Clickra.Core.Processors;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

public static class PowerShellHelper
{
    private const string OfficeInteropLogCategory = "OfficeInterop";
    internal static void ExportOfficeToPdf(
        OfficeConversionRequest request,
        OfficeConversionSettings settings,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken) =>
        OfficeConversionStrategyResolver.Default.ExecuteConversion(request, settings, onProgress, cancellationToken);

    /// <summary>
    /// Whether a failed Microsoft Office conversion may recover through LibreOffice.
    /// Cancellation is a terminal user decision and must never launch a second engine.
    /// </summary>
    internal static bool ShouldFallBackToLibreOffice(
        string engine,
        string appType,
        CancellationToken cancellationToken) =>
        OfficeConversionStrategyResolver.ShouldFallBackToLibreOffice(engine, appType, cancellationToken);

    /// <summary>
    /// Failures that may be recovered by switching from Microsoft Office automation to LibreOffice.
    /// Keep this allowlist explicit so cancellation and programming defects never trigger a second engine.
    /// </summary>
    public sealed class OfficeProcessTerminationException : Exception
    {
        public OfficeProcessTerminationException(string message) : base(message) { }
        public OfficeProcessTerminationException(string message, Exception innerException)
            : base(message, innerException) { }
    }

    internal static bool IsRecoverableMicrosoftOfficeFailure(Exception exception) =>
        OfficeConversionStrategyResolver.IsRecoverableMicrosoftOfficeFailure(exception);

    internal static string? GetMicrosoftOfficeProgId(string appType) =>
        OfficeEngineDetector.GetMicrosoftOfficeProgId(appType);

    internal static bool IsMicrosoftOfficeReady(string appType) =>
        OfficeEngineDetector.IsMicrosoftOfficeReady(appType);

    internal static void ExportMicrosoftOfficeToPdf(
        OfficeConversionRequest request,
        string language,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        string appType = request.AppType;
        string fullPath = request.FullPath;
        string outputPdfPath = request.OutputPdfPath;
        string psScript = "";
        if (appType == "Word")
        {
            psScript = $@"
$ErrorActionPreference = 'Stop'
try {{
Write-Host 'PROGRESS:20'
$beforePids = @(Get-Process -Name WINWORD -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$word = New-Object -ComObject Word.Application
$afterPids = @(Get-Process -Name WINWORD -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$newPids = @($afterPids | Where-Object {{ $beforePids -notcontains $_ }})
Write-Host 'OWNED:1'
if ($newPids.Count -eq 1) {{
    Write-Host ""PID:$($newPids[0])""
}}
try {{
    $word.Visible = $false
    $word.DisplayAlerts = 0
    Write-Host 'PROGRESS:50'
    $doc = $word.Documents.Open('{fullPath.Replace("'", "''")}', $false, $true)
    Write-Host 'PROGRESS:80'
    $doc.ExportAsFixedFormat('{outputPdfPath.Replace("'", "''")}', 17)
    $doc.Close($false)
    Write-Host 'PROGRESS:100'
}} finally {{
    $word.Quit()
    [System.Runtime.InteropServices.Marshal]::ReleaseComObject($word) | Out-Null
}}
}} catch {{
Write-Error (""{{0}} (0x{{1:X8}})"" -f $_.Exception.Message, $_.Exception.HResult)
exit 1
}}";
        }
        else if (appType == "PowerPoint")
        {
            psScript = BuildPowerPointConversionScript(fullPath, outputPdfPath);
        }
        else if (appType == "Excel")
        {
            psScript = $@"
$ErrorActionPreference = 'Stop'
try {{
Write-Host 'PROGRESS:20'
$beforePids = @(Get-Process -Name EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$excel = New-Object -ComObject Excel.Application
$afterPids = @(Get-Process -Name EXCEL -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$newPids = @($afterPids | Where-Object {{ $beforePids -notcontains $_ }})
Write-Host 'OWNED:1'
if ($newPids.Count -eq 1) {{
    Write-Host ""PID:$($newPids[0])""
}}
try {{
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    Write-Host 'PROGRESS:50'
    $wb = $excel.Workbooks.Open('{fullPath.Replace("'", "''")}', [Type]::Missing, $true)
    try {{
        Write-Host 'PROGRESS:80'
        # xlTypePDF = 0
        $wb.ExportAsFixedFormat(0, '{outputPdfPath.Replace("'", "''")}')
    }} finally {{
        $wb.Close($false)
        [System.Runtime.InteropServices.Marshal]::ReleaseComObject($wb) | Out-Null
    }}
    Write-Host 'PROGRESS:100'
}} finally {{
    $excel.Quit()
    [System.Runtime.InteropServices.Marshal]::ReleaseComObject($excel) | Out-Null
}}
}} catch {{
Write-Error (""{{0}} (0x{{1:X8}})"" -f $_.Exception.Message, $_.Exception.HResult)
exit 1
}}";
        }
        else
        {
            throw new NotSupportedException(Localization.Format("error_office_unsupported", language, ("app", appType)));
        }

        RunOfficeInteropScript(
            new OfficeInteropRequest(
                psScript,
                request.FileIndex,
                request.TotalFiles,
                fullPath,
                appType,
                language),
            onProgress,
            cancellationToken);

        if (!System.IO.File.Exists(outputPdfPath))
        {
            throw new InvalidOperationException(Localization.Format("error_office_output_missing", language, ("app", appType)));
        }
    }

    internal static string BuildPowerPointConversionScript(string fullPath, string outputPdfPath)
    {
        string escapedInput = fullPath.Replace("'", "''");
        string escapedOutput = outputPdfPath.Replace("'", "''");
        return $@"
$ErrorActionPreference = 'Stop'
$ppt = $null
$pres = $null
$tempCopy = $null
$owned = $false
try {{
Write-Host 'PROGRESS:20'
$beforePids = @(Get-Process -Name POWERPNT -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$hadPowerPoint = $beforePids.Count -gt 0
$ppt = New-Object -ComObject PowerPoint.Application
$afterPids = @(Get-Process -Name POWERPNT -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$newPids = @($afterPids | Where-Object {{ $beforePids -notcontains $_ }})
$owned = (-not $hadPowerPoint) -and ($ppt.Presentations.Count -eq 0) -and ([int]$ppt.Visible -eq 0)
if ($owned) {{
    Write-Host 'OWNED:1'
    if ($newPids.Count -eq 1) {{
        Write-Host ""PID:$($newPids[0])""
    }}
}} else {{
    Write-Host 'OWNED:0'
}}
try {{
    if ($owned) {{
        $ppt.DisplayAlerts = 1
    }}
    Write-Host 'PROGRESS:50'
    $inputToOpen = '{escapedInput}'
    if (-not $owned) {{
        $ext = [System.IO.Path]::GetExtension($inputToOpen)
        $tempCopy = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), ('clickra_ppt_' + [System.Guid]::NewGuid().ToString('N') + $ext))
        Write-Host ""TEMP_COPY:$tempCopy""
        [System.IO.File]::Copy($inputToOpen, $tempCopy, $true)
        $inputToOpen = $tempCopy
    }}
    $pres = $ppt.Presentations.Open($inputToOpen, $true, $false, $false)
    Write-Host 'PROGRESS:80'
    $pres.SaveAs('{escapedOutput}', 32)
    Write-Host 'PROGRESS:100'
}} finally {{
    if ($null -ne $pres) {{
        try {{ $pres.Close() }} catch {{ Write-Host ""CLOSE_WARN:$($_.Exception.Message)"" }}
        [System.Runtime.InteropServices.Marshal]::ReleaseComObject($pres) | Out-Null
        $pres = $null
    }}
    if ($null -ne $tempCopy -and [System.IO.File]::Exists($tempCopy)) {{
        try {{ [System.IO.File]::Delete($tempCopy) }} catch {{}}
    }}
    if ($owned) {{
        if (($ppt.Presentations.Count -eq 0) -and ([int]$ppt.Visible -eq 0)) {{
            $ppt.Quit()
        }} else {{
            $ppt.DisplayAlerts = 2
        }}
    }}
    if ($null -ne $ppt) {{
        [System.Runtime.InteropServices.Marshal]::ReleaseComObject($ppt) | Out-Null
    }}
}}
}} catch {{
Write-Error (""{{0}} (0x{{1:X8}})"" -f $_.Exception.Message, $_.Exception.HResult)
exit 1
}}";
    }

    internal static void RunOfficeInteropScript(
        OfficeInteropRequest request,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken)
    {
        string encodedScript = Convert.ToBase64String(Encoding.Unicode.GetBytes(request.Script));
        var startInfo = new System.Diagnostics.ProcessStartInfo
        {
            FileName = SystemPaths.PowerShell,
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -EncodedCommand {encodedScript}",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        DateTime scriptStartedUtc = DateTime.UtcNow;
        using var process = System.Diagnostics.Process.Start(startInfo)
            ?? throw new InvalidOperationException(Localization.Format("error_office_powershell_start", request.Language, ("app", request.AppName)));

        // skipcq: CS-W1100 — the registration is kept alive only to dispose it.
        using var registration = cancellationToken.Register(() =>
        {
            try { process.Kill(true); }
            catch
            {
                // Best-effort cancellation cleanup; the cancellation result must win.
            }
        });

        var ownership = new OfficeProcessOwnershipTracker();
        var error = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            ownership.ObserveLine(e.Data);
            ReportOfficeProgress(e.Data, request, onProgress);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                error.AppendLine(e.Data);
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        try
        {
            if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
            {
                try
                {
                    process.Kill(true);
                    if (!process.WaitForExit(TimeSpan.FromSeconds(10)))
                        throw new OfficeProcessTerminationException("Microsoft Office process did not exit after termination; refusing concurrent fallback.");
                }
                catch (InvalidOperationException) when (process.HasExited)
                {
                    // It exited between the timeout and the kill request.
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    throw new OfficeProcessTerminationException("Unable to terminate the timed-out Microsoft Office process; refusing concurrent fallback.", ex);
                }

                if (ownership.GetTimeoutTerminationPid() is int targetPid)
                {
                    TerminateOwnedOfficeProcess(targetPid, request.AppName, scriptStartedUtc);
                }
                else if (ownership.IsOwned == false)
                {
                    Diagnostics.ClickraLog.Warn(
                        OfficeInteropLogCategory,
                        "Timed out while using an existing PowerPoint instance; an invisible presentation may remain open.");
                }

                throw new TimeoutException(Localization.Format("error_office_timeout", request.Language, ("app", request.AppName)));
            }

            cancellationToken.ThrowIfCancellationRequested();

            ThrowIfOfficeInteropFailed(process.ExitCode, error.ToString(), request);
        }
        finally
        {
            CleanupTempCopy(ownership.TempCopyPath);
        }
    }

    private static void ReportOfficeProgress(
        string? output,
        OfficeInteropRequest request,
        Action<int, int, string>? onProgress)
    {
        if (string.IsNullOrEmpty(output) ||
            !output.StartsWith("PROGRESS:", StringComparison.Ordinal) ||
            !int.TryParse(output.AsSpan(9), out int subProgress))
            return;

        string fileName = Path.GetFileName(request.FilePath);
        string statusMessage = subProgress switch
        {
            20 => Localization.Format("status_office_starting", request.Language, ("app", request.AppName), ("current", request.FileIndex + 1), ("total", request.TotalFiles)),
            50 => Localization.Format("core_progress_reading_file", request.Language, ("name", fileName)),
            80 => Localization.T("status_office_exporting", request.Language),
            100 => Localization.Format("status_office_completed", request.Language, ("name", fileName)),
            _ => Localization.Format("status_office_converting", request.Language, ("app", request.AppName), ("name", fileName))
        };
        onProgress?.Invoke(
            (request.FileIndex * 100) + subProgress,
            request.TotalFiles * 100,
            statusMessage);
    }

    private static void ThrowIfOfficeInteropFailed(
        int exitCode,
        string errorText,
        OfficeInteropRequest request)
    {
        if (exitCode == 0)
            return;

        throw CreateOfficeInteropException(exitCode, errorText, request.AppName, request.Language);
    }

    internal static int? FindSingleSpawnedProcessId(
        IReadOnlyCollection<int> beforePids,
        IReadOnlyCollection<int> afterPids)
    {
        var beforeSet = new HashSet<int>(beforePids);
        int? spawnedPid = null;
        foreach (int pid in afterPids.Distinct())
        {
            if (beforeSet.Contains(pid))
                continue;

            if (spawnedPid.HasValue)
                return null;

            spawnedPid = pid;
        }

        return spawnedPid;
    }

    private static void TerminateOwnedOfficeProcess(int pid, string appName, DateTime scriptStartedUtc)
    {
        string? expectedProcessName = appName switch
        {
            "PowerPoint" => "POWERPNT",
            "Word" => "WINWORD",
            "Excel" => "EXCEL",
            _ => null
        };

        try
        {
            using var officeProcess = System.Diagnostics.Process.GetProcessById(pid);
            if (officeProcess.HasExited)
                return;

            if (expectedProcessName is not null &&
                !string.Equals(officeProcess.ProcessName, expectedProcessName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (officeProcess.StartTime.ToUniversalTime() < scriptStartedUtc.AddSeconds(-5))
                return;

            if (string.Equals(appName, "PowerPoint", StringComparison.OrdinalIgnoreCase))
            {
                officeProcess.Refresh();
                if (officeProcess.MainWindowHandle != IntPtr.Zero)
                {
                    Diagnostics.ClickraLog.Warn(
                        OfficeInteropLogCategory,
                        "Timed out while PowerPoint window became visible to the user; skipping forced termination.");
                    return;
                }
            }

            officeProcess.Kill();
            if (!officeProcess.WaitForExit(TimeSpan.FromSeconds(10)))
                throw new OfficeProcessTerminationException("Microsoft Office process did not exit after termination; refusing concurrent fallback.");
        }
        catch (ArgumentException)
        {
            // The Office process already exited before termination.
        }
        catch (InvalidOperationException)
        {
            // The Office process exited between lookup and termination.
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new OfficeProcessTerminationException("Unable to terminate the timed-out Microsoft Office process; refusing concurrent fallback.", ex);
        }
    }

    private static void CleanupTempCopy(string? tempCopyPath)
    {
        if (string.IsNullOrEmpty(tempCopyPath))
            return;

        try
        {
            if (System.IO.File.Exists(tempCopyPath))
                System.IO.File.Delete(tempCopyPath);
        }
        catch (Exception ex)
        {
            Diagnostics.ClickraLog.Warn(OfficeInteropLogCategory, "Failed to delete temporary PowerPoint conversion copy.", ex);
        }
    }

    internal sealed class OfficeProcessOwnershipTracker
    {
        private bool? _owned;
        private int? _processId;

        public bool? IsOwned => _owned;
        public string? TempCopyPath { get; private set; }

        public void ObserveLine(string? line)
        {
            if (string.IsNullOrEmpty(line))
                return;

            if (string.Equals(line, "OWNED:1", StringComparison.Ordinal))
            {
                _owned = true;
            }
            else if (string.Equals(line, "OWNED:0", StringComparison.Ordinal))
            {
                _owned = false;
                _processId = null;
            }
            else if (line.StartsWith("PID:", StringComparison.Ordinal))
            {
                _processId = int.TryParse(line.AsSpan(4), out int pid) && pid > 0
                    ? pid
                    : null;
            }
            else if (line.StartsWith("TEMP_COPY:", StringComparison.Ordinal))
            {
                TempCopyPath = line.Substring(10);
            }
            else if (line.StartsWith("CLOSE_WARN:", StringComparison.Ordinal))
            {
                Diagnostics.ClickraLog.Warn(OfficeInteropLogCategory, line.Substring(11));
            }
        }

        public int? GetTimeoutTerminationPid() =>
            _owned == true ? _processId : null;
    }

    internal static InvalidOperationException CreateOfficeInteropException(
        int exitCode,
        string errorText,
        string appName,
        string language)
    {
        if (string.IsNullOrWhiteSpace(errorText))
            return new InvalidOperationException(
                Localization.Format("error_office_exit_code", language, ("app", appName)),
                new InvalidOperationException($"{appName} exit code {exitCode}"));

        string trimmed = errorText.Trim();
        var inner = new InvalidOperationException(trimmed);

        if (trimmed.Contains("0x80040154", StringComparison.OrdinalIgnoreCase))
            return new InvalidOperationException(
                Localization.Format("error_office_not_installed", language, ("app", appName)),
                inner);

        if (IsOfficeFileUnreadableError(trimmed))
            return new InvalidOperationException(
                Localization.Format("error_office_file_unreadable", language, ("app", appName)),
                inner);

        return new InvalidOperationException(
            Localization.Format("error_office_failed", language, ("app", appName), ("reason", trimmed)),
            inner);
    }

    private static bool IsOfficeFileUnreadableError(string errorText) =>
        errorText.Contains("0x80070570", StringComparison.OrdinalIgnoreCase) ||
        errorText.Contains("BadImageFormatException", StringComparison.OrdinalIgnoreCase) ||
        errorText.Contains("corrupted and unreadable", StringComparison.OrdinalIgnoreCase) ||
        errorText.Contains("0x800A1401", StringComparison.OrdinalIgnoreCase) ||
        errorText.Contains("0x800A140E", StringComparison.OrdinalIgnoreCase) ||
        errorText.Contains("0x80CB4000", StringComparison.OrdinalIgnoreCase) ||
        errorText.Contains("0x80030050", StringComparison.OrdinalIgnoreCase) ||
        errorText.Contains("trying to open the file", StringComparison.OrdinalIgnoreCase) ||
        (errorText.Contains("0x800A03EC", StringComparison.OrdinalIgnoreCase) &&
         errorText.Contains("Workbooks.Open", StringComparison.OrdinalIgnoreCase)) ||
        errorText.Contains("Unable to get the Open property of the Workbooks class", StringComparison.OrdinalIgnoreCase);
}
