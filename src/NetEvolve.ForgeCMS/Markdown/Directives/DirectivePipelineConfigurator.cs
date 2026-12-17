namespace NetEvolve.ForgeCMS.Markdown.Directives;

using Markdig;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

/// <summary>Plugs the directive syntax into the single Markdown pipeline.</summary>
internal sealed class DirectivePipelineConfigurator(
    DirectiveRegistry registry,
    ILogger<DirectivePipelineConfigurator> logger
) : IMarkdownPipelineConfigurator
{
    public void Configure(MarkdownPipelineBuilder builder) =>
        builder.Extensions.AddIfNotAlready(new DirectiveExtension(registry, logger));
}
