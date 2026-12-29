using System.Globalization;
using Clickra.Core.Modules.Pdf.Translation.Model;
using Clickra.Core.Processors;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    private static TranslationPageDiagnostics Diagnostics(string sourceFile, int page)
    {
        // test_pdfs/ is git-ignored (large PDFs). On a fresh CI checkout the
        // repo root cannot even be located, so these layout assertions cannot
        // run: skip instead of failing so the gated job reports the
        // deterministic suite's true result.
        string root;
        try
        {
            root = RepoRoot().Value;
        }
        catch (InvalidOperationException)
        {
            throw new TestSkippedException("Could not locate Clickra repo root (test_pdfs/ fixtures are git-ignored).");
        }

        var path = Path.Combine(root, "test_pdfs", "source", sourceFile);
        if (!File.Exists(path))
        {
            throw new TestSkippedException($"Missing test PDF fixture: {path}");
        }
        return PdfTranslateProcessor.AnalyzePageParagraphDiagnostics(path, page);
    }

    /// <summary>Runs the real translation pipeline over a synthetic PDF built
    /// in-memory, so layout-classification tests no longer depend on the
    /// git-ignored test_pdfs/ fixtures. Returns the page-1 diagnostics.
    /// The temp file is deleted afterwards.</summary>
    private static TranslationPageDiagnostics DiagnosticsFromSynthetic(SyntheticGrayPage page)
    {
        EnsureFontResolver();
        string path = page.WriteTempPdf();
        try
        {
            return PdfTranslateProcessor.AnalyzePageParagraphDiagnostics(path, 1);
        }
        finally
        {
            try { File.Delete(path); } catch { /* best-effort */ }
        }
    }

    private static bool _fontResolverInstalled;

    private static void EnsureFontResolver()
    {
        // PdfSharp 6.x needs an IFontResolver to locate TrueType fonts; the
        // default resolver is unreliable across machines/CI. Use the same
        // resolver Core production code uses (Arial, DFKai-SB and friends),
        // so synthetic pages and layout tests agree on font availability.
        if (_fontResolverInstalled) return;
        GlobalFontSettings.FontResolver = new ClickraFontResolver();
        _fontResolverInstalled = true;
    }

    private static (PdfDocument Document, XGraphics Gfx) CreateTestDoc()
    {
        EnsureFontResolver();
        var document = new PdfDocument();
        var page = document.AddPage();
        page.Width = XUnit.FromPoint(612);
        page.Height = XUnit.FromPoint(792);
        var gfx = XGraphics.FromPdfPage(page);
        return (document, gfx);
    }

    private static List<PdfParagraph> MergeHyphenatedPair(
        string upperText, string lowerText,
        double upperFontSize = 9.5, double lowerFontSize = 8.0)
    {
        var upper = LayoutParagraph(upperText, x0: 108, y0: 150, x1: 504, y1: 180, fontSize: upperFontSize);
        var lower = LayoutParagraph(lowerText, x0: 108, y0: 137, x1: 295, y1: 144, fontSize: lowerFontSize);
        var paragraphs = new List<PdfParagraph> { upper, lower };
        PdfParagraphPostProcessor.MergeHyphenatedTechnicalLineFragments(
            paragraphs,
            PdfParagraphSemanticClassifier.IsHeadingParagraph,
            792);
        return paragraphs;
    }

    private static PdfParagraph MakeRawParagraph(
        string text,
        double x0 = 0, double y0 = 0, double x1 = 0, double y1 = 0,
        double fontSize = 10)
    {
        var p = new PdfParagraph
        {
            TextWithPlaceholders = text,
            X0 = x0, Y0 = y0, X1 = x1, Y1 = y1,
            AverageFontSize = fontSize,
            SourceVisualFontSize = fontSize
        };
        p.SetOriginalBounds(x0, y0, x1, y1);
        return p;
    }

    private static PdfParagraph MakeParagraph(
        string text,
        double x0 = 0, double y0 = 0, double x1 = 0, double y1 = 0,
        double fontSize = 10)
    {
        var p = MakeRawParagraph(text, x0, y0, x1, y1, fontSize);
        p.SourceLineHeight = fontSize;
        return p;
    }

    private static (FallbackTranslator Translator, RecordingTranslationEngine Primary, RecordingTranslationEngine Fallback)
        CreateRecordingFallbackTranslator(
            string? primaryFailOnMarker = null,
            bool fallbackDropLastBatch = false)
    {
        var primary = new RecordingTranslationEngine(PrimaryEngineName, primaryFailOnMarker);
        var fallback = new RecordingTranslationEngine(FallbackEngineName, dropLastBatchResult: fallbackDropLastBatch);
        return (new FallbackTranslator(primary, fallback), primary, fallback);
    }

    private static (FallbackTranslator Translator, UnchangedTranslationEngine Primary, RecordingTranslationEngine Fallback)
        CreateUnchangedFallbackTranslator()
    {
        var primary = new UnchangedTranslationEngine(PrimaryEngineName);
        var fallback = new RecordingTranslationEngine(FallbackEngineName);
        return (new FallbackTranslator(primary, fallback), primary, fallback);
    }

    private static void WithEnvVar(string name, string? value, Action action)
    {
        var old = Environment.GetEnvironmentVariable(name);
        try
        {
            Environment.SetEnvironmentVariable(name, value);
            action();
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, old);
        }
    }

    private static PdfParagraph UninitializedParagraph(string text, double width, double height)
    {
        var paragraph = (PdfParagraph)System.Runtime.CompilerServices.RuntimeHelpers
            .GetUninitializedObject(typeof(PdfParagraph));
        paragraph.TextWithPlaceholders = text;
        paragraph.X0 = 0;
        paragraph.Y0 = 0;
        paragraph.X1 = width;
        paragraph.Y1 = height;
        return paragraph;
    }

    private static PdfParagraph LayoutParagraph(
        string source,
        string translated = "",
        double x0 = 0,
        double y0 = 0,
        double x1 = 0,
        double y1 = 0,
        double fontSize = 10)
    {
        var paragraph = new PdfParagraph()
        {
            TextWithPlaceholders = source,
            TranslatedText = translated,
            X0 = x0,
            Y0 = y0,
            X1 = x1,
            Y1 = y1,
            AverageFontSize = fontSize,
            SourceVisualFontSize = fontSize,
            SourceLineHeight = fontSize,
            SemanticRole = PdfParagraphSemanticRole.Body
        };
        foreach (var (name, value) in new[]
        {
            (nameof(PdfParagraph.OriginalX0), x0),
            (nameof(PdfParagraph.OriginalY0), y0),
            (nameof(PdfParagraph.OriginalX1), x1),
            (nameof(PdfParagraph.OriginalY1), y1)
        })
        {
            typeof(PdfParagraph).GetProperty(name)?.SetValue(paragraph, value);
        }
        return paragraph;
    }

    private static void AssertParagraph(
        TranslationPageDiagnostics page,
        string text,
        Func<TranslationParagraphDiagnostics, bool> predicate)
    {
        var matches = page.Paragraphs
            .Where(p => p.Text.Contains(text, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.True(matches.Count > 0, $"Could not find paragraph containing '{text}' on page {page.PageNumber}.");
        Assert.True(matches.Any(predicate),
            $"Paragraph containing '{text}' did not satisfy predicate. Matches:\n" +
            string.Join("\n", matches.Select(Describe)));
    }

    /// <summary>Shared predicates for layout assertions; keep them here so the
    /// per-suite test files do not repeat the same lambda bodies.</summary>
    private static bool IsTableBypassed(TranslationParagraphDiagnostics p) =>
        p.IsTable && p.IsBypassed && !p.IsDiagram && !p.IsGrayPromptContent;

    private static bool IsPlainTranslatable(TranslationParagraphDiagnostics p) =>
        !p.IsTable && !p.IsBypassed && !p.IsDiagram && !p.IsGrayPromptContent;

    private static bool IsBodyProse(TranslationParagraphDiagnostics p) =>
        !p.IsBypassed && !p.IsCode && !p.IsDiagram && p.IsBodyProse;

    private static bool IsGrayPromptBypassed(TranslationParagraphDiagnostics p) =>
        p.IsGrayPromptContent && p.IsCode && p.IsBypassed && !p.IsDiagram && !p.IsTable;

    private static void AssertAllParagraphs(
        TranslationPageDiagnostics page,
        string text,
        Func<TranslationParagraphDiagnostics, bool> predicate)
    {
        var matches = page.Paragraphs
            .Where(p => p.Text.Contains(text, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.True(matches.Count > 0, $"Could not find paragraph containing '{text}' on page {page.PageNumber}.");
        Assert.True(matches.All(predicate),
            $"Not all paragraphs containing '{text}' satisfied predicate. Matches:\n" +
            string.Join("\n", matches.Select(Describe)));
    }

    private static PathInfo RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "test_pdfs", "source")) &&
                Directory.Exists(Path.Combine(dir.FullName, "src", "Clickra.Core")))
            {
                return new PathInfo(dir.FullName);
            }
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate Clickra repo root.");
    }

    internal static (int cleanedDirs, int cleanedFiles) CleanStaleArtifacts(string? currentTestDataDir = null)
    {
        int cleanedDirs = CleanStaleTestDataDirectories(currentTestDataDir);
        int cleanedFiles = 0;

        string? root = FindRepoRoot();
        if (root == null)
        {
            return (cleanedDirs, cleanedFiles);
        }

        cleanedFiles += DeleteMatchingFiles(root, "clickra-split-fail-*.pdf");
        cleanedFiles += DeleteMatchingFiles(root, "*_renderdbg.log");
        cleanedDirs += TryDeleteDirectory(Path.Combine(root, "tmp", "Diag")) ? 1 : 0;

        return (cleanedDirs, cleanedFiles);
    }

    private static int CleanStaleTestDataDirectories(string? currentTestDataDir)
    {
        string testDataRoot = GetTestDataRoot();
        try
        {
            Directory.CreateDirectory(testDataRoot);
            return Directory.GetDirectories(testDataRoot, "clickra-test-data-*")
                .Where(dir => currentTestDataDir == null ||
                    !string.Equals(dir, currentTestDataDir, StringComparison.OrdinalIgnoreCase))
                .Count(TryDeleteDirectory);
        }
        catch (IOException)
        {
            // Cleanup is best-effort; an inaccessible stale test directory must not fail the test run.
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            // Cleanup is best-effort; an inaccessible stale test directory must not fail the test run.
            return 0;
        }
    }

    private static int DeleteMatchingFiles(string root, string pattern)
    {
        try
        {
            return Directory.GetFiles(root, pattern).Count(TryDeleteFile);
        }
        catch (IOException)
        {
            // Cleanup is best-effort; inaccessible diagnostic artifacts may be left for the next run.
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            // Cleanup is best-effort; inaccessible diagnostic artifacts may be left for the next run.
            return 0;
        }
    }

    private static bool TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool TryDeleteDirectory(string path)
    {
        if (!Directory.Exists(path))
        {
            return false;
        }

        try
        {
            Directory.Delete(path, recursive: true);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Test artifacts are disposable and must not depend on the application's
    // LocalApplicationData directory or its packaged-execution redirection.
    internal static string GetTestDataRoot() =>
        Path.Combine(
            Path.GetTempPath(),
            "Clickra",
            "TestRuns");

    internal static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "ClickraShell", "ComMethods.cs")) &&
                Directory.Exists(Path.Combine(dir.FullName, "packaging", "msix")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }

    private static string Describe(TranslationParagraphDiagnostics p) =>
        $"  [{p.Index}] bypass={p.IsBypassed} table={p.IsTable} code={p.IsCode} " +
        $"diagram={p.IsDiagram} gray={p.IsGrayPromptContent} body={p.IsBodyProse} " +
        $"bbox=[{p.X0:F1},{p.Y0:F1},{p.X1:F1},{p.Y1:F1}] " +
        $"text='{Short(p.Text)}'";

    private static string Short(string value)
    {
        value = value.Replace("\r", " ").Replace("\n", " ").Trim();
        return value.Length <= 120 ? value : value[..120] + "...";
    }
}

sealed class PathInfo(string value)
{
    public static PathInfo operator /(PathInfo left, string right) =>
        new(Path.Combine(left.Value, right));

    public string Value { get; } = value;
    public override string ToString() => Value;
}

public enum TestCategory
{
    Functional,
    Guard
}

public enum TestFilterMode
{
    All,
    GuardsOnly,
    FunctionalOnly
}

sealed class TestRunner
{
    private readonly bool _requireFixtures;
    private readonly TestFilterMode _filterMode;
    private readonly string? _nameFilter;
    private readonly int _repeatCount;

    public TestRunner(bool requireFixtures = false, TestFilterMode filterMode = TestFilterMode.All, string? nameFilter = null, int repeatCount = 1)
    {
        _requireFixtures = requireFixtures;
        _filterMode = filterMode;
        _nameFilter = string.IsNullOrWhiteSpace(nameFilter) ? null : nameFilter.Trim();
        _repeatCount = Math.Max(1, repeatCount);
    }

    public TestFilterMode FilterMode => _filterMode;

    public int Passed => GuardPassed + FunctionalPassed;
    public int Failures => GuardFailures + FunctionalFailures;
    public int Skipped => GuardSkipped + FunctionalSkipped;

    public int GuardPassed { get; private set; }
    public int GuardFailures { get; private set; }
    public int GuardSkipped { get; private set; }

    public int FunctionalPassed { get; private set; }
    public int FunctionalFailures { get; private set; }
    public int FunctionalSkipped { get; private set; }

    public void RunGuard(string name, Action test) => Run(name, test, TestCategory.Guard);

    public void Run(string name, Action test) => Run(name, test, TestCategory.Functional);

    public void Run(string name, Action test, TestCategory category)
    {
        category = NormalizeCategory(name, category);
        if (!ShouldRun(category))
        {
            return;
        }
        if (_nameFilter is not null && !name.Contains(_nameFilter, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string tag = category == TestCategory.Guard ? " [GUARD]" : "";
        for (int iter = 0; iter < _repeatCount; iter++)
        {
            var savedCulture = CultureInfo.CurrentCulture;
            var savedUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

                test();
                RecordPassed(category);
                Console.WriteLine($"PASS{tag} {name}");
            }
            catch (TestSkippedException ex)
            {
                HandleSkipped(name, tag, category, ex);
            }
            catch (Exception ex)
            {
                RecordFailure(category);
                Console.WriteLine($"FAIL{tag} {name}");
                Console.WriteLine(ex.Message);
            }
            finally
            {
                CultureInfo.CurrentCulture = savedCulture;
                CultureInfo.CurrentUICulture = savedUiCulture;
            }
        }
    }

    private static TestCategory NormalizeCategory(string name, TestCategory category)
    {
        // Auto-detect guard if test name explicitly starts with "Localization guard:"
        return category == TestCategory.Functional &&
               name.StartsWith("Localization guard:", StringComparison.OrdinalIgnoreCase)
            ? TestCategory.Guard
            : category;
    }

    private bool ShouldRun(TestCategory category) =>
        _filterMode switch
        {
            TestFilterMode.GuardsOnly => category == TestCategory.Guard,
            TestFilterMode.FunctionalOnly => category == TestCategory.Functional,
            _ => true
        };

    private void HandleSkipped(string name, string tag, TestCategory category, TestSkippedException ex)
    {
        // --require-fixtures turns missing fixtures into failures so a
        // fixture-expecting gate fails loudly (see Program.cs).
        if (_requireFixtures)
        {
            RecordFailure(category);
            Console.WriteLine($"FAIL{tag} {name}");
        }
        else
        {
            RecordSkipped(category);
            Console.WriteLine($"SKIP{tag} {name}");
        }

        Console.WriteLine(ex.Message);
    }

    private void RecordPassed(TestCategory category)
    {
        if (category == TestCategory.Guard)
        {
            GuardPassed++;
        }
        else
        {
            FunctionalPassed++;
        }
    }

    private void RecordFailure(TestCategory category)
    {
        if (category == TestCategory.Guard)
        {
            GuardFailures++;
        }
        else
        {
            FunctionalFailures++;
        }
    }

    private void RecordSkipped(TestCategory category)
    {
        if (category == TestCategory.Guard)
        {
            GuardSkipped++;
        }
        else
        {
            FunctionalSkipped++;
        }
    }

    public void PrintSummary()
    {
        Console.WriteLine($"SUMMARY: {Passed} passed, {Failures} failed, {Skipped} skipped");
        if (_filterMode == TestFilterMode.All)
        {
            Console.WriteLine($"  Guards:     {GuardPassed} passed, {GuardFailures} failed, {GuardSkipped} skipped");
            Console.WriteLine($"  Functional: {FunctionalPassed} passed, {FunctionalFailures} failed, {FunctionalSkipped} skipped");
        }
        else if (_filterMode == TestFilterMode.GuardsOnly)
        {
            Console.WriteLine($"  Guards:     {GuardPassed} passed, {GuardFailures} failed, {GuardSkipped} skipped");
        }
        else if (_filterMode == TestFilterMode.FunctionalOnly)
        {
            Console.WriteLine($"  Functional: {FunctionalPassed} passed, {FunctionalFailures} failed, {FunctionalSkipped} skipped");
        }

        if (Failures > 0)
        {
            Console.WriteLine($"FAILURES: {GuardFailures} guard failure(s), {FunctionalFailures} functional failure(s).");
        }
    }
}

/// <summary>Thrown when a test cannot run because its git-ignored PDF fixture
/// is absent (e.g. a fresh CI checkout). Counted as skipped, not failed.</summary>
public sealed class TestSkippedException(string message) : Exception(message);

static class Assert
{
    public static void True(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    public static void False(bool condition, string message)
    {
        if (condition)
            throw new InvalidOperationException(message);
    }

    public static void Equal(string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
    }

    public static void Equal(long expected, long actual)
    {
        if (expected != actual)
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    public static T Throws<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T ex)
        {
            return ex;
        }

        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}

/// <summary>Builds a one-page PDF whose layout reproduces the vector
/// features the classifier relies on: gray-filled prompt boxes (with a
/// heading line plus instruction lines inside), optional standalone
/// heading/instruction text outside any box, and optional body prose.
/// The geometry is synthetic, so the tests run without the git-ignored
/// test_pdfs/ fixtures and reproduce on any developer machine.</summary>
sealed class SyntheticGrayPage
{
    private readonly List<GrayBox> _boxes = new();
    private readonly List<(double Y, string Text)> _outside = new();
    private readonly List<(double Y, string Text)> _headings = new();
    private readonly List<TableGrid> _tables = new();
    private readonly List<FigureFrame> _figures = new();

    public SyntheticGrayPage AddBox(double x, double y, double width, double height, string heading, params string[] lines)
    {
        _boxes.Add(new GrayBox(x, y, width, height, heading, lines));
        return this;
    }

    /// <summary>Adds a table grid: cells are laid out in <paramref name="rows"/>
    /// rows of <paramref name="cols"/> columns, with the given column X
    /// offsets (relative to <paramref name="x"/>) and a fixed row height.
    /// Grid lines are drawn as thin rectangles so the geometry reads as a
    /// ruled table.</summary>
    public SyntheticGrayPage AddTable(
        double x,
        double y,
        double[] colXOffsets,
        double rowHeight,
        string[][] cells)
    {
        _tables.Add(new TableGrid(x, y, colXOffsets, rowHeight, cells));
        return this;
    }

    /// <summary>Adds a text line outside any gray box (e.g. body prose that
    /// must stay translatable, or a standalone heading).</summary>
    public SyntheticGrayPage AddOutsideText(double y, string text)
    {
        _outside.Add((y, text));
        return this;
    }

    /// <summary>Adds a bold heading line (larger font) outside any box, so
    /// section-heading classifiers (REFERENCES, TABLE II, ...) see the
    /// geometry they require.</summary>
    public SyntheticGrayPage AddHeading(double y, string text)
    {
        _headings.Add((y, text));
        return this;
    }

    /// <summary>Adds a workflow-figure frame: an outer vector rectangle with
    /// short internal labels, mimicking a figure whose content must stay
    /// inside the original diagram.</summary>
    public SyntheticGrayPage AddFigureFrame(double x, double y, double width, double height, string[] labels)
    {
        _figures.Add(new FigureFrame(x, y, width, height, labels));
        return this;
    }

    /// <summary>Writes the page to a unique temp file and returns its path.</summary>
    public string WriteTempPdf()
    {
        string path = Path.Combine(Path.GetTempPath(), $"clickra-synth-{Guid.NewGuid():N}.pdf");
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(612);
        page.Height = XUnit.FromPoint(792);
        using var gfx = XGraphics.FromPdfPage(page);

        foreach (var box in _boxes)
        {
            gfx.DrawRectangle(
                new XSolidBrush(XColor.FromArgb(230, 230, 230)),
                new XRect(box.X, box.Y, box.Width, box.Height));

            double cursor = box.Y + 10;
            DrawText(gfx, box.X + 8, cursor, box.Heading, bold: true);
            cursor += 26;
            foreach (string line in box.Lines)
            {
                DrawText(gfx, box.X + 8, cursor, line, bold: false);
                cursor += 26;
            }
        }

        foreach (var (y, text) in _outside)
        {
            DrawText(gfx, 72, y, text, bold: false);
        }

        foreach (var (y, text) in _headings)
        {
            DrawText(gfx, 72, y, text, bold: true, fontSize: 12);
        }

        foreach (var table in _tables)
        {
            DrawTable(gfx, table);
        }

        foreach (var figure in _figures)
        {
            DrawFigureFrame(gfx, figure);
        }

        doc.Save(path);
        return path;
    }

    private static void DrawFigureFrame(XGraphics gfx, FigureFrame figure)
    {
        gfx.DrawRectangle(
            new XPen(XColors.Black, 1),
            new XRect(figure.X, figure.Y, figure.Width, figure.Height));
        double cursor = figure.Y + 12;
        foreach (string label in figure.Labels)
        {
            DrawText(gfx, figure.X + 16, cursor, label, bold: false);
            cursor += 26;
        }
    }

    private static void DrawTable(XGraphics gfx, TableGrid table)
    {
        // No vector rectangles: real academic tables are often borderless,
        // and drawing boxes here would be picked up by the diagram detector
        // instead of the table classifier. Just lay out the cell text in
        // aligned columns.
        for (int row = 0; row < table.Cells.Length; row++)
        {
            for (int col = 0; col < table.Cells[row].Length; col++)
            {
                double cellX = table.X + table.ColXOffsets[col];
                double cellY = table.Y + row * table.RowHeight;
                DrawText(gfx, cellX, cellY + 3, table.Cells[row][col], bold: false);
            }
        }
    }

    private static void DrawText(XGraphics gfx, double x, double y, string text, bool bold, double fontSize = 10)
    {
        var font = new XFont("Arial", fontSize, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);
        gfx.DrawString(text, font, XBrushes.Black, new XRect(x, y, 400, 24), XStringFormats.TopLeft);
    }

    private sealed record GrayBox(double X, double Y, double Width, double Height, string Heading, string[] Lines);

    private sealed record TableGrid(
        double X,
        double Y,
        double[] ColXOffsets,
        double RowHeight,
        string[][] Cells);

    private sealed record FigureFrame(double X, double Y, double Width, double Height, string[] Labels);
}
