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

    /// <summary>What one measurement collects across all content streams.</summary>
    private sealed class WalkResults
    {
        public Dictionary<PdfObjectID, DrawnSize> Sizes { get; } = new();

        /// <summary>Forms being walked right now, so a form that draws itself is not followed forever.</summary>
        public HashSet<PdfObjectID> ActiveForms { get; } = new();
    }

    /// <summary>Graphics state of the content stream being walked.</summary>
    private sealed class StreamScope(PdfDictionary? xobjects, Matrix2D ctm, int depth)
    {
        public PdfDictionary? XObjects { get; } = xobjects;
        public Matrix2D Ctm { get; set; } = ctm;
        public int Depth { get; } = depth;
        public Stack<Matrix2D> SavedMatrices { get; } = new();
        public List<string> Operands { get; } = new(8);
    }

    public static Dictionary<PdfObjectID, DrawnSize> MeasureDrawnSizes(PdfDocument document)
    {
        var results = new WalkResults();
        foreach (PdfPage page in document.Pages)
        {
            byte[] content = ReadPageContentBytes(page);
            if (content.Length == 0)
                continue;

            PdfDictionary? resources = page.Elements.GetDictionary("/Resources");
            WalkContentStream(content, resources, Matrix2D.Identity, depth: 0, results);
        }
        return results.Sizes;
    }

    private static byte[] ReadPageContentBytes(PdfPage page)
    {
        if (page.Contents.Elements.Count == 0)
            return Array.Empty<byte>();

        using var ms = new MemoryStream();
        for (int i = 0; i < page.Contents.Elements.Count; i++)
        {
            PdfItem item = page.Contents.Elements[i];
            if (item is PdfReference r) item = r.Value;
            if (item is PdfDictionary { Stream: not null } dict)
                AppendDecodedStream(ms, dict.Stream);
        }
        return ms.ToArray();
    }

    private static void AppendDecodedStream(MemoryStream output, PdfDictionary.PdfStream stream)
    {
        try
        {
            byte[] decoded = stream.UnfilteredValue;
            if (decoded.Length == 0)
                return;
            if (output.Length > 0) output.WriteByte((byte)' ');
            output.Write(decoded, 0, decoded.Length);
        }
        catch { /* Skip unreadable content stream */ }
    }

    private static void WalkContentStream(
        byte[] bytes, PdfDictionary? resources, Matrix2D ctm, int depth, WalkResults results)
    {
        if (depth > 16 || bytes.Length == 0)
            return;

        var scope = new StreamScope(resources?.Elements.GetDictionary("/XObject"), ctm, depth);
        int i = 0;
        while (i < bytes.Length)
        {
            SkipWhitespaceAndComments(bytes, ref i);
            if (i >= bytes.Length)
                break;

            if (IsDelimiter(bytes[i]))
                ReadDelimitedOperand(bytes, ref i, scope.Operands);
            else
                HandleToken(ReadRegularToken(bytes, ref i), scope, results);
        }
    }

    /// <summary>Reads a string, dictionary, array or name operand; any other delimiter is stepped over.</summary>
    private static void ReadDelimitedOperand(byte[] bytes, ref int i, List<string> operands)
    {
        switch (bytes[i])
        {
            case (byte)'(':
                SkipLiteralString(bytes, ref i);
                operands.Add("(str)");
                break;
            case (byte)'<':
                if (i + 1 < bytes.Length && bytes[i + 1] == (byte)'<')
                    SkipDictionary(bytes, ref i);
                else
                    SkipHexString(bytes, ref i);
                operands.Add("<hex>");
                break;
            case (byte)'[':
                SkipArray(bytes, ref i);
                operands.Add("[arr]");
                break;
            case (byte)'/':
                operands.Add(ReadName(bytes, ref i));
                break;
            default:
                i++;
                break;
        }
    }

    private static void HandleToken(string token, StreamScope scope, WalkResults results)
    {
        if (IsOperator(token))
        {
            HandleOperator(token, scope, results);
            scope.Operands.Clear();
            return;
        }

        if (scope.Operands.Count > 16)
            scope.Operands.RemoveAt(0);
        scope.Operands.Add(token);
    }

    private static void HandleOperator(string op, StreamScope scope, WalkResults results)
    {
        switch (op)
        {
            case "q":
                if (scope.SavedMatrices.Count < 128)
                    scope.SavedMatrices.Push(scope.Ctm);
                break;
            case "Q":
                if (scope.SavedMatrices.Count > 0)
                    scope.Ctm = scope.SavedMatrices.Pop();
                break;
            case "cm":
                if (TryReadMatrixOperands(scope.Operands, out Matrix2D matrix))
                    scope.Ctm = scope.Ctm.Multiply(matrix);
                break;
            case "Do":
                DrawXObject(scope, results);
                break;
            default:
                // Other PDF content operators do not alter CTM or draw XObjects.
                return;
        }
    }

    private static bool TryReadMatrixOperands(List<string> operands, out Matrix2D matrix)
    {
        matrix = Matrix2D.Identity;
        if (operands.Count < 6)
            return false;

        Span<double> values = stackalloc double[6];
        for (int k = 0; k < values.Length; k++)
        {
            if (!TryParseDouble(operands[operands.Count - 6 + k], out values[k]))
                return false;
        }

        matrix = new Matrix2D(values[0], values[1], values[2], values[3], values[4], values[5]);
        return true;
    }

    private static void DrawXObject(StreamScope scope, WalkResults results)
    {
        if (scope.XObjects == null || scope.Operands.Count == 0)
            return;

        string name = scope.Operands[^1];
        if (!name.StartsWith('/')
            || scope.XObjects.Elements[name] is not PdfReference { Value: PdfDictionary xobject } reference)
        {
            return;
        }

        string subtype = xobject.Elements.GetName("/Subtype");
        if (subtype == "/Image")
            RecordDrawnImage(reference.ObjectID, scope.Ctm, results.Sizes);
        else if (subtype == "/Form")
            WalkForm(reference.ObjectID, xobject, scope, results);
    }

    private static void RecordDrawnImage(PdfObjectID oid, Matrix2D ctm, Dictionary<PdfObjectID, DrawnSize> sizes)
    {
        double wPt = Math.Sqrt(ctm.A * ctm.A + ctm.B * ctm.B);
        double hPt = Math.Sqrt(ctm.C * ctm.C + ctm.D * ctm.D);
        if (wPt > 0 && hPt > 0)
        {
            sizes[oid] = sizes.TryGetValue(oid, out DrawnSize prev)
                ? new DrawnSize(Math.Max(prev.WidthPt, wPt), Math.Max(prev.HeightPt, hPt))
                : new DrawnSize(wPt, hPt);
        }
    }

    private static void WalkForm(PdfObjectID oid, PdfDictionary form, StreamScope scope, WalkResults results)
    {
        if (form.Stream == null || !results.ActiveForms.Add(oid))
            return;

        try
        {
            byte[] formBytes = form.Stream.UnfilteredValue;
            PdfDictionary? formResources = form.Elements.GetDictionary("/Resources") ?? scope.XObjects;
            WalkContentStream(
                formBytes, formResources, scope.Ctm.Multiply(ReadFormMatrix(form)), scope.Depth + 1, results);
        }
        catch { /* Skip unreadable Form XObject */ }
        finally
        {
            results.ActiveForms.Remove(oid);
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
