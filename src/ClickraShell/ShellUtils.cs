using System;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using Clickra.Shared;

namespace ClickraShell;

    internal static class ShellUtils
    {
        public static string GetModuleDir()
        {
            // Any address inside this DLL identifies it; the first entry of a method table is one.
            IntPtr addressInModule = Marshal.ReadIntPtr(ComVTables.Selection);
            if (!Kernel32.TryFindModule(addressInModule, out IntPtr module)) return string.Empty;

            return Path.GetDirectoryName(Kernel32.GetModulePath(module)) ?? string.Empty;
        }

        public static string GetString(string key)
        {
            try
            {
                string dir = GetModuleDir();
                string subFolder = ContextMenuVisibility.Read(GetPackageFamilyName())
                    .TextFolder(CultureInfo.CurrentUICulture.Name);

                string resPath = Path.Combine(dir, "Strings", subFolder, "Resources.resw");
                if (!File.Exists(resPath))
                {
                    resPath = Path.Combine(dir, "Strings", "zh-tw", "Resources.resw");
                }

                if (!File.Exists(resPath)) return key;

                return MenuTextFile.Find(File.ReadAllText(resPath), key) ?? key;
            }
            catch { return key; }
        }

        private static string? _packageFamilyName;
        private static bool _packageFamilyNameRead;

        /// <summary>Package family name when running from the MSIX package, otherwise null.</summary>
        public static string? GetPackageFamilyName()
        {
            if (_packageFamilyNameRead) return _packageFamilyName;
            try
            {
                string packageName = Path.GetFileName(GetModuleDir());
                int separator = packageName.IndexOf('_');
                int publisherSeparator = packageName.LastIndexOf("__", StringComparison.Ordinal);
                _packageFamilyName = separator <= 0 || publisherSeparator <= separator + 1
                    ? null
                    : packageName[..separator] + "_" + packageName[(publisherSeparator + 2)..];
            }
            catch
            {
                _packageFamilyName = null;
            }
            _packageFamilyNameRead = true;
            return _packageFamilyName;
        }
    }
