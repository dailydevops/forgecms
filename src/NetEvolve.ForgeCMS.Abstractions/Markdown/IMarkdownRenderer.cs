namespace NetEvolve.ForgeCMS.Abstractions.Markdown;

using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Renders Markdown to HTML.</summary>
public interface IMarkdownRenderer
{
    /// <summary>Renders the body of a content item through the fragment cache.</summary>
    /// <param name="item">The content item.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rendered HTML.</returns>
    ValueTask<string> RenderAsync(ContentItem item, CancellationToken cancellationToken = default);

    /// <summary>Renders Markdown text without the cache, for example for the admin preview.</summary>
    /// <param name="markdown">The Markdown text.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rendered HTML.</returns>
    ValueTask<string> RenderAsync(string markdown, CancellationToken cancellationToken = default);
}
