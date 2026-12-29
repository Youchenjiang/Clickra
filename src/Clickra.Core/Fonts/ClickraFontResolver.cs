using System;
using System.IO;
using System.Reflection;
using PdfSharp.Fonts;

namespace Clickra.Core.Fonts;

    /// <summary>Resolves Latin and CJK font faces for PDF generation.</summary>
    public class ClickraFontResolver : IFontResolver
    {
        private const string ArialFace = "arial";
        private const string JhengHeiFace = "msjh";
        private const string KaiUFace = "kaiu";
        private const string MalgunFace = "malgun";
        private const string MsGothicFace = "msgothic";
        private const string NotoSansTcFace = "notosanstc";
        private const string PMingLiUFace = "pmingliu";

        /// <summary>
        /// Family name for bold and italic Kai text in documents. The font has no such files, so PDFsharp thickens
        /// and slants the regular one; translated PDFs keep the plain face under its usual name.
        /// </summary>
        public const string KaiUEmphasisFamily = "KaiU Emphasis";

        /// <summary>Maps a template font family to a supported canonical font name.</summary>
        public static bool TryGetCanonicalTemplateFamily(string familyName, out string canonicalFamily)
        {
            canonicalFamily = familyName.Trim() switch
            {
                string value when value.Equals("Arial", StringComparison.OrdinalIgnoreCase) => "Arial",
                string value when value.Equals("Calibri", StringComparison.OrdinalIgnoreCase) => "Calibri",
                string value when value.Equals("Cambria", StringComparison.OrdinalIgnoreCase) => "Cambria",
                string value when value.Equals("Constantia", StringComparison.OrdinalIgnoreCase) => "Constantia",
                string value when value.Equals("Consolas", StringComparison.OrdinalIgnoreCase) => "Consolas",
                string value when value.Equals("Courier New", StringComparison.OrdinalIgnoreCase) => "Courier New",
                string value when value.Equals("KaiU", StringComparison.OrdinalIgnoreCase) => "KaiU",
                string value when value.Equals("Malgun Gothic", StringComparison.OrdinalIgnoreCase) => "Malgun Gothic",
                string value when value.Equals("Microsoft JhengHei", StringComparison.OrdinalIgnoreCase) => "Microsoft JhengHei",
                string value when value.Equals("MS Gothic", StringComparison.OrdinalIgnoreCase) => "MS Gothic",
                string value when value.Equals("Noto Sans TC", StringComparison.OrdinalIgnoreCase) => "Noto Sans TC",
                string value when value.Equals("PMingLiU", StringComparison.OrdinalIgnoreCase) => "PMingLiU",
                string value when value.Equals("Segoe UI", StringComparison.OrdinalIgnoreCase) => "Segoe UI",
                string value when value.Equals("Segoe UI Symbol", StringComparison.OrdinalIgnoreCase) => "Segoe UI Symbol",
                string value when value.Equals("Times New Roman", StringComparison.OrdinalIgnoreCase) => "Times New Roman",
                _ => string.Empty
            };
            return canonicalFamily.Length > 0;
        }

        /// <summary>Where the bold and italic form of a font face comes from.</summary>
        private enum Emphasis
        {
            /// <summary>The face has its own bold and italic files.</summary>
            OwnFiles,

            /// <summary>The face has a bold file; PDFsharp slants it for italic.</summary>
            BoldFileOnly,

            /// <summary>PDFsharp thickens and slants the regular file.</summary>
            Simulated,

            /// <summary>Always the regular file, whatever was asked for.</summary>
            None
        }

        private sealed record FamilyRule(string Face, Emphasis Emphasis, params string[] NameParts);

        /// <summary>Font names to look for, in order: the first rule with a matching part wins.</summary>
        private static readonly FamilyRule[] FamilyRules =
        [
            new(KaiUFace, Emphasis.Simulated, "kaiu emphasis"),
            // CJK translation output must use the real regular KaiU face.
            // Bold is simulated by the renderer so no unsupported CJK
            // bold face (or tofu-producing fallback) is embedded.
            new(KaiUFace, Emphasis.None, "dfkai", "kaiu", "標楷", "标楷"),
            new(JhengHeiFace, Emphasis.BoldFileOnly, "jhenghei", "正黑"),
            new(KaiUFace, Emphasis.None, "yahei", "雅黑"),
            new(NotoSansTcFace, Emphasis.None, "noto sans tc"),
            new(PMingLiUFace, Emphasis.Simulated, PMingLiUFace, "新細明"),
            new(MalgunFace, Emphasis.OwnFiles, MalgunFace),
            new(MsGothicFace, Emphasis.OwnFiles, "ms gothic", MsGothicFace),
            new("cambria", Emphasis.OwnFiles, "cambria"),
            new("calibri", Emphasis.OwnFiles, "calibri"),
            new("constantia", Emphasis.OwnFiles, "constantia"),
            new("times", Emphasis.OwnFiles, "times"),
            new("seguisym", Emphasis.None, "symbol", "math", "cmsy", "msam", "msbm"),
            new("consolas", Emphasis.OwnFiles, "consolas"),
            new("courier", Emphasis.OwnFiles, "courier", "mono", "nimbusmon", "monl", "cmtt"),
            new("segoeui", Emphasis.OwnFiles, "segoe")
        ];

        private static readonly FamilyRule DefaultRule = new(ArialFace, Emphasis.OwnFiles);

        /// <summary>Resolves the requested family and emphasis to an available PDF font face.</summary>
        public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
        {
            string name = (familyName ?? "").ToLowerInvariant();
            FamilyRule rule = Array.Find(FamilyRules, candidate => candidate.NameParts.Any(name.Contains)) ?? DefaultRule;
            return rule.Emphasis switch
            {
                Emphasis.None => new FontResolverInfo(rule.Face),
                Emphasis.Simulated => new FontResolverInfo(rule.Face, bold, italic),
                Emphasis.BoldFileOnly => new FontResolverInfo(bold ? rule.Face + "|b" : rule.Face, false, italic),
                _ => new FontResolverInfo(rule.Face + GetStyleSuffix(bold, italic))
            };
        }

        private static string GetStyleSuffix(bool bold, bool italic) => (bold, italic) switch
        {
            (true, true) => "|bi",
            (true, false) => "|b",
            (false, true) => "|i",
            _ => ""
        };

        /// <summary>Returns embeddable font data for the specified resolved face.</summary>
        public byte[]? GetFont(string faceName)
        {
            string[] parts = faceName.Split('|');
            string baseFace = parts[0];
            string style = parts.Length > 1 ? parts[1] : "";

            string fontPath = GetFontPath(baseFace, style);
            if (File.Exists(fontPath))
            {
                try
                {
                    byte[] bytes = File.ReadAllBytes(fontPath);
                    int ttcFaceIndex = baseFace == PMingLiUFace ? 1 : 0;
                    return Path.GetExtension(fontPath).Equals(".ttc", StringComparison.OrdinalIgnoreCase)
                        ? ExtractTtcFace(bytes, ttcFaceIndex)
                        : bytes;
                }
                catch
                {
                    // Fall through to the known-safe font fallbacks below.
                }
            }

            return ResolveFallbackFontBytes(baseFace, style);
        }

        private static byte[]? ResolveFallbackFontBytes(string baseFace, string style)
        {
            if (baseFace == NotoSansTcFace)
            {
                byte[]? malgun = TryReadFontFile(PlatformFontResolver.ResolveFontFilePath("malgun.ttf"));
                if (malgun is not null)
                    return malgun;
            }

            if (IsCjkFace(baseFace))
            {
                byte[]? kaiu = TryReadFontFile(PlatformFontResolver.ResolveFontFilePath("kaiu.ttf"));
                if (kaiu is not null)
                    return kaiu;

                byte[]? simsunb = TryReadFontFile(PlatformFontResolver.ResolveFontFilePath("simsunb.ttf"));
                if (simsunb is not null)
                    return simsunb;
            }

            if (!string.IsNullOrEmpty(style))
            {
                byte[]? regular = TryReadFontFile(GetFontPath(baseFace, ""));
                if (regular is not null)
                    return regular;
            }

            return TryReadFontFile(PlatformFontResolver.ResolveFallbackFontPath());
        }

        private static bool IsCjkFace(string baseFace) =>
            baseFace is NotoSansTcFace or KaiUFace or JhengHeiFace or MsGothicFace or "msyh" or MalgunFace;

        private static byte[]? TryReadFontFile(string? path)
        {
            if (path is null || !File.Exists(path))
                return null;

            try
            {
                return File.ReadAllBytes(path);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>The Windows file names of one font face.</summary>
        private sealed record FaceFiles(string Regular, string? Bold = null, string? Italic = null, string? BoldItalic = null)
        {
            public string ForStyle(string style) => style switch
            {
                "b" => Bold,
                "i" => Italic,
                "bi" => BoldItalic,
                _ => null
            } ?? Regular;
        }

        private static readonly Dictionary<string, FaceFiles> FilesByFace = new()
        {
            [ArialFace] = new("arial.ttf", "arialbd.ttf", "ariali.ttf", "arialbi.ttf"),
            [KaiUFace] = new("kaiu.ttf"),
            [NotoSansTcFace] = new("NotoSansTC-VF.ttf"),
            [JhengHeiFace] = new("msjh.ttc", Bold: "msjhbd.ttc", BoldItalic: "msjhbd.ttc"),
            [PMingLiUFace] = new("mingliu.ttc"),
            ["msyh"] = new("msyh.ttc"), // Use standard Windows Microsoft YaHei TTC
            [MsGothicFace] = new("msgothic.ttc"), // Use standard Windows MS Gothic TTC
            [MalgunFace] = new("malgun.ttf", Bold: "malgunbd.ttf"), // Malgun Gothic (Korean)
            ["courier"] = new("cour.ttf", "courbd.ttf", "couri.ttf", "courbi.ttf"),
            ["consolas"] = new("consola.ttf", "consolab.ttf", "consolai.ttf", "consolaz.ttf"),
            ["seguisym"] = new("seguisym.ttf"),
            ["cambria"] = new("cambria.ttc", "cambriab.ttf", "cambriai.ttf", "cambriaz.ttf"),
            ["calibri"] = new("calibri.ttf", "calibrib.ttf", "calibrii.ttf", "calibriz.ttf"),
            ["constantia"] = new("constan.ttf", "constanb.ttf", "constani.ttf", "constanz.ttf"),
            ["times"] = new("times.ttf", "timesbd.ttf", "timesi.ttf", "timesbi.ttf"),
            ["segoeui"] = new("segoeui.ttf", "segoeuib.ttf", "segoeuii.ttf", "segoeuiz.ttf")
        };

        private static string GetFontPath(string baseFace, string style)
        {
            string file = FilesByFace.GetValueOrDefault(baseFace, FilesByFace[ArialFace]).ForStyle(style);
            return PlatformFontResolver.ResolveFontFilePath(file) ?? file;
        }

        private const uint CollectionTag = 0x74746366; // "ttcf"
        private const uint HeadTableTag = 0x68656164; // "head"

        /// <summary>One table of a font inside a collection: where its directory entry and its data are.</summary>
        private readonly record struct FontTable(int Record, int SourceOffset, int Length);

        private static byte[] ExtractTtcFace(byte[] collection, int faceIndex)
        {
            if (collection.Length < 16 || ReadUInt32(collection, 0) != CollectionTag) return collection;

            int faceCount = checked((int)ReadUInt32(collection, 8));
            if (faceIndex < 0 || faceIndex >= faceCount) throw new InvalidDataException("Invalid TTC face index.");
            int faceOffset = checked((int)ReadUInt32(collection, 12 + (faceIndex * 4)));
            if (faceOffset < 0 || faceOffset + 12 > collection.Length) throw new InvalidDataException("Invalid TTC face offset.");

            return BuildStandaloneFont(collection, faceOffset, ReadFontTables(collection, faceOffset));
        }

        private static FontTable[] ReadFontTables(byte[] collection, int faceOffset)
        {
            int tableCount = ReadUInt16(collection, faceOffset + 4);
            if (faceOffset + 12 + (tableCount * 16) > collection.Length)
                throw new InvalidDataException("Invalid TTC table directory.");

            var tables = new FontTable[tableCount];
            for (int i = 0; i < tableCount; i++)
            {
                int record = faceOffset + 12 + (i * 16);
                int sourceOffset = checked((int)ReadUInt32(collection, record + 8));
                int length = checked((int)ReadUInt32(collection, record + 12));
                if (sourceOffset < 0 || length < 0 || sourceOffset + length > collection.Length)
                    throw new InvalidDataException("Invalid TTC table range.");
                tables[i] = new FontTable(record, sourceOffset, length);
            }
            return tables;
        }

        private static byte[] BuildStandaloneFont(byte[] collection, int faceOffset, FontTable[] tables)
        {
            int directorySize = 12 + (tables.Length * 16);
            int totalSize = tables.Aggregate(directorySize, (size, table) => checked(size + Align4(table.Length)));
            byte[] font = new byte[totalSize];
            Buffer.BlockCopy(collection, faceOffset, font, 0, directorySize);

            int destination = directorySize;
            int headDestination = -1;
            for (int i = 0; i < tables.Length; i++)
            {
                FontTable table = tables[i];
                WriteUInt32(font, 12 + (i * 16) + 8, (uint)destination);
                Buffer.BlockCopy(collection, table.SourceOffset, font, destination, table.Length);
                if (ReadUInt32(collection, table.Record) == HeadTableTag) headDestination = destination;
                destination += Align4(table.Length);
            }

            if (headDestination >= 0 && headDestination + 12 <= font.Length)
            {
                WriteUInt32(font, headDestination + 8, 0);
                uint sum = FontChecksum(font);
                WriteUInt32(font, headDestination + 8, unchecked(0xB1B0AFBAu - sum));
            }
            return font;
        }

        private static ushort ReadUInt16(byte[] bytes, int offset) =>
            (ushort)((bytes[offset] << 8) | bytes[offset + 1]);

        private static uint ReadUInt32(byte[] bytes, int offset) =>
            ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
            ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)(value >> 24);
            bytes[offset + 1] = (byte)(value >> 16);
            bytes[offset + 2] = (byte)(value >> 8);
            bytes[offset + 3] = (byte)value;
        }

        private static int Align4(int value) => (value + 3) & ~3;

        private static uint FontChecksum(byte[] bytes)
        {
            uint sum = 0;
            for (int i = 0; i < bytes.Length; i += 4)
            {
                uint word = (uint)bytes[i] << 24;
                if (i + 1 < bytes.Length) word |= (uint)bytes[i + 1] << 16;
                if (i + 2 < bytes.Length) word |= (uint)bytes[i + 2] << 8;
                if (i + 3 < bytes.Length) word |= bytes[i + 3];
                sum = unchecked(sum + word);
            }
            return sum;
        }
    }
