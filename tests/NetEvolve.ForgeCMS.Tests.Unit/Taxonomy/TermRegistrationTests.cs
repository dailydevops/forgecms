namespace NetEvolve.ForgeCMS.Tests.Unit.Taxonomy;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Taxonomy;
using NetEvolve.ForgeCMS.Templates;

public class TermRegistrationTests
{
    private static Type? Resolve(Action<IServiceCollection> before, Action<IServiceCollection> after)
    {
        var services = new ServiceCollection();
        before(services);
        _ = services.AddForgeTaxonomy();
        after(services);
        using var provider = services.BuildServiceProvider();
        return ForgeCmsTemplatesServiceCollectionExtensions
            .Build(provider.GetRequiredService<IOptions<ForgeTemplateOptions>>().Value)
            .Resolve(typeof(TermOverview));
    }

    private static void Register<TComponent>(IServiceCollection services)
        where TComponent : TermOverview =>
        services.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<TermOverview, TComponent>()));

    [Test]
    public async Task Default_IsRegisteredWhenNobodyRegisteredOne() =>
        _ = await Assert.That(Resolve(_ => { }, _ => { })).IsEqualTo(typeof(DefaultTermOverview));

    [Test]
    public async Task Default_YieldsToATheme_RegisteredBeforeOrAfter()
    {
        _ = await Assert.That(Resolve(Register<ThemeOverview>, _ => { })).IsEqualTo(typeof(ThemeOverview));
        _ = await Assert.That(Resolve(_ => { }, Register<ThemeOverview>)).IsEqualTo(typeof(ThemeOverview));
    }

    [Test]
    public async Task Default_YieldsToTheHost_AndTheLastRegistrationWins()
    {
        var both = Resolve(Register<ThemeOverview>, Register<HostOverview>);

        _ = await Assert.That(both).IsEqualTo(typeof(HostOverview));
    }

    [Test]
    public async Task Default_RendersEncodedText()
    {
        var model = new TermOverviewModel(
            "<b>T</b>",
            TermKind.Tag,
            [new TermItem("\"><script>x</script>", new Uri("/tags/x/?a=1&b=\"2\"", UriKind.Relative), 2)]
        );
        var services = new ServiceCollection();
        _ = services.AddLogging();
        using var provider = services.BuildServiceProvider();
        await using var renderer = new Microsoft.AspNetCore.Components.Web.HtmlRenderer(
            provider,
            provider.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>()
        );

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<DefaultTermOverview>(
                    ParameterView.FromDictionary(new Dictionary<string, object?> { ["Model"] = model })
                )
            ).ToHtmlString()
        );

        _ = await Assert.That(html).DoesNotContain("<script>").And.DoesNotContain("<b>");
        _ = await Assert.That(html).Contains("&lt;b&gt;T&lt;/b&gt;").And.Contains("&lt;script&gt;x&lt;/script&gt;");
        _ = await Assert.That(html).Contains("(2)").And.Contains("href=\"/tags/x/?a=1&amp;b=&quot;2&quot;\"");
    }

    [Test]
    public async Task PageSize_DefaultsToTenAndStaysInsideTheIndexBounds()
    {
        _ = await Assert.That(new ForgeCmsOptions().TermPageSize).IsEqualTo(10);
        _ = await Assert.That(TermPageSize.Of(new ForgeCmsOptions { TermPageSize = 0 })).IsEqualTo(1);
        _ = await Assert.That(TermPageSize.Of(new ForgeCmsOptions { TermPageSize = -5 })).IsEqualTo(1);
        _ = await Assert.That(TermPageSize.Of(new ForgeCmsOptions { TermPageSize = 7 })).IsEqualTo(7);
        _ = await Assert.That(TermPageSize.Of(new ForgeCmsOptions { TermPageSize = 5000 })).IsEqualTo(100);
    }

    [Test]
    public async Task CacheKeys_ComeFromTheConfirmedRoute_AndCarryTheTermsTag()
    {
        var site = new SiteConfiguration(
            "Site",
            new Uri("https://example.test/"),
            [new CollectionDefinition("posts", "posts", new UrlPattern("/posts/{slug}"), null, "PostLayout")]
        );
        var one = new TermTarget(new TermRoute(TermKind.Tag, "x", "X"), 1);
        var sameSlugOtherName = new TermTarget(new TermRoute(TermKind.Tag, "x", "Other"), 1);
        var second = new TermTarget(new TermRoute(TermKind.Tag, "x", "X"), 2);
        var category = new TermTarget(new TermRoute(TermKind.Category, "x", "X"), 1);
        var overview = new TermOverviewTarget(new TermOverviewRoute(TermKind.Tag));
        var categoryOverview = new TermOverviewTarget(new TermOverviewRoute(TermKind.Category));

        var keys = new[] { one, second, category }
            .Select(t => PageCacheKeys.KeyOf(t))
            .Append(PageCacheKeys.KeyOf(overview))
            .Append(PageCacheKeys.KeyOf(categoryOverview))
            .ToList();

        _ = await Assert.That(PageCacheKeys.KeyOf(one)).IsEqualTo(PageCacheKeys.KeyOf(sameSlugOtherName));
        _ = await Assert.That(keys.Distinct().Count()).IsEqualTo(5);
        _ = await Assert
            .That(keys.All(k => k is not null && k.StartsWith("forge:page:", StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert
            .That(PageCacheKeys.TagsOf(one, site))
            .Contains(PageCacheKeys.Terms)
            .And.Contains(PageCacheKeys.All);
        _ = await Assert.That(PageCacheKeys.TagsOf(overview, site)).Contains(PageCacheKeys.Terms);
    }
}
