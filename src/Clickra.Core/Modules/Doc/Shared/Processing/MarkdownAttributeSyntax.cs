using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.GenericAttributes;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;

namespace Clickra.Core.Modules.Doc.Shared.Processing;

/// <summary>
/// Takes braces for attributes only when they look like some, as in {#id .name width=50%}. Any other word in braces,
/// such as {count}, is text and would be lost.
/// </summary>
internal sealed class MarkdownAttributeSyntax : IMarkdownExtension
{
    private static readonly Regex Attributes = new(
        @"\G\{\s*(?:[#.][^\s{}]|[^\s{}=]+=)",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        pipeline.InlineParsers.Replace<GenericAttributesParser>(new AttributeParser());
        foreach (IAttributesParseable parser in pipeline.BlockParsers.OfType<IAttributesParseable>())
        {
            if (parser.TryParseAttributes is not { } parse) continue;
            parser.TryParseAttributes = (BlockProcessor processor, ref StringSlice line, Markdig.Syntax.IBlock block) => // skipcq: CS-R1138 — Markdig fixes the parameter order.
                line.IndexOf('{') is >= 0 and var start && Attributes.IsMatch(line.Text, start) && parse(processor, ref line, block);
        }
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        // Changes only what is read.
    }

    private sealed class AttributeParser : GenericAttributesParser
    {
        public override bool Match(InlineProcessor processor, ref StringSlice slice) =>
            Attributes.IsMatch(slice.Text, slice.Start) && base.Match(processor, ref slice);
    }
}
