using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Clickra.Shared;

namespace Clickra.Core.Application;

/// <summary>Core facade for shared conversion metadata and launch-argument helpers.
/// Command definitions are authoritative in
/// <see cref="ConvertCommandMetadata"/>.</summary>
public static class ConvertCommandRegistry
{
        /// <summary>Returns the product-wide default command for a homogeneous file selection.
        /// Explicit UI selections should take precedence when they remain compatible.</summary>
        public static string? GetDefaultCommandForFiles(IReadOnlyCollection<string> files) =>
            ConvertCommandMetadata.GetDefaultCommandForFiles(files);

        /// <summary>Every file type any convert command accepts, used for unfiltered pickers.</summary>
        public static string[] AllSupportedExtensions => ConvertCommandMetadata.AllSupportedExtensions;

        /// <summary>File extensions a command accepts; empty when the command is unknown.
        /// For format-conversion commands this already excludes the source extensions that
        /// would make the conversion a no-op (e.g. img-to-png does not accept .png).</summary>
        public static string[] GetAllowedExtensions(string? command) => ConvertCommandMetadata.GetAllowedExtensions(command);

        /// <summary>Whether the command key maps to a known conversion.</summary>
        public static bool IsKnownCommand(string command) => ConvertCommandMetadata.IsKnownCommand(command);

        /// <summary>Minimum number of files the command requires.</summary>
        public static int GetMinFiles(string command) => ConvertCommandMetadata.GetMinFiles(command);

        /// <summary>Localization key for the command display name.</summary>
        public static string GetLabelKey(string command) => ConvertCommandMetadata.GetLabelKey(command);

        /// <summary>Whether right-click execution must open the full window so the user can choose options first.</summary>
        public static bool RequiresOptionsBeforeContextMenu(string? command) =>
            ConvertCommandMetadata.RequiresOptionsBeforeContextMenu(command);

        /// <summary>Base execution tool category for a command and optional file path or extension.</summary>
        public static ConversionToolKind GetToolKindForCommand(string command, string? filePathOrExtension = null) =>
            ConvertCommandMetadata.GetToolKindForCommand(command, filePathOrExtension);

        /// <summary>
        /// Resolves the set of execution tools required by a job's command and files, accounting for
        /// OfficeEngineReadiness fallback to LibreOffice when Microsoft Office is unavailable.
        /// </summary>
        public static IReadOnlySet<ConversionToolKind> ResolveEffectiveToolKinds(
            string command,
            IReadOnlyList<string> files,
            string officeEngine,
            bool libreOfficeRemovalPending,
            string libreOfficePath)
        {
            var tools = new HashSet<ConversionToolKind>();
            if (files.Count == 0)
            {
                tools.Add(ResolveEffectiveToolKind(command, null, officeEngine, libreOfficeRemovalPending, libreOfficePath));
                return tools;
            }

            foreach (string file in files)
            {
                tools.Add(ResolveEffectiveToolKind(command, file, officeEngine, libreOfficeRemovalPending, libreOfficePath));
            }
            return tools;
        }

        private static ConversionToolKind ResolveEffectiveToolKind(
            string command,
            string? filePathOrExtension,
            string officeEngine,
            bool libreOfficeRemovalPending,
            string libreOfficePath)
        {
            ConversionToolKind baseTool = ConvertCommandMetadata.GetToolKindForCommand(command, filePathOrExtension);
            if (baseTool is not (ConversionToolKind.Word or ConversionToolKind.Excel or ConversionToolKind.PowerPoint))
                return baseTool;

            string appType = baseTool.ToString();
            bool msReady = Clickra.Core.Modules.Doc.Shared.Infrastructure.OfficeEngineDetector.IsMicrosoftOfficeReady(appType);
            bool loReady = Clickra.Core.Modules.Doc.Shared.Infrastructure.OfficeEngineDetector.IsLibreOfficeReady(
                libreOfficeRemovalPending, libreOfficePath);
            string preferred = Clickra.Core.Modules.Doc.Shared.Infrastructure.OfficeEngineDetector.GetPreferredReadyEngine(
                officeEngine, msReady, loReady);
            return preferred.Equals(Clickra.Core.Storage.ClickraSettings.OfficeEngineLibreOffice, StringComparison.OrdinalIgnoreCase)
                ? ConversionToolKind.LibreOffice
                : baseTool;
        }

        /// <summary>Splits a command line string into arguments, honoring double quotes.</summary>
        public static List<string> SplitCommandLine(string value)
        {
            var args = new List<string>();
            var current = new System.Text.StringBuilder();
            bool inQuote = false;

            foreach (char ch in value)
            {
                if (ch == '"')
                {
                    inQuote = !inQuote;
                    continue;
                }

                if (char.IsWhiteSpace(ch) && !inQuote)
                {
                    if (current.Length > 0)
                    {
                        args.Add(current.ToString());
                        current.Clear();
                    }
                    continue;
                }

                current.Append(ch);
            }

            if (current.Length > 0) args.Add(current.ToString());
            return args;
        }

        /// <summary>
        /// Replaces each folder with the files directly inside it that the command converts, in the order a file
        /// manager shows them. See <see cref="FolderContents"/> for the files that are left out.
        /// </summary>
        public static IEnumerable<string> ExpandDirectoryArguments(string command, IEnumerable<string> inputs)
        {
            string[] allowed = GetAllowedExtensions(command);
            foreach (var input in inputs)
            {
                if (Directory.Exists(input))
                {
                    foreach (var file in ListFolder(input).Where(file => allowed.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)))
                        yield return file;
                }
                else
                {
                    yield return input;
                }
            }
        }

        /// <summary>The files Clickra takes from a folder; none when the folder cannot be read.</summary>
        public static IReadOnlyList<string> ListFolder(string folder)
        {
            try
            {
                return FolderContents.EnumerateFiles(folder).Order(NaturalPathComparer.Instance).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Diagnostics.ClickraLog.Warn("Folder", $"Could not list '{folder}'", ex);
                return [];
            }
        }
    }
