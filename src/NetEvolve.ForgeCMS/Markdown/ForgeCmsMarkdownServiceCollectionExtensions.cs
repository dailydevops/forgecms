namespace NetEvolve.ForgeCMS.Markdown;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Markdown.Directives;

internal static class ForgeCmsMarkdownServiceCollectionExtensions
{
    // The default of 1 MiB logs an error for larger output. The headroom is for what HybridCache stores around a value.
    private const long MaximumPayloadBytes = StaticExporter.MaxFileBytes + (1024 * 1024);

    internal static IServiceCollection AddForgeMarkdown(this IServiceCollection services)
    {
        _ = services.AddHybridCache();
        // First in the list, so a limit the host configures wins, whether it does so before or after AddForgeCms().
        services.Insert(
            0,
            ServiceDescriptor.Singleton<IConfigureOptions<HybridCacheOptions>>(
                new ConfigureOptions<HybridCacheOptions>(o => o.MaximumPayloadBytes = MaximumPayloadBytes)
            )
        );
        services.TryAddSingleton<IMarkdownRenderer, MarkdownRenderer>();
        _ = services.AddForgeMarkdownDirectives();
        return services;
    }
}
