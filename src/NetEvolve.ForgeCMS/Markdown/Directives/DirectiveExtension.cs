namespace NetEvolve.ForgeCMS.Markdown.Directives;

using Markdig;
using Markdig.Extensions.CustomContainers;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Microsoft.Extensions.Logging;

/// <summary>Adds the leaf parser and replaces Markdig's custom container renderer with <see cref="DirectiveRenderer"/>.</summary>
internal sealed class DirectiveExtension(DirectiveRegistry registry, ILogger logger) : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline) => pipeline.BlockParsers.Insert(0, new DirectiveLeafParser());

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
        if (renderer is HtmlRenderer html)
        {
            _ = html.ObjectRenderers.RemoveAll(r => r is HtmlCustomContainerRenderer);
            html.ObjectRenderers.Add(new DirectiveRenderer(registry, logger));
        }
    }
}
