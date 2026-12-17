namespace NetEvolve.ForgeCMS.Markdown;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Markdown.Directives;

internal static class ForgeCmsMarkdownServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeMarkdown(this IServiceCollection services)
    {
        _ = services.AddHybridCache();
        services.TryAddSingleton<IMarkdownRenderer, MarkdownRenderer>();
        _ = services.AddForgeMarkdownDirectives();
        return services;
    }
}
