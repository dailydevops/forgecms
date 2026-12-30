namespace NetEvolve.ForgeCMS.Plugins.Diagrams.Mermaid;

using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;

/// <summary>Registration of the Mermaid plugin.</summary>
public static class MermaidExtensions
{
    /// <summary>
    /// Renders <c>```mermaid</c> code blocks as diagrams in the browser. mermaid.js is a local static asset of the plugin, requested only
    /// on pages that contain such a block; the plugin adds no Content Security Policy source.
    /// </summary>
    /// <param name="builder">The ForgeCMS builder.</param>
    /// <returns>The same <paramref name="builder"/> instance.</returns>
    public static IForgeCmsBuilder AddMermaid(this IForgeCmsBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.AddForgeCmsPlugin<MermaidPlugin>();
    }
}
