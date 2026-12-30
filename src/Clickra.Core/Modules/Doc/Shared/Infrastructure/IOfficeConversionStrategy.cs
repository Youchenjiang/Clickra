using System;
using System.Threading;
using Clickra.Core.Modules.Doc.Shared.Application;

namespace Clickra.Core.Modules.Doc.Shared.Infrastructure;

/// <summary>
/// Defines an execution strategy for converting Office documents to PDF or, for Word, to the current Word format.
/// </summary>
internal interface IOfficeConversionStrategy
{
    string EngineName { get; }
    bool CanConvert(string appType);
    bool IsReady(string appType, OfficeConversionSettings settings);
    void Convert(
        OfficeConversionRequest request,
        OfficeConversionSettings settings,
        Action<int, int, string>? onProgress,
        CancellationToken cancellationToken);
}
