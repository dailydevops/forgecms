namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Seo;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Plugins;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Plugins.Seo;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

/// <summary>Renders the head contribution of the SEO plugin through the real head renderer of the core.</summary>
internal static class SeoTestHost
{
    internal static readonly Uri Site = new("https://example.test/base/");

    internal static ServiceProvider Provider(Action<SeoOptions>? options = null, IContentDiagnosticsSink? sink = null)
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddSingleton<ISiteConfigurationProvider>(new FixedSite());
        if (sink is not null)
        {
            _ = services.AddSingleton(sink);
        }

        _ = services.AddForgeCms().UseTempAuditDirectory().AddSeo(options);
        return services.BuildServiceProvider();
    }

    internal static async Task<string> RenderAsync(
        HeadModel model,
        Action<SeoOptions>? options = null,
        IContentDiagnosticsSink? sink = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = Provider(options, sink);
        return await provider.GetRequiredService<IHeadContributionRenderer>().RenderAsync(model, ct);
    }

    internal static IForgeCmsBuilder Builder(out ServiceCollection services)
    {
        services = new ServiceCollection();
        return services.AddForgeCms().UseTempAuditDirectory();
    }

    internal static Uri U(string path) => new("https://example.test" + path);

    internal static HeadModel Base(HeadPageKind kind, string path = "/p") =>
        new()
        {
            Title = "Example title",
            SiteName = "Example Site",
            Language = "en",
            Kind = kind,
            Url = U(path),
            Description = "Example description.",
            Feeds =
            [
                new FeedLink("Example Site", U("/feed.xml"), FeedFormat.Atom),
                new FeedLink("Example Site", U("/rss.xml"), FeedFormat.Rss),
            ],
        };

    private sealed class FixedSite : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } = new("Example Site", Site, []);
    }

    internal sealed class RecordingSink : IContentDiagnosticsSink
    {
        public List<ContentDiagnosticEntry> Entries { get; private set; } = [];

        public void ReplaceForSource(
            string owner,
            string sourcePath,
            IReadOnlyCollection<ContentDiagnosticEntry> entries
        ) { }

        public void ReplaceAll(
            string owner,
            IReadOnlyCollection<ContentDiagnosticEntry> entries,
            int droppedByReporter = 0
        ) => Entries = [.. entries];

        public void NotifyIndexRebuilt() { }
    }
}
