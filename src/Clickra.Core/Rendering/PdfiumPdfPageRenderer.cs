#if !WINDOWS
#pragma warning disable S6640 // PDFium font hook interop requires unmanaged function pointers in FpdfSysFontInfo
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace Clickra.Core.Rendering;

/// <summary>
/// Cross-platform PDF page renderer backed by PDFium (<c>libpdfium.so</c> / <c>libpdfium.dylib</c>)
/// for Linux and macOS. Serializes all native PDFium calls under a single lock, supplies
/// <see cref="PdfiumFallbackFontProvider"/> as a last-resort fallback when system font mapping fails,
/// and reports missing-glyph diagnostics when neither system nor bundled fonts cover page text.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook interop requires unmanaged function pointers in FpdfSysFontInfo struct.")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook interop requires unmanaged function pointers in FpdfSysFontInfo struct.")]
internal sealed class PdfiumPdfPageRenderer : IPdfPageRenderer
{
    private const int FPDFBitmap_BGRA = 4;
    private const int FPDF_ANNOT = 0x01;
    private const uint FPDF_ERR_PASSWORD = 4;
    private const int FXFONT_GB2312_CHARSET = 134;
    private const int FXFONT_CHINESEBIG5_CHARSET = 136;
    private const int FXFONT_SHIFTJIS_CHARSET = 128;
    private const int FXFONT_HANGEUL_CHARSET = 129;

    private static readonly object RenderLock = new();
    private static readonly IntPtr FallbackFontHandle = new(0x4E4F544F); // 'NOTO' sentinel

    private static bool _initAttempted;
    private static bool _isAvailable;
    private static string? _unavailableReason;

    private static IntPtr _defaultSysFontPtr;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S1450", Justification = "Retains unmanaged wrapper struct pointer for lifetime of PDFium process.")]
    private static IntPtr _wrapperSysFontPtr;
    private static readonly List<(string Face, int Charset)> UnmappedFonts = new();
    private static bool _usedFallbackFont;

    public static PdfiumPdfPageRenderer Instance { get; } = new();

    private PdfiumPdfPageRenderer()
    {
    }

    public bool IsAvailable
    {
        get
        {
            lock (RenderLock)
            {
                EnsureInitializedLocked();
                return _isAvailable;
            }
        }
    }

    public string? UnavailableReason
    {
        get
        {
            lock (RenderLock)
            {
                EnsureInitializedLocked();
                return _unavailableReason;
            }
        }
    }

    public IBitmapImage? RenderPageToWidth(
        string filePath,
        int pageNumber1Based,
        int targetWidth,
        string fontName,
        string? password = null)
    {
        _ = fontName;
        return RenderPageToWidthWithDiagnostics(filePath, pageNumber1Based, targetWidth, fontName, password).Image;
    }

    public IBitmapImage? RenderPageAtDpi(
        string filePath,
        int pageNumber1Based,
        int dpi,
        string? password = null)
    {
        return RenderPageAtDpiWithDiagnostics(filePath, pageNumber1Based, dpi, password).Image;
    }

    public PdfPageRenderOutcome RenderPageToWidthWithDiagnostics(
        string filePath,
        int pageNumber1Based,
        int targetWidth,
        string fontName,
        string? password = null)
    {
        _ = fontName;
        return RenderCore(
            filePath,
            pageNumber1Based,
            targetWidth > 0 ? targetWidth : 200,
            useDpi: false,
            dpi: 0,
            password);
    }

    public PdfPageRenderOutcome RenderPageAtDpiWithDiagnostics(
        string filePath,
        int pageNumber1Based,
        int dpi,
        string? password = null)
    {
        return RenderCore(
            filePath,
            pageNumber1Based,
            targetWidth: 0,
            useDpi: true,
            dpi: dpi > 0 ? dpi : 150,
            password);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium native interop rendering pipeline.")]
    private static PdfPageRenderOutcome RenderCore(
        string filePath,
        int pageNumber1Based,
        int targetWidth,
        bool useDpi,
        int dpi,
        string? password)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath) || pageNumber1Based < 1)
        {
            return new PdfPageRenderOutcome(
                null,
                PdfRenderStatus.Failed,
                Array.Empty<MissingGlyphScript>().ToHashSet());
        }

        lock (RenderLock)
        {
            if (!EnsureInitializedLocked())
            {
                return new PdfPageRenderOutcome(
                    null,
                    PdfRenderStatus.RendererUnavailable,
                    Array.Empty<MissingGlyphScript>().ToHashSet(),
                    ErrorMessage: _unavailableReason);
            }

            UnmappedFonts.Clear();
            _usedFallbackFont = false;

            IntPtr doc = PdfiumNative.FPDF_LoadDocument(filePath, password);
            if (doc == IntPtr.Zero)
            {
                uint err = PdfiumNative.FPDF_GetLastError();
                PdfRenderStatus status = err == FPDF_ERR_PASSWORD
                    ? PdfRenderStatus.PasswordRequiredOrInvalid
                    : PdfRenderStatus.Failed;
                return new PdfPageRenderOutcome(
                    null,
                    status,
                    Array.Empty<MissingGlyphScript>().ToHashSet(),
                    ErrorMessage: $"FPDF_LoadDocument failed (err={err})");
            }

            IntPtr formInfoPtr = Marshal.AllocHGlobal(512);
            Marshal.Copy(new byte[512], 0, formInfoPtr, 512);
            Marshal.WriteInt32(formInfoPtr, 1); // FPDF_FORMFILLINFO.version = 1
            IntPtr formHandle = PdfiumNative.FPDFDOC_InitFormFillEnvironment(doc, formInfoPtr);

            try
            {
                int pageCount = PdfiumNative.FPDF_GetPageCount(doc);
                if (pageNumber1Based < 1 || pageNumber1Based > pageCount)
                {
                    return new PdfPageRenderOutcome(
                        null,
                        PdfRenderStatus.Failed,
                        Array.Empty<MissingGlyphScript>().ToHashSet(),
                        ErrorMessage: $"Page {pageNumber1Based} out of range ({pageCount})");
                }

                IntPtr page = PdfiumNative.FPDF_LoadPage(doc, pageNumber1Based - 1);
                if (page == IntPtr.Zero)
                {
                    return new PdfPageRenderOutcome(
                        null,
                        PdfRenderStatus.Failed,
                        Array.Empty<MissingGlyphScript>().ToHashSet(),
                        ErrorMessage: $"FPDF_LoadPage failed (err={PdfiumNative.FPDF_GetLastError()})");
                }

                if (formHandle != IntPtr.Zero)
                {
                    PdfiumNative.FORM_OnAfterLoadPage(page, formHandle);
                }

                try
                {
                    float ptsW = PdfiumNative.FPDF_GetPageWidthF(page);
                    float ptsH = PdfiumNative.FPDF_GetPageHeightF(page);
                    if (ptsW <= 0) ptsW = 595f;
                    if (ptsH <= 0) ptsH = 842f;

                    int width = useDpi
                        ? Math.Max(1, (int)Math.Round(ptsW * dpi / 72.0))
                        : Math.Max(1, targetWidth);
                    int height = useDpi
                        ? Math.Max(1, (int)Math.Round(ptsH * dpi / 72.0))
                        : Math.Max(1, (int)Math.Round(width * (double)ptsH / ptsW));

                    var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
                    var skBitmap = new SKBitmap(info);
                    bool ownershipTransferred = false;

                    try
                    {
                        IntPtr pixels = skBitmap.GetPixels();
                        int stride = skBitmap.RowBytes;
                        IntPtr fpdfBmp = PdfiumNative.FPDFBitmap_CreateEx(width, height, FPDFBitmap_BGRA, pixels, stride);
                        if (fpdfBmp == IntPtr.Zero)
                        {
                            return new PdfPageRenderOutcome(
                                null,
                                PdfRenderStatus.Failed,
                                Array.Empty<MissingGlyphScript>().ToHashSet(),
                                ErrorMessage: "FPDFBitmap_CreateEx returned null");
                        }

                        try
                        {
                            PdfiumNative.FPDFBitmap_FillRect(fpdfBmp, 0, 0, width, height, 0xFFFFFFFF);
                            PdfiumNative.FPDF_RenderPageBitmap(fpdfBmp, page, 0, 0, width, height, 0, FPDF_ANNOT);
                            if (formHandle != IntPtr.Zero)
                            {
                                PdfiumNative.FPDF_FFLDraw(formHandle, fpdfBmp, page, 0, 0, width, height, 0, FPDF_ANNOT);
                            }
                        }
                        finally
                        {
                            PdfiumNative.FPDFBitmap_Destroy(fpdfBmp);
                        }

                        (HashSet<MissingGlyphScript> missingScripts, int missingCount) = DetectMissingGlyphsLocked(page);
                        double renderDpi = useDpi ? dpi : 96.0;
                        var resultImage = new SkiaBitmapImage(skBitmap, renderDpi, renderDpi);
                        ownershipTransferred = true;

                        return new PdfPageRenderOutcome(
                            resultImage,
                            PdfRenderStatus.Success,
                            missingScripts,
                            missingCount);
                    }
                    finally
                    {
                        if (!ownershipTransferred)
                        {
                            skBitmap.Dispose();
                        }
                    }
                }
                finally
                {
                    if (formHandle != IntPtr.Zero)
                    {
                        PdfiumNative.FORM_OnBeforeClosePage(page, formHandle);
                    }
                    PdfiumNative.FPDF_ClosePage(page);
                }
            }
            finally
            {
                if (formHandle != IntPtr.Zero)
                {
                    PdfiumNative.FPDFDOC_ExitFormFillEnvironment(formHandle);
                }
                Marshal.FreeHGlobal(formInfoPtr);
                PdfiumNative.FPDF_CloseDocument(doc);
            }
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium glyph inspection loop.")]
    private static (HashSet<MissingGlyphScript> Scripts, int Count) DetectMissingGlyphsLocked(IntPtr page)
    {
        var scripts = new HashSet<MissingGlyphScript>();
        if (UnmappedFonts.Count == 0)
        {
            return (scripts, 0);
        }

        IntPtr textPage = PdfiumNative.FPDFText_LoadPage(page);
        if (textPage == IntPtr.Zero)
        {
            return (scripts, 0);
        }

        int missingCount = 0;
        try
        {
            int charCount = PdfiumNative.FPDFText_CountChars(textPage);
            byte[] fontNameBuf = new byte[256];

            for (int i = 0; i < charCount; i++)
            {
                uint cp = PdfiumNative.FPDFText_GetUnicode(textPage, i);
                if (cp <= 0x20 || (cp <= 0xFFFF && char.IsWhiteSpace((char)cp)))
                {
                    continue;
                }

                string? charFont = GetCharFontName(textPage, i, fontNameBuf);
                int matchedCharset = FindMatchingUnmappedCharset(charFont);
                if (matchedCharset < 0 && !string.IsNullOrEmpty(charFont))
                {
                    matchedCharset = InferUnmappedCharsetFromCodePoint((int)cp);
                    if (matchedCharset < 0)
                    {
                        continue;
                    }
                }

                if (_usedFallbackFont && PdfiumFallbackFontProvider.ContainsCodePoint((int)cp))
                {
                    continue;
                }

                missingCount++;
                scripts.Add(ClassifyMissingScript((int)cp, matchedCharset));
            }
        }
        finally
        {
            PdfiumNative.FPDFText_ClosePage(textPage);
        }

        return (scripts, missingCount);
    }

    private static string? GetCharFontName(IntPtr textPage, int charIndex, byte[] buffer)
    {
        int flags = 0;
        var handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            nuint len = PdfiumNative.FPDFText_GetFontInfo(textPage, charIndex, handle.AddrOfPinnedObject(), (nuint)buffer.Length, out flags);
            if (len <= 1)
            {
                return null;
            }
            int byteLen = (int)Math.Min(len - 1, (nuint)buffer.Length);
            return Encoding.UTF8.GetString(buffer, 0, byteLen);
        }
        catch
        {
            return null;
        }
        finally
        {
            handle.Free();
        }
    }

    private static int FindMatchingUnmappedCharset(string? charFont)
    {
        if (string.IsNullOrEmpty(charFont))
        {
            return UnmappedFonts.Count > 0 ? UnmappedFonts[0].Charset : -1;
        }

        int plusIdx = charFont.IndexOf('+');
        string normalizedCharFont = plusIdx == 6 && charFont.Length > 7
            ? charFont[(plusIdx + 1)..]
            : charFont;

        foreach (var (face, charset) in UnmappedFonts)
        {
            if (face.Equals(normalizedCharFont, StringComparison.OrdinalIgnoreCase) ||
                face.Equals(charFont, StringComparison.OrdinalIgnoreCase))
            {
                return charset;
            }
        }

        return -1;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "Unicode range classification for unmapped charsets.")]
    private static int InferUnmappedCharsetFromCodePoint(int codePoint)
    {
        if (codePoint is (>= 0xAC00 and <= 0xD7AF) or (>= 0x1100 and <= 0x11FF) or (>= 0x3130 and <= 0x318F))
        {
            return HasUnmappedCharset(FXFONT_HANGEUL_CHARSET) ? FXFONT_HANGEUL_CHARSET : -1;
        }

        if (codePoint is (>= 0x3040 and <= 0x309F) or (>= 0x30A0 and <= 0x30FF) or (>= 0x31F0 and <= 0x31FF))
        {
            return HasUnmappedCharset(FXFONT_SHIFTJIS_CHARSET) ? FXFONT_SHIFTJIS_CHARSET : -1;
        }

        if (codePoint is (>= 0x4E00 and <= 0x9FFF) or (>= 0x3400 and <= 0x4DBF) or (>= 0x20000 and <= 0x2A6DF))
        {
            if (HasUnmappedCharset(FXFONT_GB2312_CHARSET))
                return FXFONT_GB2312_CHARSET;
            if (HasUnmappedCharset(FXFONT_CHINESEBIG5_CHARSET))
                return FXFONT_CHINESEBIG5_CHARSET;
            if (HasUnmappedCharset(FXFONT_SHIFTJIS_CHARSET))
                return FXFONT_SHIFTJIS_CHARSET;
            if (HasUnmappedCharset(FXFONT_HANGEUL_CHARSET))
                return FXFONT_HANGEUL_CHARSET;
        }

        return -1;
    }

    private static bool HasUnmappedCharset(int charset)
    {
        foreach (var (_, c) in UnmappedFonts)
        {
            if (c == charset)
            {
                return true;
            }
        }
        return false;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "Unicode range classification for missing scripts.")]
    private static MissingGlyphScript ClassifyMissingScript(int codePoint, int charset)
    {
        if (codePoint is (>= 0xAC00 and <= 0xD7AF) or (>= 0x1100 and <= 0x11FF) or (>= 0x3130 and <= 0x318F))
        {
            return MissingGlyphScript.Korean;
        }

        if (codePoint is (>= 0x3040 and <= 0x309F) or (>= 0x30A0 and <= 0x30FF) or (>= 0x31F0 and <= 0x31FF))
        {
            return MissingGlyphScript.Japanese;
        }

        if (codePoint is (>= 0x4E00 and <= 0x9FFF) or (>= 0x3400 and <= 0x4DBF) or (>= 0x20000 and <= 0x2A6DF))
        {
            if (charset == FXFONT_GB2312_CHARSET)
                return MissingGlyphScript.SimplifiedChinese;
            if (charset == FXFONT_HANGEUL_CHARSET)
                return MissingGlyphScript.Korean;
            if (charset == FXFONT_SHIFTJIS_CHARSET)
                return MissingGlyphScript.Japanese;
            if (charset == FXFONT_CHINESEBIG5_CHARSET)
                return MissingGlyphScript.TraditionalChinese;

            // Since NotoSansTC-Regular.ttf already includes common Traditional Chinese and Kanji,
            // missing CJK ideographs when fallback is active are predominantly Simplified Chinese.
            return _usedFallbackFont ? MissingGlyphScript.SimplifiedChinese : MissingGlyphScript.TraditionalChinese;
        }

        return MissingGlyphScript.Other;
    }

    private static bool EnsureInitializedLocked()
    {
        if (_initAttempted)
        {
            return _isAvailable;
        }

        _initAttempted = true;
        try
        {
            PdfiumNative.FPDF_InitLibrary();
            InstallSystemFontWrapperLocked();
            _isAvailable = true;
            _unavailableReason = null;
            return true;
        }
        catch (DllNotFoundException ex)
        {
            _isAvailable = false;
            _unavailableReason = $"Native PDFium library could not be loaded: {ex.Message}";
            return false;
        }
        catch (BadImageFormatException ex)
        {
            _isAvailable = false;
            _unavailableReason = $"Native PDFium library architecture mismatch: {ex.Message}";
            return false;
        }
        catch (EntryPointNotFoundException ex)
        {
            _isAvailable = false;
            _unavailableReason = $"Native PDFium entry point missing: {ex.Message}";
            return false;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    private static unsafe void InstallSystemFontWrapperLocked()
    {
        _defaultSysFontPtr = PdfiumNative.FPDF_GetDefaultSystemFontInfo();
        if (_defaultSysFontPtr == IntPtr.Zero)
        {
            return;
        }

        // LP64 struct layout: int version (4 + 4 pad) + 8 function pointers = 72 bytes.
        _wrapperSysFontPtr = Marshal.AllocHGlobal(72);
        Marshal.Copy(new byte[72], 0, _wrapperSysFontPtr, 72);
        var sysFont = (FpdfSysFontInfo*)_wrapperSysFontPtr;
        sysFont->version = 1;
        sysFont->Release = &OnSysFontRelease;
        sysFont->EnumFonts = &OnSysFontEnumFonts;
        sysFont->MapFont = &OnSysFontMapFont;
        sysFont->GetFont = &OnSysFontGetFont;
        sysFont->GetFontData = &OnSysFontGetFontData;
        sysFont->GetFaceName = &OnSysFontGetFaceName;
        sysFont->GetFontCharset = &OnSysFontGetFontCharset;
        sysFont->DeleteFont = &OnSysFontDeleteFont;

        PdfiumNative.FPDF_SetSystemFontInfo(_wrapperSysFontPtr);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe void OnSysFontRelease(IntPtr pThis)
    {
        _ = pThis;
        if (_defaultSysFontPtr != IntPtr.Zero)
        {
            var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
            if (def->Release != null)
            {
                def->Release(_defaultSysFontPtr);
            }
            PdfiumNative.FPDF_FreeDefaultSystemFontInfo(_defaultSysFontPtr);
            _defaultSysFontPtr = IntPtr.Zero;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe void OnSysFontEnumFonts(IntPtr pThis, IntPtr pMapper)
    {
        _ = pThis;
        if (_defaultSysFontPtr == IntPtr.Zero) return;
        var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
        if (def->EnumFonts != null)
        {
            def->EnumFonts(_defaultSysFontPtr, pMapper);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe IntPtr OnSysFontMapFont(
        IntPtr pThis,
        int weight,
        int bItalic,
        int charset,
        int pitchFamily,
        IntPtr face,
        IntPtr bExact)
    {
        _ = pThis;
        if (_defaultSysFontPtr != IntPtr.Zero)
        {
            var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
            if (def->MapFont != null)
            {
                IntPtr mapped = def->MapFont(_defaultSysFontPtr, weight, bItalic, charset, pitchFamily, face, bExact);
                if (mapped != IntPtr.Zero)
                {
                    if (MappedFontSupportsCharset(def, mapped, charset))
                    {
                        return mapped;
                    }

                    if (def->DeleteFont != null)
                    {
                        def->DeleteFont(_defaultSysFontPtr, mapped);
                    }
                }
            }
        }

        string faceName = Marshal.PtrToStringUTF8(face) ?? string.Empty;
        UnmappedFonts.Add((faceName, charset));

        if (PdfiumFallbackFontProvider.HasFont)
        {
            _usedFallbackFont = true;
            if (bExact != IntPtr.Zero)
            {
                Marshal.WriteInt32(bExact, 0);
            }
            return FallbackFontHandle;
        }

        return IntPtr.Zero;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    private static unsafe bool MappedFontSupportsCharset(FpdfSysFontInfo* def, IntPtr mappedFont, int charset)
    {
        int probeCodePoint = charset switch
        {
            128 => 0x3042, // SHIFTJIS_CHARSET: 'あ'
            129 => 0xD55C, // HANGEUL_CHARSET: '한'
            134 => 0x7B80, // GB2312_CHARSET: '简'
            136 => 0x7E41, // CHINESEBIG5_CHARSET: '繁'
            _ => -1,
        };
        if (probeCodePoint < 0)
        {
            return true;
        }

        if (def->GetFontData == null)
        {
            return def->GetFontCharset == null || def->GetFontCharset(_defaultSysFontPtr, mappedFont) == charset;
        }

        const uint cmapTag = 0x636D6170; // 'cmap'
        nuint cmapLen = def->GetFontData(_defaultSysFontPtr, mappedFont, cmapTag, IntPtr.Zero, 0);
        if (cmapLen < 4 || cmapLen > 16 * 1024 * 1024)
        {
            return false;
        }

        byte[] cmapBuf = new byte[(int)cmapLen];
        fixed (byte* ptr = cmapBuf)
        {
            nuint read = def->GetFontData(_defaultSysFontPtr, mappedFont, cmapTag, (IntPtr)ptr, cmapLen);
            if (read < 4)
            {
                return false;
            }
            return PdfiumFallbackFontProvider.CmapContainsCodePoint(cmapBuf.AsSpan(0, (int)Math.Min(read, cmapLen)), probeCodePoint);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe IntPtr OnSysFontGetFont(IntPtr pThis, IntPtr face)
    {
        _ = pThis;
        if (_defaultSysFontPtr == IntPtr.Zero) return IntPtr.Zero;
        var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
        return def->GetFont != null ? def->GetFont(_defaultSysFontPtr, face) : IntPtr.Zero;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe nuint OnSysFontGetFontData(
        IntPtr pThis,
        IntPtr hFont,
        uint table,
        IntPtr buffer,
        nuint bufSize)
    {
        _ = pThis;
        if (hFont == FallbackFontHandle)
        {
            if (!PdfiumFallbackFontProvider.TryGetTableSlice(table, out byte[]? bytes, out int offset, out int length) || bytes is null)
            {
                return 0;
            }

            if (buffer == IntPtr.Zero || bufSize == 0)
            {
                return (nuint)length;
            }

            int toCopy = (int)Math.Min((nuint)length, bufSize);
            Marshal.Copy(bytes, offset, buffer, toCopy);
            return (nuint)toCopy;
        }

        if (_defaultSysFontPtr == IntPtr.Zero) return 0;
        var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
        return def->GetFontData != null
            ? def->GetFontData(_defaultSysFontPtr, hFont, table, buffer, bufSize)
            : 0;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe nuint OnSysFontGetFaceName(
        IntPtr pThis,
        IntPtr hFont,
        IntPtr buffer,
        nuint bufSize)
    {
        _ = pThis;
        if (hFont == FallbackFontHandle)
        {
            ReadOnlySpan<byte> name = "Noto Sans TC\0"u8;
            if (buffer == IntPtr.Zero || bufSize == 0)
            {
                return (nuint)name.Length;
            }
            int toCopy = (int)Math.Min((nuint)name.Length, bufSize);
            name[..toCopy].CopyTo(new Span<byte>((void*)buffer, toCopy));
            return (nuint)toCopy;
        }

        if (_defaultSysFontPtr == IntPtr.Zero) return 0;
        var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
        return def->GetFaceName != null
            ? def->GetFaceName(_defaultSysFontPtr, hFont, buffer, bufSize)
            : 0;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe int OnSysFontGetFontCharset(IntPtr pThis, IntPtr hFont)
    {
        _ = pThis;
        if (hFont == FallbackFontHandle)
        {
            return FXFONT_CHINESEBIG5_CHARSET;
        }

        if (_defaultSysFontPtr == IntPtr.Zero) return 0;
        var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
        return def->GetFontCharset != null ? def->GetFontCharset(_defaultSysFontPtr, hFont) : 0;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S3776", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook callback interop.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook callback interop.")]
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static unsafe void OnSysFontDeleteFont(IntPtr pThis, IntPtr hFont)
    {
        _ = pThis;
        if (hFont == FallbackFontHandle)
        {
            return;
        }

        if (_defaultSysFontPtr == IntPtr.Zero) return;
        var def = (FpdfSysFontInfo*)_defaultSysFontPtr;
        if (def->DeleteFont != null)
        {
            def->DeleteFont(_defaultSysFontPtr, hFont);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S6640", Justification = "PDFium font hook interop requires unmanaged function pointers in FpdfSysFontInfo struct.")]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("csharpsquid", "S6640", Justification = "PDFium font hook interop requires unmanaged function pointers in FpdfSysFontInfo struct.")]
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct FpdfSysFontInfo
    {
        public int version;
        public delegate* unmanaged[Cdecl]<IntPtr, void> Release;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> EnumFonts;
        public delegate* unmanaged[Cdecl]<IntPtr, int, int, int, int, IntPtr, IntPtr, IntPtr> MapFont;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr> GetFont;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, nuint, nuint> GetFontData;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, nuint, nuint> GetFaceName;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int> GetFontCharset;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> DeleteFont;
    }

    private static class PdfiumNative
    {
        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDF_InitLibrary();

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        public static extern IntPtr FPDF_LoadDocument(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string file_path,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FPDF_GetLastError();

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDF_CloseDocument(IntPtr document);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern int FPDF_GetPageCount(IntPtr document);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr FPDF_LoadPage(IntPtr document, int page_index);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDF_ClosePage(IntPtr page);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern float FPDF_GetPageWidthF(IntPtr page);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern float FPDF_GetPageHeightF(IntPtr page);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr first_scan, int stride);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int start_x, int start_y, int size_x, int size_y, int rotate, int flags);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDFBitmap_Destroy(IntPtr bitmap);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr FPDFDOC_InitFormFillEnvironment(IntPtr document, IntPtr formInfo);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDFDOC_ExitFormFillEnvironment(IntPtr hHandle);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FORM_OnAfterLoadPage(IntPtr page, IntPtr hHandle);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FORM_OnBeforeClosePage(IntPtr page, IntPtr hHandle);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDF_FFLDraw(IntPtr hHandle, IntPtr bitmap, IntPtr page, int start_x, int start_y, int size_x, int size_y, int rotate, int flags);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr FPDF_GetDefaultSystemFontInfo();

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDF_SetSystemFontInfo(IntPtr pFontInfo);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDF_FreeDefaultSystemFontInfo(IntPtr pFontInfo);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr FPDFText_LoadPage(IntPtr page);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern void FPDFText_ClosePage(IntPtr text_page);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern int FPDFText_CountChars(IntPtr text_page);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern uint FPDFText_GetUnicode(IntPtr text_page, int index);

        [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
        public static extern nuint FPDFText_GetFontInfo(IntPtr text_page, int index, IntPtr buffer, nuint buflen, out int flags);
    }
}
#endif
