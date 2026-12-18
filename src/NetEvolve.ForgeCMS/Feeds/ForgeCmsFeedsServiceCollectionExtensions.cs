namespace NetEvolve.ForgeCMS.Feeds;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Templates;

internal static class ForgeCmsFeedsServiceCollectionExtensions
{
    internal static IServiceCollection AddForgeFeeds(this IServiceCollection services)
    {
        _ = services.AddOptions<ForgeCmsOptions>().ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<ForgeCmsOptions>, FeedOptionsValidator>()
        );
        services.TryAddSingleton(new SitemapLimits(SitemapLimits.ProtocolMaxAddresses));

        // The core defaults sit in the lowest layer: a theme, a plugin or the host replaces them.
        _ = services.Configure<ForgeTemplateOptions>(o =>
            o.CoreDefaults.Add(static r =>
                _ = r.Use<FeedTemplate, DefaultFeedTemplate>().Use<SitemapTemplate, DefaultSitemapTemplate>()
            )
        );

        return services
            .AddForgeDocument(
                new DocumentDefinition("/feed.xml", DocumentContentType.Atom, typeof(FeedTemplate), static (sp, ct) =>
                    FeedModelFactory.CreateAsync(sp, FeedFormat.Atom, "/feed.xml", ct)
                )
            )
            .AddForgeDocument(
                new DocumentDefinition("/rss.xml", DocumentContentType.Rss, typeof(FeedTemplate), static (sp, ct) =>
                    FeedModelFactory.CreateAsync(sp, FeedFormat.Rss, "/rss.xml", ct)
                )
            )
            .AddForgeDocument(
                new DocumentDefinition(
                    SitemapModelFactory.Address,
                    DocumentContentType.Xml,
                    typeof(SitemapTemplate),
                    static (sp, ct) => SitemapModelFactory.CreateAsync(sp, ct)
                )
            );
    }
}
