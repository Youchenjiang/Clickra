using Markdig;
using Markdig.Extensions.ListExtras;
using Markdig.Syntax;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>The Markdown that Clickra reads. Every conversion from and to Markdown uses this one definition.</summary>
internal static class MarkdownSyntax
{
    private static readonly MarkdownPipeline Pipeline = CreatePipeline();

    public static MarkdownDocument Parse(string markdown) => Markdig.Markdown.Parse(markdown, Pipeline);

    /// <summary>
    /// Leaves out lettered lists ("a.", "A."), which common Markdown does not have: they would drop the initial
    /// from a reference such as "1. A. Author".
    /// </summary>
    private static MarkdownPipeline CreatePipeline()
    {
        MarkdownPipelineBuilder builder = new MarkdownPipelineBuilder().UseAdvancedExtensions().UseYamlFrontMatter();
        builder.Extensions.RemoveAll(extension => extension is ListExtraExtension);
        builder.Extensions.Add(new MarkdownAttributeSyntax());
        return builder.Build();
    }
}
