namespace NetEvolve.ForgeCMS.Markdown;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Markdown;

internal static class ForgeCmsMarkdownServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeMarkdown(this IServiceCollection services)
    {
        _ = services.AddHybridCache();
        services.TryAddSingleton<IMarkdownRenderer, MarkdownRenderer>();
        return services;
    }
}
