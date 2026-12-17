namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

/// <summary>Returns the Markdown unchanged, so tests can see exactly what reaches the preview.</summary>
public sealed class EchoMarkdownRenderer : IMarkdownRenderer
{
    public ValueTask<string> RenderAsync(ContentItem item, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(item?.Body ?? string.Empty);

    public ValueTask<string> RenderAsync(string markdown, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(markdown);
}
