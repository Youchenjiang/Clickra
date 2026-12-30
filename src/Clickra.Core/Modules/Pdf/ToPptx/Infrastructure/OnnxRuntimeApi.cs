using System.Runtime.InteropServices;
using System.Text;

namespace Clickra.Core.Modules.Pdf.ToPptx.Infrastructure;

/// <summary>Takes what is needed out of the numbers a model returns; they are gone afterwards.</summary>
internal delegate T ModelOutputReader<out T>(ReadOnlySpan<float> values, long[] shape);

/// <summary>
/// The few calls of the ONNX Runtime C interface that text recognition needs. The interface is a table of functions
/// whose order never changes between versions, so they are called by their place in the table.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "The library has a C interface only, which needs pointers and unmanaged function pointers.")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "The library has a C interface only, which needs pointers and unmanaged function pointers.")]
internal static unsafe partial class OnnxRuntimeApi
{
    /// <summary>The oldest version of the table that holds every function used here.</summary>
    private const uint ApiVersion = 16;

    private const int FloatType = 1;
    private const int DeviceAllocator = 0;
    private const int DefaultMemory = 0;
    private const int WarningLevel = 2;

    /// <summary>Places in the function table.</summary>
    private enum Entry
    {
        GetErrorMessage = 2,
        CreateEnv = 3,
        CreateSessionFromArray = 8,
        Run = 9,
        CreateSessionOptions = 10,
        DisableCpuMemArena = 19,
        SetIntraOpNumThreads = 24,
        SessionGetInputName = 36,
        SessionGetOutputName = 37,
        CreateTensorWithDataAsOrtValue = 49,
        GetTensorMutableData = 51,
        GetDimensionsCount = 61,
        GetDimensions = 62,
        GetTensorTypeAndShape = 65,
        CreateCpuMemoryInfo = 69,
        AllocatorFree = 76,
        GetAllocatorWithDefaultOptions = 78,
        ReleaseStatus = 93,
        ReleaseMemoryInfo = 94,
        ReleaseSession = 95,
        ReleaseValue = 96,
        ReleaseTensorTypeAndShapeInfo = 99,
        ReleaseSessionOptions = 100,
        SessionGetModelMetadata = 111,
        ModelMetadataLookupCustomMetadataMap = 116,
        ReleaseModelMetadata = 118,
    }

    private static readonly Lazy<nint> Table = new(LoadTable);
    private static readonly Lazy<nint> Environment = new(CreateEnvironment);

    [LibraryImport("onnxruntime", EntryPoint = "OrtGetApiBase")]
    private static partial nint* GetApiBase();

    private static nint Function(Entry entry) => ((nint*)Table.Value)[(int)entry];

    private static nint LoadTable()
    {
        var getApi = (delegate* unmanaged<uint, nint>)GetApiBase()[0];
        nint table = getApi(ApiVersion);
        return table != 0 ? table : throw new DllNotFoundException("This onnxruntime library is too old.");
    }

    private static nint CreateEnvironment()
    {
        nint environment = 0;
        fixed (byte* name = "Clickra\0"u8)
            Check(((delegate* unmanaged<int, byte*, nint*, nint>)Function(Entry.CreateEnv))(WarningLevel, name, &environment));
        return environment;
    }

    /// <summary>Loads the library; throws when this computer cannot run it.</summary>
    public static void Load() => _ = Environment.Value;

    public static nint OpenSession(byte[] model, int threads)
    {
        nint options = 0, session = 0;
        Check(((delegate* unmanaged<nint*, nint>)Function(Entry.CreateSessionOptions))(&options));
        try
        {
            Check(((delegate* unmanaged<nint, int, nint>)Function(Entry.SetIntraOpNumThreads))(options, threads));
            Check(((delegate* unmanaged<nint, nint>)Function(Entry.DisableCpuMemArena))(options));
            fixed (byte* data = model)
            {
                Check(((delegate* unmanaged<nint, byte*, nuint, nint, nint*, nint>)Function(Entry.CreateSessionFromArray))(
                    Environment.Value, data, (nuint)model.Length, options, &session));
            }
            return session;
        }
        finally
        {
            Release(Entry.ReleaseSessionOptions, options);
        }
    }

    public static void CloseSession(nint session) => Release(Entry.ReleaseSession, session);

    public static string ReadInputName(nint session) => ReadName(Entry.SessionGetInputName, session);

    public static string ReadOutputName(nint session) => ReadName(Entry.SessionGetOutputName, session);

    /// <summary>Reads a text stored inside the model file, or null when there is none under this key.</summary>
    public static string? ReadMetadata(nint session, string key)
    {
        nint metadata = 0;
        Check(((delegate* unmanaged<nint, nint*, nint>)Function(Entry.SessionGetModelMetadata))(session, &metadata));
        try
        {
            nint value = 0;
            fixed (byte* name = Encoding.UTF8.GetBytes(key + '\0'))
            {
                Check(((delegate* unmanaged<nint, nint, byte*, nint*, nint>)Function(Entry.ModelMetadataLookupCustomMetadataMap))(
                    metadata, Allocator(), name, &value));
            }
            return value == 0 ? null : TakeText((byte*)value);
        }
        finally
        {
            Release(Entry.ReleaseModelMetadata, metadata);
        }
    }

    /// <summary>
    /// Runs a model with one input and one output of decimal numbers. The output can be very large, so it is read in
    /// place and freed afterwards.
    /// </summary>
    public static T Run<T>(
        nint session, string inputName, string outputName, float[] input, long[] shape, ModelOutputReader<T> read)
    {
        nint memory = 0, inputValue = 0, outputValue = 0;
        Check(((delegate* unmanaged<int, int, nint*, nint>)Function(Entry.CreateCpuMemoryInfo))(DeviceAllocator, DefaultMemory, &memory));
        try
        {
            fixed (float* data = input)
            fixed (long* dimensions = shape)
            fixed (byte* inputText = Encoding.UTF8.GetBytes(inputName + '\0'), outputText = Encoding.UTF8.GetBytes(outputName + '\0'))
            {
                Check(((delegate* unmanaged<nint, void*, nuint, long*, nuint, int, nint*, nint>)Function(Entry.CreateTensorWithDataAsOrtValue))(
                    memory, data, (nuint)input.Length * sizeof(float), dimensions, (nuint)shape.Length, FloatType, &inputValue));
                byte* inputs = inputText, outputs = outputText;
                Check(((delegate* unmanaged<nint, nint, byte**, nint*, nuint, byte**, nuint, nint*, nint>)Function(Entry.Run))(
                    session, 0, &inputs, &inputValue, 1, &outputs, 1, &outputValue));
            }
            return ReadValues(outputValue, read);
        }
        finally
        {
            Release(Entry.ReleaseValue, outputValue);
            Release(Entry.ReleaseValue, inputValue);
            Release(Entry.ReleaseMemoryInfo, memory);
        }
    }

    private static T ReadValues<T>(nint value, ModelOutputReader<T> read)
    {
        long[] shape = ReadShape(value);
        nint data = 0;
        Check(((delegate* unmanaged<nint, nint*, nint>)Function(Entry.GetTensorMutableData))(value, &data));
        int length = checked((int)shape.Aggregate(1L, (total, side) => total * side));
        return read(new ReadOnlySpan<float>((float*)data, length), shape);
    }

    private static long[] ReadShape(nint value)
    {
        nint info = 0;
        Check(((delegate* unmanaged<nint, nint*, nint>)Function(Entry.GetTensorTypeAndShape))(value, &info));
        try
        {
            nuint count = 0;
            Check(((delegate* unmanaged<nint, nuint*, nint>)Function(Entry.GetDimensionsCount))(info, &count));
            var shape = new long[(int)count];
            fixed (long* dimensions = shape)
                Check(((delegate* unmanaged<nint, long*, nuint, nint>)Function(Entry.GetDimensions))(info, dimensions, count));
            return shape;
        }
        finally
        {
            Release(Entry.ReleaseTensorTypeAndShapeInfo, info);
        }
    }

    private static string ReadName(Entry entry, nint session)
    {
        nint name = 0;
        Check(((delegate* unmanaged<nint, nuint, nint, nint*, nint>)Function(entry))(session, 0, Allocator(), &name));
        return TakeText((byte*)name);
    }

    private static nint Allocator()
    {
        nint allocator = 0;
        Check(((delegate* unmanaged<nint*, nint>)Function(Entry.GetAllocatorWithDefaultOptions))(&allocator));
        return allocator;
    }

    private static string TakeText(byte* text)
    {
        string copy = Marshal.PtrToStringUTF8((nint)text) ?? "";
        Check(((delegate* unmanaged<nint, void*, nint>)Function(Entry.AllocatorFree))(Allocator(), text));
        return copy;
    }

    private static void Release(Entry entry, nint handle)
    {
        if (handle != 0)
            ((delegate* unmanaged<nint, void>)Function(entry))(handle);
    }

    /// <summary>Every call returns nothing on success and an error object otherwise.</summary>
    private static void Check(nint status)
    {
        if (status == 0)
            return;
        string message = Marshal.PtrToStringUTF8(((delegate* unmanaged<nint, nint>)Function(Entry.GetErrorMessage))(status)) ?? "";
        Release(Entry.ReleaseStatus, status);
        throw new InvalidOperationException($"ONNX Runtime: {message}");
    }
}
