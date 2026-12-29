using Clickra.Core.Rendering;

if (!OperatingSystem.IsMacOS() || args.Length != 2)
    throw new InvalidOperationException("Run on macOS with a HEIC and TIFF fixture.");

foreach (string path in args)
{
    byte[] expected = MacImageIoInterop.DecodeFileToBgra32(path, out int width, out int height);
    using var cancellation = new CancellationTokenSource();
    using var started = new ManualResetEventSlim();
    Task collector = Task.Run(() =>
    {
        started.Set();
        while (!cancellation.IsCancellationRequested)
        {
#pragma warning disable S1215 // Forced compacting collections are the GC pressure this probe exists to test.
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
#pragma warning restore S1215
            Thread.Yield();
        }
    });
    try
    {
        started.Wait();
        for (int iteration = 0; iteration < 30; iteration++)
        {
            byte[] actual = MacImageIoInterop.DecodeFileToBgra32(path, out int actualWidth, out int actualHeight);
            if (actualWidth != width || actualHeight != height || !actual.AsSpan().SequenceEqual(expected))
                throw new InvalidDataException($"Decode changed under GC pressure: {path}, iteration {iteration}.");
        }
    }
    finally
    {
        await cancellation.CancelAsync();
        await collector;
    }
    Console.WriteLine($"PASS: {Path.GetFileName(path)} ({width}x{height}) under repeated compacting GC");
}
