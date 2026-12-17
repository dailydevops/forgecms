namespace NetEvolve.ForgeCMS.Abstractions.Markdown;

using Markdig;

/// <summary>Extends the single Markdown pipeline. All registered instances run when the pipeline is built.</summary>
public interface IMarkdownPipelineConfigurator
{
    /// <summary>Configures the pipeline.</summary>
    /// <param name="builder">The pipeline builder.</param>
    void Configure(MarkdownPipelineBuilder builder);
}
