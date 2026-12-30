namespace Clickra.Core.Modules.Pdf.ToPptx.Infrastructure;

/// <summary>A neural network that takes one picture (or a batch of them) and returns one table of numbers.</summary>
internal sealed class OnnxModel : IDisposable
{
    private readonly string _inputName;
    private readonly string _outputName;
    private nint _session;

    public OnnxModel(byte[] model)
    {
        // Half of the processors, so the computer stays usable during long scans.
        _session = OnnxRuntimeApi.OpenSession(model, Math.Max(1, Environment.ProcessorCount / 2));
        _inputName = OnnxRuntimeApi.ReadInputName(_session);
        _outputName = OnnxRuntimeApi.ReadOutputName(_session);
    }

    public string? ReadMetadata(string key) => OnnxRuntimeApi.ReadMetadata(_session, key);

    public T Run<T>(float[] input, long[] shape, ModelOutputReader<T> read)
    {
        ObjectDisposedException.ThrowIf(_session == 0, this);
        return OnnxRuntimeApi.Run(_session, _inputName, _outputName, input, shape, read);
    }

    public void Dispose()
    {
        if (_session == 0)
            return;
        OnnxRuntimeApi.CloseSession(_session);
        _session = 0;
    }
}
