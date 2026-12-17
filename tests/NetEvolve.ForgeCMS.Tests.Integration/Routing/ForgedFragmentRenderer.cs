namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

/// <summary>A Markdown renderer that returns the body unchanged, to simulate a poisoned fragment cache.</summary>
public sealed class ForgedFragmentRenderer : IMarkdownRenderer
{
    /// <inheritdoc/>
    public ValueTask<string> RenderAsync(ContentItem item, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(item);
        return RenderAsync(item.Body, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask<string> RenderAsync(string markdown, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(markdown);
    }
}
