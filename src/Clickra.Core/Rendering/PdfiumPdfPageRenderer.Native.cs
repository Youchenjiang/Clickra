using System.Runtime.InteropServices;

namespace Clickra.Core.Rendering;

internal sealed partial class PdfiumPdfPageRenderer
{
    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_InitLibrary();

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern IntPtr FPDF_LoadDocument(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string file_path,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint FPDF_GetLastError();

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_CloseDocument(IntPtr document);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FPDF_GetPageCount(IntPtr document);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDF_LoadPage(IntPtr document, int page_index);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_ClosePage(IntPtr page);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern float FPDF_GetPageWidthF(IntPtr page);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern float FPDF_GetPageHeightF(IntPtr page);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDFBitmap_CreateEx(int width, int height, int format, IntPtr first_scan, int stride);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int start_x, int start_y, int size_x, int size_y, int rotate, int flags);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDFBitmap_Destroy(IntPtr bitmap);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDFDOC_InitFormFillEnvironment(IntPtr document, IntPtr formInfo);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDFDOC_ExitFormFillEnvironment(IntPtr hHandle);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FORM_OnAfterLoadPage(IntPtr page, IntPtr hHandle);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FORM_OnBeforeClosePage(IntPtr page, IntPtr hHandle);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_FFLDraw(IntPtr hHandle, IntPtr bitmap, IntPtr page, int start_x, int start_y, int size_x, int size_y, int rotate, int flags);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDF_GetDefaultSystemFontInfo();

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_SetSystemFontInfo(IntPtr pFontInfo);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDF_FreeDefaultSystemFontInfo(IntPtr pFontInfo);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr FPDFText_LoadPage(IntPtr page);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern void FPDFText_ClosePage(IntPtr text_page);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FPDFText_CountChars(IntPtr text_page);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint FPDFText_GetUnicode(IntPtr text_page, int index);

    [DllImport("pdfium", CallingConvention = CallingConvention.Cdecl)]
    private static extern nuint FPDFText_GetFontInfo(IntPtr text_page, int index, IntPtr buffer, nuint buflen, out int flags);
}
