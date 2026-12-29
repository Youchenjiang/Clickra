using System;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>Turns a failed Office call into the message shown to the user. The original error stays inside.</summary>
internal static class OfficeInteropFailure
{
    private const int ClassNotRegistered = unchecked((int)0x80040154);
    private const int UnknownProgramName = unchecked((int)0x800401F3);
    private const int FileCorrupt = unchecked((int)0x80070570);
    private const int WordCannotReadFile = unchecked((int)0x800A1401);
    private const int WordFileCorrupt = unchecked((int)0x800A140E);
    private const int OfficeFileCorrupt = unchecked((int)0x80CB4000);
    private const int StorageFileExists = unchecked((int)0x80030050);
    private const int ExcelGeneralError = unchecked((int)0x800A03EC);

    public static InvalidOperationException Create(Exception failure, string appType, string language)
    {
        if (failure.HResult is ClassNotRegistered or UnknownProgramName)
            return Create("error_office_not_installed", failure, appType, language);
        if (IsFileUnreadable(failure))
            return Create("error_office_file_unreadable", failure, appType, language);
        if (failure is ComCallException { HasDescription: false })
            return Create("error_office_exit_code", failure, appType, language);

        return new InvalidOperationException(
            Localization.Format("error_office_failed", language, ("app", appType), ("reason", failure.Message)),
            failure);
    }

    private static InvalidOperationException Create(string messageKey, Exception failure, string appType, string language) =>
        new(Localization.Format(messageKey, language, ("app", appType)), failure);

    private static bool IsFileUnreadable(Exception failure) =>
        failure.HResult is FileCorrupt or WordCannotReadFile or WordFileCorrupt or OfficeFileCorrupt or StorageFileExists ||
        failure.Message.Contains("trying to open the file", StringComparison.OrdinalIgnoreCase) ||
        failure.Message.Contains("Unable to get the Open property of the Workbooks class", StringComparison.OrdinalIgnoreCase) ||
        // Excel uses this code for nearly everything, so go by it only when it gives no reason of its own.
        failure is ComCallException { HResult: ExcelGeneralError, HasDescription: false, Member: "Workbooks.Open" };
}
