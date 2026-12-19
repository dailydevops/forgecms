namespace NetEvolve.ForgeCMS.Tests.Integration.Authors;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Export;
using NetEvolve.ForgeCMS.Tests.Integration.Feeds;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>Author pages in the sitemap and the static export, and no author names in the feeds (WP-214).</summary>
public class AuthorDocumentsTests
{
    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    private static List<SeedPage> Pages(int posts = 3) =>
        [
            new("authors/jane-doe.md", "jane-doe", "x", Meta(("name", "Jane Unique Name"))),
            new("authors/hidden.md", "hidden", "x", Meta(("name", "Hidden Person"), ("draft", true))),
            .. Enumerable
                .Range(1, posts)
                .Select(n => new SeedPage(
                    $"posts/p{n}.md",
                    $"Post {n}",
                    "x",
                    Meta(("authors", new List<object?> { "jane-doe", "hidden" })),
                    StandardSite.Day.AddDays(n)
                )),
        ];

    private static Action<IServiceCollection> Page =>
        s => s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<AuthorPage, TestAuthorPage>()));

    private static void SmallPages(IServiceCollection services)
    {
        _ = services.Configure<ForgeCmsOptions>(o => o.TermPageSize = 2);
        Page(services);
    }

    [Test]
    public async Task Sitemap_ListsTheOverviewAndTheAuthorPages_ButNoDraftProfileAndNoFollowingPage(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(Pages(), services: Page, ct: ct);

        var locs = FeedsHost.Locs((await host.GetAsync("/sitemap.xml", cancellationToken: ct)).Body).ToList();

        _ = await Assert
            .That(locs)
            .Contains($"{FeedsHost.Base}/authors/")
            .And.Contains($"{FeedsHost.Base}/authors/jane-doe/");
        _ = await Assert.That(locs.Any(l => l.Contains("hidden", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Any(l => l.Contains("/authors/jane-doe/page/", StringComparison.Ordinal))).IsFalse();
        _ = await Assert.That(locs.Count).IsEqualTo(locs.Distinct(StringComparer.Ordinal).Count());
    }

    [Test]
    public async Task Sitemap_WithoutProfiles_HasNoAuthorAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(ct: ct);

        var locs = FeedsHost.Locs((await host.GetAsync("/sitemap.xml", cancellationToken: ct)).Body).ToList();

        _ = await Assert.That(locs.Any(l => l.Contains("/authors", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task Feeds_StayWithoutAuthorNames(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await FeedsHost.StartAsync(Pages(), services: Page, ct: ct);

        foreach (var path in new[] { "/feed.xml", "/rss.xml", "/feed.json" })
        {
            var body = (await host.GetAsync(path, cancellationToken: ct)).Body;
            _ = await Assert.That(body).DoesNotContain("Jane Unique Name").And.DoesNotContain("jane-doe");
        }
    }

    [Test]
    public async Task Export_WritesTheOverviewTheAuthorPagesAndFollowingPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(
            pages: Pages(5),
            configureServices: (s, _) => SmallPages(s),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        var files = Directory
            .EnumerateFiles(host.Output, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(host.Output, f).Replace('\\', '/'))
            .Where(f => f.StartsWith("authors/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        _ = await Assert
            .That(files)
            .IsEquivalentTo([
                "authors/index.html",
                "authors/jane-doe/index.html",
                "authors/jane-doe/page/2/index.html",
                "authors/jane-doe/page/3/index.html",
            ]);
        var overview = await File.ReadAllTextAsync(Path.Combine(host.Output, "authors", "index.html"), ct);
        _ = await Assert
            .That(overview)
            .Contains("<a href=\"/authors/jane-doe/\">Jane Unique Name</a> (5)")
            .And.DoesNotContain("Hidden");
        var third = await File.ReadAllTextAsync(
            Path.Combine(host.Output, "authors", "jane-doe", "page", "3", "index.html"),
            ct
        );
        _ = await Assert.That(third).Contains("Page 3 of 3");
    }

    [Test]
    public async Task Export_RealContentAtTheAuthorAddress_IsNotOverwritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SeedPage> pages = [.. Pages(), new("pages/authors/jane-doe.md", "Real author page", "real")];
        await using var host = await ExportHost.StartStandardAsync(
            pages: pages,
            configureServices: (s, _) => Page(s),
            cancellationToken: ct
        );

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        var real = await File.ReadAllTextAsync(Path.Combine(host.Output, "authors", "jane-doe", "index.html"), ct);
        _ = await Assert.That(real).Contains("Real author page").And.DoesNotContain("Jane Unique Name");
    }

    [Test]
    public async Task Export_WithoutProfiles_WritesNothingForAuthors(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await ExportHost.StartStandardAsync(cancellationToken: ct);

        var result = await host.ExportAsync(cancellationToken: ct);

        _ = await Assert.That(result.Failed).IsEmpty();
        _ = await Assert.That(Directory.Exists(Path.Combine(host.Output, "authors"))).IsFalse();
    }
}
