namespace NetEvolve.ForgeCMS.Tests.Integration.Admin.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

// Instantiated through the service provider.
public sealed class EchoMarkdownRenderer : IMarkdownRenderer
{
    public ValueTask<string> RenderAsync(ContentItem item, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(item?.Body ?? string.Empty);

    public ValueTask<string> RenderAsync(string markdown, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(markdown);
}
