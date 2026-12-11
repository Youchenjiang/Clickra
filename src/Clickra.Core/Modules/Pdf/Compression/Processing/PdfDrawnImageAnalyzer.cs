using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace Clickra.Core.Modules.Pdf.Compression.Processing;

/// <summary>
/// Computes the maximum drawn size (in PDF points) of each Image XObject by tracking
/// the graphics state CTM across page content streams and nested Form XObjects.
/// </summary>
internal static class PdfDrawnImageAnalyzer
{
    public readonly record struct DrawnSize(double WidthPt, double HeightPt);

    private readonly record struct Matrix2D(double A, double B, double C, double D, double E, double F)
    {
        public static Matrix2D Identity => new(1, 0, 0, 1, 0, 0);

        public Matrix2D Multiply(Matrix2D m) => new(
            m.A * A + m.B * C,
            m.A * B + m.B * D,
            m.C * A + m.D * C,
            m.C * B + m.D * D,
            m.E * A + m.F * C + E,
            m.E * B + m.F * D + F);
    }

    public static Dictionary<PdfObjectID, DrawnSize> MeasureDrawnSizes(PdfDocument document)
    {
        var result = new Dictionary<PdfObjectID, DrawnSize>();
        foreach (PdfPage page in document.Pages)
        {
            byte[] content = ReadPageContentBytes(page);
            if (content.Length == 0)
                continue;

            PdfDictionary? resources = page.Elements.GetDictionary("/Resources");
            var stack = new Stack<Matrix2D>();
            var activeForms = new HashSet<PdfObjectID>();
            WalkContentStream(content, resources, Matrix2D.Identity, stack, activeForms, result, depth: 0);
        }
        return result;
    }

    private static byte[] ReadPageContentBytes(PdfPage page)
    {
        if (page.Contents.Elements.Count == 0)
            return Array.Empty<byte>();

        using var ms = new MemoryStream();
        for (int i = 0; i < page.Contents.Elements.Count; i++)
        {
            PdfItem item = page.Contents.Elements[i];
            if (item is PdfReference r) item = r.Value!;
            if (item is PdfDictionary { Stream: not null } dict)
            {
                try
                {
                    byte[] decoded = dict.Stream.UnfilteredValue;
                    if (decoded.Length > 0)
                    {
                        if (ms.Length > 0) ms.WriteByte((byte)' ');
                        ms.Write(decoded, 0, decoded.Length);
                    }
                }
                catch { /* Skip unreadable content stream */ }
            }
        }
        return ms.ToArray();
    }

    private static void WalkContentStream(
        byte[] bytes,
        PdfDictionary? resources,
        Matrix2D ctm,
        Stack<Matrix2D> stack,
        HashSet<PdfObjectID> activeForms,
        Dictionary<PdfObjectID, DrawnSize> result,
        int depth)
    {
        if (depth > 16 || bytes.Length == 0)
            return;

        PdfDictionary? xobjects = resources?.Elements.GetDictionary("/XObject");
        var operands = new List<string>(8);
        int i = 0;

        while (i < bytes.Length)
        {
            SkipWhitespaceAndComments(bytes, ref i);
            if (i >= bytes.Length)
                break;

            byte b = bytes[i];
            if (b == (byte)'(')
            {
                SkipLiteralString(bytes, ref i);
                operands.Add("(str)");
                continue;
            }
            if (b == (byte)'<')
            {
                if (i + 1 < bytes.Length && bytes[i + 1] == (byte)'<')
                    SkipDictionary(bytes, ref i);
                else
                    SkipHexString(bytes, ref i);
                operands.Add("<hex>");
                continue;
            }
            if (b == (byte)'[')
            {
                SkipArray(bytes, ref i);
                operands.Add("[arr]");
                continue;
            }
            if (b == (byte)'/' )
            {
                operands.Add(ReadName(bytes, ref i));
                continue;
            }
            if (IsDelimiter(b))
            {
                i++;
                continue;
            }

            string token = ReadRegularToken(bytes, ref i);
            if (token.Length == 0)
                continue;

            if (IsOperator(token))
            {
                HandleOperator(token, operands, stack, xobjects, activeForms, result, depth, ref ctm);
                operands.Clear();
            }
            else
            {
                if (operands.Count > 16)
                    operands.RemoveAt(0);
                operands.Add(token);
            }
        }
    }

    private static void HandleOperator(
        string op,
        List<string> operands,
        Stack<Matrix2D> stack,
        PdfDictionary? xobjects,
        HashSet<PdfObjectID> activeForms,
        Dictionary<PdfObjectID, DrawnSize> result,
        int depth,
        ref Matrix2D ctm)
    {
        switch (op)
        {
            case "q":
                if (stack.Count < 128)
                    stack.Push(ctm);
                break;
            case "Q":
                if (stack.Count > 0)
                    ctm = stack.Pop();
                break;
            case "cm" when operands.Count >= 6:
            {
                int n = operands.Count;
                if (TryParseDouble(operands[n - 6], out double a)
                    && TryParseDouble(operands[n - 5], out double b)
                    && TryParseDouble(operands[n - 4], out double c)
                    && TryParseDouble(operands[n - 3], out double d)
                    && TryParseDouble(operands[n - 2], out double e)
                    && TryParseDouble(operands[n - 1], out double f))
                {
                    ctm = ctm.Multiply(new Matrix2D(a, b, c, d, e, f));
                }
                break;
            }
            case "Do" when operands.Count >= 1 && xobjects != null:
            {
                string name = operands[^1];
                if (!name.StartsWith('/'))
                    break;
                if (xobjects.Elements[name] is not PdfReference xRef || xRef.Value is not PdfDictionary xDict)
                    break;

                string subtype = xDict.Elements.GetName("/Subtype");
                if (subtype == "/Image")
                {
                    double wPt = Math.Sqrt(ctm.A * ctm.A + ctm.B * ctm.B);
                    double hPt = Math.Sqrt(ctm.C * ctm.C + ctm.D * ctm.D);
                    if (wPt > 0 && hPt > 0)
                    {
                        PdfObjectID oid = xRef.ObjectID;
                        result[oid] = result.TryGetValue(oid, out DrawnSize prev)
                            ? new DrawnSize(Math.Max(prev.WidthPt, wPt), Math.Max(prev.HeightPt, hPt))
                            : new DrawnSize(wPt, hPt);
                    }
                }
                else if (subtype == "/Form" && xDict.Stream != null && activeForms.Add(xRef.ObjectID))
                {
                    try
                    {
                        byte[] formBytes = xDict.Stream.UnfilteredValue;
                        Matrix2D formMatrix = ReadFormMatrix(xDict);
                        PdfDictionary? formRes = xDict.Elements.GetDictionary("/Resources") ?? xobjects;
                        var formStack = new Stack<Matrix2D>();
                        WalkContentStream(formBytes, formRes, ctm.Multiply(formMatrix), formStack, activeForms, result, depth + 1);
                    }
                    catch { /* Skip unreadable Form XObject */ }
                    finally
                    {
                        activeForms.Remove(xRef.ObjectID);
                    }
                }
                break;
            }
            default:
                // Other PDF content operators do not alter CTM or draw XObjects.
                return;
        }
    }

    private static Matrix2D ReadFormMatrix(PdfDictionary formDict)
    {
        if (formDict.Elements["/Matrix"] is not PdfArray arr || arr.Elements.Count < 6)
            return Matrix2D.Identity;
        if (TryGetReal(arr.Elements[0], out double a)
            && TryGetReal(arr.Elements[1], out double b)
            && TryGetReal(arr.Elements[2], out double c)
            && TryGetReal(arr.Elements[3], out double d)
            && TryGetReal(arr.Elements[4], out double e)
            && TryGetReal(arr.Elements[5], out double f))
        {
            return new Matrix2D(a, b, c, d, e, f);
        }
        return Matrix2D.Identity;
    }

    private static bool TryGetReal(PdfItem? item, out double value)
    {
        value = 0;
        if (item is PdfReal r) { value = r.Value; return true; }
        if (item is PdfInteger i) { value = i.Value; return true; }
        return false;
    }

    private static bool TryParseDouble(string s, out double value) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static bool IsOperator(string token) =>
        token == "q" || token == "Q" || token == "cm" || token == "Do"
        || (char.IsLetter(token[0]) && token != "true" && token != "false" && token != "null");

    private static void SkipWhitespaceAndComments(byte[] bytes, ref int i)
    {
        while (i < bytes.Length)
        {
            byte b = bytes[i];
            if (IsWhiteSpace(b))
            {
                i++;
                continue;
            }
            if (b == (byte)'%')
            {
                while (i < bytes.Length && bytes[i] != (byte)'\n' && bytes[i] != (byte)'\r')
                    i++;
                continue;
            }
            break;
        }
    }

    private static void SkipLiteralString(byte[] bytes, ref int i)
    {
        int depth = 0;
        bool escaped = false;
        while (i < bytes.Length)
        {
            byte c = bytes[i++];
            if (escaped) { escaped = false; continue; }
            if (c == (byte)'\\') { escaped = true; continue; }
            if (c == (byte)'(') depth++;
            else if (c == (byte)')' && --depth <= 0) break;
        }
    }

    private static void SkipHexString(byte[] bytes, ref int i)
    {
        i++; // '<'
        while (i < bytes.Length && bytes[i] != (byte)'>')
            i++;
        if (i < bytes.Length) i++;
    }

    private static void SkipDictionary(byte[] bytes, ref int i)
    {
        int depth = 0;
        while (i < bytes.Length)
        {
            if (bytes[i] == (byte)'(') { SkipLiteralString(bytes, ref i); continue; }
            if (i + 1 < bytes.Length && bytes[i] == (byte)'<' && bytes[i + 1] == (byte)'<')
            {
                depth++; i += 2; continue;
            }
            if (i + 1 < bytes.Length && bytes[i] == (byte)'>' && bytes[i + 1] == (byte)'>')
            {
                depth--; i += 2;
                if (depth <= 0) break;
                continue;
            }
            i++;
        }
    }

    private static void SkipArray(byte[] bytes, ref int i)
    {
        int depth = 0;
        while (i < bytes.Length)
        {
            if (bytes[i] == (byte)'(') { SkipLiteralString(bytes, ref i); continue; }
            if (bytes[i] == (byte)'[') depth++;
            else if (bytes[i] == (byte)']' && --depth <= 0) { i++; break; }
            i++;
        }
    }

    private static string ReadName(byte[] bytes, ref int i)
    {
        int start = i++;
        while (i < bytes.Length && !IsWhiteSpace(bytes[i]) && !IsDelimiter(bytes[i]))
            i++;
        return Encoding.ASCII.GetString(bytes, start, i - start);
    }

    private static string ReadRegularToken(byte[] bytes, ref int i)
    {
        int start = i;
        while (i < bytes.Length && !IsWhiteSpace(bytes[i]) && !IsDelimiter(bytes[i]))
            i++;
        return Encoding.ASCII.GetString(bytes, start, i - start);
    }

    private static bool IsWhiteSpace(byte value) =>
        value == 0 || value == 9 || value == 10 || value == 12 || value == 13 || value == 32;

    private static bool IsDelimiter(byte value) =>
        value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>'
            or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}'
            or (byte)'/' or (byte)'%';
}
