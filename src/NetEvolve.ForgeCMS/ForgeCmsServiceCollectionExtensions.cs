namespace NetEvolve.ForgeCMS;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Consent;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.DynamicSlots;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.ExternalLinks;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Forms;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.HotReload;
using NetEvolve.ForgeCMS.Http;
using NetEvolve.ForgeCMS.Import;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Markdown;
using NetEvolve.ForgeCMS.Messaging;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Migration;
using NetEvolve.ForgeCMS.Placements;
using NetEvolve.ForgeCMS.Plugins;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Publishing;
using NetEvolve.ForgeCMS.ReadingAids;
using NetEvolve.ForgeCMS.Redirects;
using NetEvolve.ForgeCMS.Robots;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.SecurityHeaders;
using NetEvolve.ForgeCMS.Settings;
using NetEvolve.ForgeCMS.StaticOnDemand;
using NetEvolve.ForgeCMS.Taxonomy;
using NetEvolve.ForgeCMS.Telemetry;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.ForgeCMS.Uploads;
using NetEvolve.ForgeCMS.Variants;

/// <summary>Composition root of the ForgeCMS core.</summary>
public static class ForgeCmsServiceCollectionExtensions
{
    /// <summary>Registers the ForgeCMS core services.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">An optional delegate that configures <see cref="ForgeCmsOptions"/>.</param>
    /// <returns>A builder whose <see cref="IForgeCmsBuilder.Services"/> is the same <paramref name="services"/> instance.</returns>
    public static IForgeCmsBuilder AddForgeCms(
        this IServiceCollection services,
        Action<ForgeCmsOptions>? configure = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = services.AddOptions<ForgeCmsOptions>();
        if (configure is not null)
        {
            _ = options.Configure(configure);
        }

        _ = services
            .AddForgeMarkdown()
            .AddForgeTemplates()
            .AddForgeDynamicSlots()
            .AddForgeTheming()
            .AddForgeRouting()
            .AddForgeDocuments()
            .AddForgeAssets()
            .AddForgeHttp()
            .AddForgePreview()
            .AddForgeMessaging()
            .AddForgeHotReload()
            .AddForgeExport()
            .AddForgeSecurityHeaders()
            .AddForgeDiagnostics()
            .AddForgePlugins()
            .AddForgeUploads()
            .AddForgePublishing()
            .AddForgeAudit()
            .AddForgeTaxonomy()
            .AddForgeFeeds()
            .AddForgeRobots()
            .AddForgeSearch()
            .AddForgeLocalization()
            .AddForgeRedirects()
            .AddForgeStaticOnDemand()
            .AddForgeAuthors()
            .AddForgeReadingAids()
            .AddForgeConsent()
            .AddForgeMetrics()
            .AddForgeTracing()
            .AddForgeExternalLinks()
            .AddForgeSettings()
            .AddForgePlacements()
            .AddForgeVariants()
            .AddForgeForms()
            .AddForgeMigration()
            .AddForgeImport();

        return new ForgeCmsBuilder(services);
    }
}
