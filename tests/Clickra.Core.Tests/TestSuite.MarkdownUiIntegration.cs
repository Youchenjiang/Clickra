using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Clickra.Core.Processors;

namespace Clickra.Core.Tests;

static partial class TestSuite
{
    public static void RegisterMarkdownUiIntegrationTests(TestRunner runner)
    {
        runner.Run("Convert registry: default command routing resolves file types without guessing mixed batches", TestDefaultCommandRouting);
        runner.RunGuard("Shell Markdown commands: menu keys, arguments, and icons remain aligned", TestMarkdownShellMenuContract);
    }

    private static string MarkdownSource(string relative)
    {
        string root = FindRepoRoot() ?? throw new TestSkippedException(RepoRootNotFoundMessage);
        return File.ReadAllText(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static void RequireInOrder(string source, params string[] tokens)
    {
        int index = 0;
        foreach (string token in tokens)
        {
            int next = source.IndexOf(token, index, StringComparison.Ordinal);
            Assert.True(next >= index, $"Expected ordered operation '{token}'.");
            index = next + token.Length;
        }
    }

    private static void TestDefaultCommandRouting()
    {
        Assert.Equal("compress-pdf", ConvertCommandRegistry.GetDefaultCommandForFiles(new[] { "a.pdf" }) ?? "");
        Assert.Equal("merge-pdf", ConvertCommandRegistry.GetDefaultCommandForFiles(new[] { "a.pdf", "b.pdf" }) ?? "");
        Assert.Equal("md2pdf", ConvertCommandRegistry.GetDefaultCommandForFiles(new[] { "notes.md" }) ?? "");
        Assert.Equal("img2pdf", ConvertCommandRegistry.GetDefaultCommandForFiles(new[] { "photo.heic" }) ?? "");
        Assert.Equal("img-merge", ConvertCommandRegistry.GetDefaultCommandForFiles(new[] { "a.png", "b.webp" }) ?? "");
        Assert.True(ConvertCommandRegistry.GetDefaultCommandForFiles(new[] { "a.pdf", "b.png" }) is null,
            "Mixed file types must not guess a default command.");
    }

    private static void TestMarkdownShellMenuContract()
    {
        string shell = MarkdownSource("src/ClickraShell/ComMethods.cs");
        Match keys = Regex.Match(shell, @"MenuKeys\s*=\s*\{(?<items>[^}]+)\}", RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        Match commands = Regex.Match(shell, @"SubArgs\s*=\s*\{(?<items>[^}]+)\}", RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        Match icons = Regex.Match(shell, @"IconFiles\s*=\s*\{(?<items>[^}]+)\}", RegexOptions.Singleline, TimeSpan.FromSeconds(1));
        Assert.True(keys.Success && commands.Success && icons.Success, "Shell metadata arrays must exist.");
        static string[] Items(Match match) => Regex.Matches(match.Groups["items"].Value, "\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(1))
            .Select(item => item.Groups[1].Value).ToArray();
        string[] keyItems = Items(keys);
        string[] commandItems = Items(commands);
        string[] iconItems = Items(icons);
        Assert.Equal(commandItems.Length, keyItems.Length);
        Assert.Equal(commandItems.Length, iconItems.Length);
        foreach (var (command, key, icon) in new[] { ("md2pdf", "Menu_Md2Pdf", "menu-md2pdf.ico"), ("md2word", "Menu_Md2Word", "menu-md2word.ico") })
        {
            int index = Array.IndexOf(commandItems, command);
            Assert.True(index >= 0, $"Explorer must expose {command}.");
            Assert.Equal(key, keyItems[index]);
            Assert.Equal(icon, iconItems[index]);
        }
        RequireInOrder(shell, "StringBuilder sb = new StringBuilder();", "sb.Append(SubArgs[idx]);", "var files = GetFiles(psi);", "foreach (var f in files)");
        Assert.True(shell.Contains("sb.Append(\" \\\"\").Append(f).Append(\"\\\"\");", StringComparison.Ordinal),
            "Explorer must quote each selected file path when forwarding a Markdown command.");
    }
}
