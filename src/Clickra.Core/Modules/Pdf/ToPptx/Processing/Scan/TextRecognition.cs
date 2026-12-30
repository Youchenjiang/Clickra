using System.Net.Sockets;
using Clickra.Core.Diagnostics;
using Clickra.Core.Modules.Pdf.ToPptx.Infrastructure;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Raster;
using Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan.Recognition;

namespace Clickra.Core.Modules.Pdf.ToPptx.Processing.Scan;

/// <summary>Why this computer cannot recognize text at the moment.</summary>
public enum RecognitionProblem
{
    /// <summary>The models could not be downloaded; trying again later can help.</summary>
    Download,

    /// <summary>The recognition engine does not run here.</summary>
    Engine,
}

/// <summary>Text recognition cannot run on this computer at the moment.</summary>
public sealed class RecognitionUnavailableException(RecognitionProblem problem, Exception inner)
    : Exception($"Text recognition is unavailable: {problem}.", inner)
{
    public RecognitionProblem Problem { get; } = problem;
}

/// <summary>Finds and reads the text lines of a picture.</summary>
internal interface ITextReader : IDisposable
{
    IReadOnlyList<RecognizedLine> Read(ColorImage page, CancellationToken cancellationToken);
}

/// <summary>Opens text recognition; <paramref name="onDownloadPercent"/> hears about a download on first use.</summary>
internal delegate ITextReader TextReaderOpener(Action<int> onDownloadPercent, CancellationToken cancellationToken);

/// <summary>The loaded models. Loading takes a moment, so one instance serves all pages of a document.</summary>
internal sealed class TextRecognition : ITextReader
{
    private readonly OnnxModel _detection;
    private readonly OnnxModel _recognition;
    private readonly TextDetector _detector;
    private readonly TextRecognizer _recognizer;

    private TextRecognition(RecognitionModels models)
    {
        _detection = new OnnxModel(models.Detection);
        try
        {
            _recognition = new OnnxModel(models.Recognition);
        }
        catch
        {
            _detection.Dispose();
            throw;
        }
        _detector = new TextDetector(_detection);
        _recognizer = new TextRecognizer(_recognition);
    }

    public IReadOnlyList<RecognizedLine> Read(ColorImage page, CancellationToken cancellationToken) =>
        _recognizer.Read(page, _detector.Find(page), cancellationToken);

    /// <summary>Throws <see cref="RecognitionUnavailableException"/> when the engine or the models are missing.</summary>
    public static ITextReader Open(Action<int> onDownloadPercent, CancellationToken cancellationToken) =>
        Open(RecognitionModelStore.Default, onDownloadPercent, cancellationToken);

    public static ITextReader Open(RecognitionModelStore store, Action<int> onDownloadPercent, CancellationToken cancellationToken)
    {
        // The engine comes first: without it a download would be wasted.
        Try(RecognitionProblem.Engine, () =>
        {
            OnnxRuntimeApi.Load();
            return true;
        });
        RecognitionModels models = Try(
            RecognitionProblem.Download, () => store.LoadAsync(onDownloadPercent, cancellationToken).GetAwaiter().GetResult());
        return Try(RecognitionProblem.Engine, () => new TextRecognition(models));
    }

    public void Dispose()
    {
        _detection.Dispose();
        _recognition.Dispose();
    }

    private static T Try<T>(RecognitionProblem problem, Func<T> step)
    {
        try
        {
            return step();
        }
        catch (Exception ex) when (IsExpected(ex)) // skipcq: CS-R1008
        {
            ClickraLog.Warn("TextRecognition", $"Unavailable: {problem}.", ex);
            throw new RecognitionUnavailableException(problem, ex);
        }
    }

    private static bool IsExpected(Exception ex) => ex is
        DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidOperationException or
        HttpRequestException or SocketException or IOException or InvalidDataException;
}
