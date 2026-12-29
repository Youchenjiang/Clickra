using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Clickra.Core.Modules.Img.Shared.Infrastructure;

/// <summary>
/// Reserves an output path for one running job, in this process and in every other Clickra process of the
/// same user (each right-click window is its own process). The reservation is an open lock file in Clickra's
/// data folder, so nothing appears in the user's folder and the system releases it if Clickra crashes.
/// </summary>
internal static class OutputNameLock
{
    private static readonly ConcurrentDictionary<string, byte> Held = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string LockDirectory = Path.Combine(StorageRuntime.DataDirectory, "temp", "outputs");

    /// <summary>Returns the reservation, or <see langword="null"/> when another job holds this path.</summary>
    public static IDisposable? TryAcquire(string outputPath)
    {
        string path = Path.GetFullPath(outputPath);
        if (!Held.TryAdd(path, 0)) return null;

        string lockPath = LockPathFor(path);
        try
        {
            FileStream stream = StorageRuntime.RunWithMutex(() => OpenLockFile(lockPath));
            return new Reservation(path, stream);
        }
        catch (IOException) when (System.IO.File.Exists(lockPath))
        {
            Held.TryRemove(path, out _);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TimeoutException)
        {
            // Without a usable data folder other processes cannot be asked; jobs in this one stay apart.
            ClickraLog.Warn("OutputNames", "Output name lock is unavailable; reserving in this process only", ex);
            return new Reservation(path, null);
        }
    }

    internal static string LockPathFor(string fullPath) =>
        Path.Combine(
            LockDirectory,
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath.ToUpperInvariant()))) + ".lock");

    private static FileStream OpenLockFile(string lockPath)
    {
        Directory.CreateDirectory(LockDirectory);
        return new FileStream(
            lockPath,
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None,
            bufferSize: 1,
            FileOptions.DeleteOnClose);
    }

    private sealed class Reservation(string path, FileStream? stream) : IDisposable
    {
        private FileStream? _stream = stream;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _stream, null) is { } current) CloseLockFile(current);
            Held.TryRemove(path, out _);
        }

        private static void CloseLockFile(FileStream lockFile)
        {
            try
            {
                // Closing also deletes the file; under the mutex nobody can open it halfway through.
                StorageRuntime.RunWithMutex(lockFile.Dispose);
            }
            catch (TimeoutException)
            {
                lockFile.Dispose();
            }
            catch (IOException)
            {
                lockFile.Dispose();
            }
        }
    }
}
