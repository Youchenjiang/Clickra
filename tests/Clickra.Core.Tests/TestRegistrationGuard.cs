using System.Text.RegularExpressions;

namespace Clickra.Tests.Shared;

internal static class TestRegistrationGuard
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    private static readonly Regex BlockCommentRegex = new(@"/\*.*?\*/", RegexOptions.Singleline, RegexTimeout);
    private static readonly Regex LineCommentRegex = new(@"//[^\r\n]*", RegexOptions.None, RegexTimeout);
    private static readonly Regex StringLiteralRegex = new(@"""(?:\\.|[^""\\])*""", RegexOptions.None, RegexTimeout);
    private static readonly Regex RegisterDefRegex = new(
        @"\bvoid\s+(Register\w+)\s*\(\s*TestRunner\b",
        RegexOptions.None,
        RegexTimeout);

    public static void AssertAllRegisterMethodsInvoked(string testProjectRelativePath)
    {
        string testDir = FindTestDirectory(testProjectRelativePath)
            ?? throw new InvalidOperationException($"Test source directory not found: {testProjectRelativePath}");

        var strippedFiles = Directory.EnumerateFiles(testDir, "*.cs", SearchOption.TopDirectoryOnly)
            .Select(File.ReadAllText)
            .Select(StripCommentsAndStrings)
            .ToList();

        string combinedSource = string.Join("\n", strippedFiles);
        var definedMethods = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in RegisterDefRegex.Matches(combinedSource))
        {
            definedMethods.Add(m.Groups[1].Value);
        }

        if (definedMethods.Count == 0)
        {
            throw new InvalidOperationException($"No Register*(TestRunner) methods found in {testDir}");
        }

        var uncalled = new List<string>();
        foreach (string name in definedMethods)
        {
            var callRegex = new Regex($@"\b{Regex.Escape(name)}\s*\(", RegexOptions.None, RegexTimeout);
            int totalMatches = callRegex.Matches(combinedSource).Count;
            if (totalMatches < 2)
            {
                uncalled.Add(name);
            }
        }

        if (uncalled.Count > 0)
        {
            throw new InvalidOperationException($"Uncalled TestSuite Register* methods: {string.Join(", ", uncalled)}");
        }
    }

    private static string StripCommentsAndStrings(string source)
    {
        string noBlock = BlockCommentRegex.Replace(source, " ");
        string noLine = LineCommentRegex.Replace(noBlock, " ");
        return StringLiteralRegex.Replace(noLine, "\"\"");
    }

    private static string? FindTestDirectory(string relativePath)
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, relativePath);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        return null;
    }
}
