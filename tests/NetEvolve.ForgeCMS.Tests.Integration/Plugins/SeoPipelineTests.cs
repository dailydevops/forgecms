namespace NetEvolve.ForgeCMS.Tests.Integration.Plugins;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Hosting;
using NetEvolve.ForgeCMS.Plugins.Seo;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Theme.Standard;

/// <summary>The SEO plugin through the real pipeline: core head data, default theme, head renderer and <c>/robots.txt</c>.</summary>
public class SeoPipelineTests
{
    private static Task<RoutingHost> StartAsync(CancellationToken ct, Action<SeoOptions>? options = null) =>
        LocalizedSite.StartAsync(ct, services: s =>
        {
            _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(new DefaultTheme().Configure));
            _ = new ForgeCmsBuilder(s).AddSeo(options);
        });

    private static int Count(string text, string part) => text.Split(part, StringSplitOptions.None).Length - 1;

    [Test]
    public async Task TranslatedPage_HasOneCanonical_TheThemeHreflang_AndTheSeoTags(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        var html = response.Body;
        _ = await Assert.That(Count(html, "rel=\"canonical\"")).IsEqualTo(1);
        _ = await Assert.That(Count(html, "hreflang=\"")).IsGreaterThan(0);
        _ = await Assert.That(Count(html, "rel=\"alternate\" hreflang=\"de\"")).IsEqualTo(1);
        _ = await Assert.That(html).Contains("<meta property=\"og:title\" content=\"About us\"");
        _ = await Assert.That(html).Contains("og:locale:alternate\" content=\"de\"");
        _ = await Assert.That(html).Contains("rel=\"alternate\" type=\"application/atom&#x2B;xml\"");
        _ = await Assert.That(html).Contains("\"@type\":\"BreadcrumbList\"");
        _ = await Assert.That(html).DoesNotContain("noindex");
    }

    [Test]
    public async Task Post_IsAnArticle_WithAuthorlessJsonLd(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/posts/post-1", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(response.Body)
            .Contains("og:type\" content=\"article\"")
            .And.Contains("\"@type\":\"Article\"");
        _ = await Assert.That(Count(response.Body, "rel=\"canonical\"")).IsLessThanOrEqualTo(1);
    }

    [Test]
    public async Task NotFoundPage_IsNoindex(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync("/does-not-exist", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).Contains("<meta name=\"robots\" content=\"noindex\">");
    }

    [Test]
    public async Task RobotsTxt_HasTheSearchRule_AndTheConfiguredPaths_AndReportsInvalidOnes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, o =>
        {
            o.RobotsDisallow.Add("/private/");
            o.RobotsDisallow.Add("no slash");
        });

        var response = await host.GetAsync("/robots.txt", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("User-agent: *\nDisallow: /search\nDisallow: /private/\n");
        _ = await Assert.That(response.Body).DoesNotContain("no slash");
        var entries = host
            .Services.GetRequiredService<IContentDiagnostics>()
            .GetEntries()
            .Where(e => e.Code == ContentDiagnosticCodes.RobotsRuleInvalid)
            .ToList();
        _ = await Assert.That(entries).HasSingleItem();
    }

    [Test]
    public async Task InvalidDefaultImage_RendersThePage_AndReportsSeoImageInvalid(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, o => o.DefaultImage = "ftp://example.test/x.png");

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("og:image");
        var entries = host
            .Services.GetRequiredService<IContentDiagnostics>()
            .GetEntries()
            .Where(e => e.Code == ContentDiagnosticCodes.SeoImageInvalid)
            .ToList();
        _ = await Assert.That(entries).HasSingleItem();
    }
}
