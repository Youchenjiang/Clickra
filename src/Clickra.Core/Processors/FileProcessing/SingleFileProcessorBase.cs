using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Clickra.Core.Processors
{
    public abstract class SingleFileProcessorBase : IFileProcessor
    {
        public void Process(List<string> files, string? outputPath, Dictionary<string, object>? options = null, Action<int, int, string>? onProgress = null, CancellationToken cancellationToken = default)
        {
            if (files == null || files.Count == 0) return;
            int total = files.Count;
            Action<int>? onFileStarting = ProcessorExecutionOptions.ReadFileStartingCallback(options);
            IReadOnlyList<string>? outputPaths = ProcessorExecutionOptions.ReadOutputPaths(options);
            
            for (int i = 0; i < files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try { onFileStarting?.Invoke(i); }
                catch
                {
                    // Best-effort legacy task-index notification must not abort conversion.
                }
                
                var filePath = files[i];
                string fullPath = Path.GetFullPath(filePath);
                // A file that disappeared is a failure, not a silent skip: skipping used to report the
                // whole batch as succeeded with fewer outputs than inputs (2026-11-20).
                if (!File.Exists(fullPath))
                    throw new FileNotFoundException("Input file was not found.", fullPath);

                // If outputPath parameter is provided and this is the first (and only) file, use it.
                // Otherwise use a caller-planned output when available, then fall back to the source directory.
                string targetOutputPath;
                if (outputPaths is not null && i < outputPaths.Count)
                {
                    targetOutputPath = outputPaths[i];
                }
                else if (files.Count == 1 && !string.IsNullOrEmpty(outputPath))
                {
                    targetOutputPath = outputPath;
                }
                else
                {
                    targetOutputPath = Path.Combine(
                        Path.GetDirectoryName(fullPath) ?? ".",
                        Path.GetFileNameWithoutExtension(filePath) + GetOutputSuffix());
                }

                using var backupScope = FileBackupScope.Create(targetOutputPath);
                ProcessSingleFile(fullPath, targetOutputPath, i, total, options, onProgress, cancellationToken);
                backupScope.Commit();
            }
        }

        /// <summary>
        /// Path for an output whose name the processor decides while running (one file per page or part).
        /// Returns <paramref name="desiredPath"/>, or the first free numbered name such as "a (2).pdf" when
        /// the source or any other file already uses it. Inside a running job the name is also reserved, so
        /// another job cannot take it before the file is written.
        /// </summary>
        protected static string ResolveFreeOutputPath(string sourcePath, string desiredPath) =>
            Modules.Img.Shared.Application.OutputNameScope.Current?.ClaimPart(desiredPath) ??
            Modules.Img.Shared.Application.ImageOutputSafety.ResolveUniqueOutput(new[] { sourcePath }, desiredPath);

        protected abstract string GetOutputSuffix();

        protected abstract void ProcessSingleFile(string fullPath, string targetOutputPath, int fileIndex, int totalFiles, Dictionary<string, object>? options, Action<int, int, string>? onProgress, CancellationToken cancellationToken);
    }
}
