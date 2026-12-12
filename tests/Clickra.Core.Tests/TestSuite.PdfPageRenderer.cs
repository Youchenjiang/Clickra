using System;
using System.IO;
using System.Linq;
using Clickra.Core.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Annotations;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private static string? FindBundledNotoSansTcPath()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 8 && dir is not null; i++)
        {
            string candidate = Path.Combine(dir, "src", "Clickra.Desktop", "Assets", "Fonts", "NotoSansTC-Regular.ttf");
            if (File.Exists(candidate))
            {
                return candidate;
            }
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    public static void RegisterPdfPageRendererTests(TestRunner runner)
    {
        runner.Run("PdfiumFallbackFontProvider parses cmap coverage for TC, JP, SC, and Korean", () =>
        {
            string? fontPath = FindBundledNotoSansTcPath();
            Assert.True(fontPath is not null, "Bundled NotoSansTC-Regular.ttf not found.");

            try
            {
                PdfiumFallbackFontProvider.Register(() => File.ReadAllBytes(fontPath!));
                Assert.True(PdfiumFallbackFontProvider.HasFont, "Expected fallback font to be loaded.");
                Assert.True(PdfiumFallbackFontProvider.TryGetTableSlice(0, out byte[]? fullBytes, out int offset, out int length), "Expected full font slice.");
                Assert.True(fullBytes is not null, "Expected non-null font bytes.");
                Assert.Equal(0, offset);
                Assert.Equal(fullBytes!.Length, length);

                Assert.True(PdfiumFallbackFontProvider.TryGetTableSlice(0x636D6170, out _, out _, out int cmapLen), "Expected cmap table slice.");
                Assert.True(cmapLen > 16, "Expected non-empty cmap table.");

                // Traditional Chinese & Japanese Kanji/Kana are covered
                Assert.True(PdfiumFallbackFontProvider.ContainsCodePoint('繁'), "Expected '繁' in NotoSansTC cmap.");
                Assert.True(PdfiumFallbackFontProvider.ContainsCodePoint('體'), "Expected '體' in NotoSansTC cmap.");
                Assert.True(PdfiumFallbackFontProvider.ContainsCodePoint('東'), "Expected '東' in NotoSansTC cmap.");
                Assert.True(PdfiumFallbackFontProvider.ContainsCodePoint('テ'), "Expected 'テ' in NotoSansTC cmap.");

                // Simplified-only & Korean Hangul are NOT in the bundled subset
                Assert.False(PdfiumFallbackFontProvider.ContainsCodePoint('简'), "Did not expect '简' in NotoSansTC cmap.");
                Assert.False(PdfiumFallbackFontProvider.ContainsCodePoint('汉'), "Did not expect '汉' in NotoSansTC cmap.");
                Assert.False(PdfiumFallbackFontProvider.ContainsCodePoint('한'), "Did not expect '한' in NotoSansTC cmap.");
                Assert.False(PdfiumFallbackFontProvider.ContainsCodePoint('국'), "Did not expect '국' in NotoSansTC cmap.");
            }
            finally
            {
                PdfiumFallbackFontProvider.Register(null);
            }
        });

        runner.Run("Active IPdfPageRenderer renders basic and encrypted PDFs", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"clickra_renderer_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                string basicPdf = Path.Combine(tempDir, "basic.pdf");
                using (var doc = new PdfDocument())
                {
                    PdfPage page = doc.AddPage();
                    using XGraphics gfx = XGraphics.FromPdfPage(page);
                    gfx.DrawRectangle(XBrushes.Navy, 40, 40, 200, 120);
                    gfx.DrawString("Hello Clickra", new XFont("Arial", 18), XBrushes.Black, 40, 200);
                    doc.Save(basicPdf);
                }

                Assert.True(PdfPageRendererProvider.Current.IsAvailable, "Expected active renderer to be available.");
                using IBitmapImage? rendered = PdfPageRendererProvider.Current.RenderPageAtDpi(basicPdf, 1, 150);
                Assert.True(rendered is not null, "Expected non-null rendered bitmap.");
                Assert.True(rendered!.Width > 100, "Expected rendered width > 100.");
                Assert.True(rendered.Height > 100, "Expected rendered height > 100.");

                using IBitmapImage? thumb = PdfPageRendererProvider.Current.RenderPageToWidth(basicPdf, 1, 220, "Arial");
                Assert.True(thumb is not null, "Expected non-null thumbnail bitmap.");
                Assert.True(thumb!.Width >= 220 && thumb.Height > thumb.Width, $"Expected portrait thumbnail width >= 220, got {thumb.Width}x{thumb.Height}.");

                string encPdf = Path.Combine(tempDir, "encrypted.pdf");
                string pwd = Guid.NewGuid().ToString("N")[..12];
                using (var doc = new PdfDocument())
                {
                    PdfPage page = doc.AddPage();
                    using XGraphics gfx = XGraphics.FromPdfPage(page);
                    gfx.DrawRectangle(XBrushes.DarkGreen, 50, 50, 180, 100);
                    doc.SecuritySettings.UserPassword = pwd;
                    doc.SecuritySettings.OwnerPassword = pwd + "_owner";
                    doc.Save(encPdf);
                }

                using IBitmapImage? wrongPwdImg = PdfPageRendererProvider.Current.RenderPageAtDpi(encPdf, 1, 150, pwd + "_wrong");
                Assert.True(wrongPwdImg is null, "Wrong password should return null.");

                using IBitmapImage? rightPwdImg = PdfPageRendererProvider.Current.RenderPageAtDpi(encPdf, 1, 150, pwd);
                Assert.True(rightPwdImg is not null, "Expected non-null bitmap with right password.");
                Assert.True(rightPwdImg!.Width > 100, "Right password should render page.");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        });

        runner.Run("Active IPdfPageRenderer renders forms and annotations", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"clickra_forms_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);

            try
            {
                string pdfPath = Path.Combine(tempDir, "forms_annots.pdf");
                using (var doc = new PdfDocument())
                {
                    PdfPage page = doc.AddPage();

                    var annot = new PdfTextAnnotation
                    {
                        Title = "Note",
                        Contents = "Annotation test",
                        Color = XColor.FromArgb(255, 255, 220, 0),
                        Rectangle = new PdfRectangle(new XRect(60, 620, 180, 30)),
                    };
                    page.Annotations.Add(annot);

                    var acroForm = new PdfDictionary(doc);
                    acroForm.Elements.SetBoolean("/NeedAppearances", true);
                    var field = new PdfDictionary(doc);
                    field.Elements.SetName("/Type", "/Annot");
                    field.Elements.SetName("/Subtype", "/Widget");
                    field.Elements.SetName("/FT", "/Tx");
                    field.Elements.SetString("/T", "NameField");
                    field.Elements.SetString("/V", "Clickra Form Value");
                    field.Elements.SetString("/DA", "/Helv 12 Tf 0 0 0 rg");
                    var rect = new PdfArray(doc);
                    rect.Elements.Add(new PdfReal(60));
                    rect.Elements.Add(new PdfReal(520));
                    rect.Elements.Add(new PdfReal(300));
                    rect.Elements.Add(new PdfReal(550));
                    field.Elements.SetObject("/Rect", rect);
                    doc.Internals.AddObject(field);
                    page.Elements.GetArray("/Annots")!.Elements.Add(field.Reference!);

                    var fieldsArr = new PdfArray(doc);
                    fieldsArr.Elements.Add(field.Reference!);
                    acroForm.Elements.SetObject("/Fields", fieldsArr);
                    doc.Internals.Catalog.Elements.SetObject("/AcroForm", acroForm);

                    doc.Save(pdfPath);
                }

                using IBitmapImage? img = PdfPageRendererProvider.Current.RenderPageAtDpi(pdfPath, 1, 150);
                Assert.True(img is not null, "Expected non-null bitmap for forms/annotations.");
                byte[] rgb = BitmapServiceProvider.Current.EncodeRawPixels(img!, 3);
                bool hasNonWhite = rgb.Any(b => b < 250);
                Assert.True(hasNonWhite, "Form field or annotation should produce non-white pixels.");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, recursive: true);
                }
            }
        });

        runner.Run("MissingGlyphWarningFormatter formats script-specific warnings in all 5 locales", () =>
        {
            var scripts = new System.Collections.Generic.HashSet<MissingGlyphScript>
            {
                MissingGlyphScript.Korean,
                MissingGlyphScript.SimplifiedChinese,
            };

            foreach (string lang in new[] { "zh-TW", "en-US", "zh-CN", "ja-JP", "ko-KR" })
            {
                string doneMsg = MissingGlyphWarningFormatter.FormatToImageCompletionWarning(lang, scripts);
                string uiMsg = MissingGlyphWarningFormatter.FormatUiWarning(lang, scripts);
                Assert.True(!string.IsNullOrWhiteSpace(doneMsg), $"Expected non-empty completion warning for {lang}.");
                Assert.True(!string.IsNullOrWhiteSpace(uiMsg), $"Expected non-empty UI warning for {lang}.");
                Assert.True(doneMsg.Contains("Noto Sans CJK KR", StringComparison.Ordinal), $"Expected Korean font recommendation in {lang}.");
                Assert.True(doneMsg.Contains("Noto Sans CJK SC", StringComparison.Ordinal), $"Expected SC font recommendation in {lang}.");
                Assert.True(!doneMsg.Contains("{fonts}", StringComparison.Ordinal), $"Unreplaced placeholder in {lang}.");
                Assert.True(!uiMsg.Contains("{fonts}", StringComparison.Ordinal), $"Unreplaced UI placeholder in {lang}.");
            }
        });

        runner.Run("PdfContrastEnhancer IBitmapImage overloads enhance and convert to grayscale", () =>
        {
            byte[] pixels = new byte[4 * 4 * 3];
            for (int i = 0; i < pixels.Length; i += 3)
            {
                pixels[i] = 180;
                pixels[i + 1] = 120;
                pixels[i + 2] = 60;
            }
            using IBitmapImage img = BitmapServiceProvider.Current.LoadFromRawPixels(4, 4, 3, pixels);
            PdfContrastEnhancer.Enhance(img, PdfContrastEnhancer.DefaultGamma);
            PdfContrastEnhancer.ConvertToGrayscale(img);
            byte[] outRgb = BitmapServiceProvider.Current.EncodeRawPixels(img, 3);
            Assert.Equal(outRgb[0], outRgb[1]);
            Assert.Equal(outRgb[1], outRgb[2]);
        });
    }
}
