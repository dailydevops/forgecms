namespace NetEvolve.ForgeCMS.Markdown;

using Markdig;

/// <summary>
/// The one place that decides the Markdown settings of the core: the renderer and the link check build their pipeline
/// from here, so a link that the renderer outputs is a link the check sees.
/// </summary>
internal static class MarkdownPipelines
{
    /// <summary>Creates a builder with the advanced extensions and, when asked, with raw HTML disabled.</summary>
    /// <param name="disableHtml">Whether raw HTML is shown as text instead of being rendered.</param>
    internal static MarkdownPipelineBuilder CreateBuilder(bool disableHtml)
    {
        var builder = new MarkdownPipelineBuilder().UseAdvancedExtensions();
        if (disableHtml)
        {
            _ = builder.DisableHtml();
        }

        return builder;
    }
}
