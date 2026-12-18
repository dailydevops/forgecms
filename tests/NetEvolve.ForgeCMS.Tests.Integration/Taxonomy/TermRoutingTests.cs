namespace NetEvolve.ForgeCMS.Tests.Integration.Taxonomy;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class TermRoutingTests
{
    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    private static List<object?> L(params object?[] values) => [.. values];

    // Three published dotnet posts (page size of the standard site does not apply: terms use their own size of 10), one
    // draft with a draft-only tag, plus a page with a category.
    private static IReadOnlyList<SeedPage> Pages(int dotnet = 3) =>
        [
            .. Enumerable
                .Range(1, dotnet)
                .Select(n => new SeedPage(
                    $"posts/d{n}.md",
                    $"Dotnet post {n}",
                    $"Body {n}",
                    Meta(("tags", L("dotnet", n == 1 ? "Web API" : "web-api")), ("categories", "News")),
                    StandardSite.Day.AddDays(n)
                )),
            new SeedPage(
                "posts/draft.md",
                "Draft",
                "x",
                Meta(("tags", L("secret", "dotnet")), ("draft", true)),
                StandardSite.Day
            ),
            new SeedPage("pages/about.md", "About", "x", Meta(("tags", "dotnet"))),
        ];

    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? pages = null,
        Action<ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        CancellationToken ct = default
    ) => RoutingHost.StartAsync(StandardSite.Collections(), pages ?? Pages(), options, services, cancellationToken: ct);

    private static ContentChanged Changed(ContentItem item) =>
        new()
        {
            ContentId = item.Id,
            Path = item.Path,
            Kind = ChangeKind.Updated,
            Version = item.Version,
        };

    [Test]
    public async Task TermPage_ListsExactlyThePublishedItemsWithTheTag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/tags/dotnet/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<h1>dotnet</h1>");
        _ = await Assert
            .That(response.Body)
            .Contains(">Dotnet post 1</a>")
            .And.Contains(">Dotnet post 3</a>")
            .And.Contains(">About</a>");
        _ = await Assert.That(response.Body).DoesNotContain(">Draft</a>");
        _ = await Assert.That(response.Body).Contains("Page 1 of 1");
        _ = await Assert.That(response.Header("ETag")).IsNotEmpty();
    }

    [Test]
    public async Task TermPage_UsesNewestFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var body = (await host.GetAsync("/tags/dotnet/", cancellationToken: ct)).Body;

        _ = await Assert
            .That(body.IndexOf(">Dotnet post 3<", StringComparison.Ordinal))
            .IsLessThan(body.IndexOf(">Dotnet post 1<", StringComparison.Ordinal));
        _ = await Assert
            .That(body.IndexOf(">Dotnet post 1<", StringComparison.Ordinal))
            .IsLessThan(body.IndexOf(">About<", StringComparison.Ordinal));
    }

    [Test]
    public async Task SpellingsOfOneTerm_AreOnePageWithTheNameOfTheFirstFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/tags/web-api/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<h1>Web API</h1>");
        _ = await Assert.That(response.Body).Contains(">Dotnet post 2</a>");
    }

    [Test]
    public async Task Overview_ListsTheTermsWithCountsAndNoDraftOnlyTerm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var tags = await host.GetAsync("/tags/", cancellationToken: ct);
        var categories = await host.GetAsync("/categories/", cancellationToken: ct);

        _ = await Assert.That(tags.Status).IsEqualTo(200);
        _ = await Assert.That(tags.Body).Contains("<h1>Tags</h1>");
        _ = await Assert.That(tags.Body).Contains("<a href=\"/tags/dotnet/\">dotnet</a> (4)");
        _ = await Assert.That(tags.Body).Contains("<a href=\"/tags/web-api/\">Web API</a> (3)");
        _ = await Assert.That(tags.Body).DoesNotContain("secret");
        _ = await Assert.That(categories.Body).Contains("<a href=\"/categories/news/\">News</a> (3)");
    }

    [Test]
    public async Task Overview_IsNotPaged_AndPagingAddressesOfItAreNotFound(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await Assert.That((await host.GetAsync("/tags/page/2/", cancellationToken: ct)).Status).IsEqualTo(404);
        _ = await Assert.That((await host.GetAsync("/tags/", "?page=2", cancellationToken: ct)).Status).IsEqualTo(200);
    }

    [Test]
    public async Task WithoutTheSlash_TheFormRedirects(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var term = await host.GetAsync("/tags/dotnet", "?x=1", cancellationToken: ct);
        var overview = await host.GetAsync("/tags", cancellationToken: ct);
        var doubled = await host.GetAsync("/tags/dotnet//", cancellationToken: ct);

        _ = await Assert.That(term.Status).IsEqualTo(301);
        _ = await Assert.That(term.Header("Location")).IsEqualTo("/tags/dotnet/?x=1");
        _ = await Assert.That(overview.Status).IsEqualTo(301);
        _ = await Assert.That(overview.Header("Location")).IsEqualTo("/tags/");
        _ = await Assert.That(doubled.Status).IsEqualTo(301);
        _ = await Assert.That(doubled.Header("Location")).IsEqualTo("/tags/dotnet/");
    }

    [Test]
    public async Task Paging_FollowingPagesEndWithASlashAndLinkEachOther(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Pages(dotnet: 12), ct: ct);

        var first = await host.GetAsync("/tags/dotnet/", cancellationToken: ct);
        var second = await host.GetAsync("/tags/dotnet/page/2/", cancellationToken: ct);

        _ = await Assert
            .That(first.Body)
            .Contains("Page 1 of 2")
            .And.Contains("rel=\"next\" href=\"/tags/dotnet/page/2/\"");
        _ = await Assert.That(first.Body).DoesNotContain("rel=\"prev\"");
        _ = await Assert.That(second.Status).IsEqualTo(200);
        _ = await Assert.That(second.Body).Contains("Page 2 of 2").And.Contains("rel=\"prev\" href=\"/tags/dotnet/\"");
        _ = await Assert.That(second.Body).DoesNotContain("rel=\"next\"");
        // 13 items (12 posts and the about page) over pages of 10.
        _ = await Assert.That(second.Body).Contains(">Dotnet post 1</a>").And.DoesNotContain(">Dotnet post 12</a>");
    }

    [Test]
    public async Task Paging_TheOwnPageSizeOptionApplies(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Pages(dotnet: 3), o => o.TermPageSize = 2, ct: ct);

        var response = await host.GetAsync("/tags/dotnet/page/2/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Page 2 of 2");
    }

    [Test]
    public async Task Paging_WithoutTheSlash_RedirectsToTheCanonicalForm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(Pages(dotnet: 12), ct: ct);

        var response = await host.GetAsync("/tags/dotnet/page/2", "?a=b", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/tags/dotnet/page/2/?a=b");
    }

    [Test]
    [Arguments("/tags/dotnet/page/1/", "/tags/dotnet/")]
    [Arguments("/tags/dotnet/page/1", "/tags/dotnet/")]
    public async Task Paging_ExplicitFirstPage_RedirectsToTheTermPage(
        string path,
        string location,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(Pages(dotnet: 12), ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo(location);
    }

    [Test]
    [Arguments("/tags/dotnet/page/3/")]
    [Arguments("/tags/dotnet/page/0/")]
    [Arguments("/tags/dotnet/page/01/")]
    [Arguments("/tags/dotnet/page/-1/")]
    [Arguments("/tags/dotnet/page/abc/")]
    [Arguments("/tags/dotnet/page//")]
    [Arguments("/tags/dotnet/page/2147483647/")]
    [Arguments("/tags/dotnet/page/99999999999/")]
    [Arguments("/tags/dotnet/seite/2/")]
    [Arguments("/tags/unknown/page/2/")]
    [Arguments("/tags/dotnet/page/2/x/")]
    public async Task Paging_InvalidOrBeyondTheLastPage_IsNotFound(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(Pages(dotnet: 12), ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task DraftOnlyTerm_IsNotFound_IdenticalToAnUnknownTerm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        foreach (var suffix in new[] { "/", "", "/page/2/", "/page/2" })
        {
            var draftOnly = await host.GetAsync("/tags/secret" + suffix, cancellationToken: ct);
            var unknown = await host.GetAsync("/tags/secrex" + suffix, cancellationToken: ct);

            _ = await Assert.That(draftOnly.Status).IsEqualTo(404);
            _ = await Assert.That(draftOnly.Status).IsEqualTo(unknown.Status);
            _ = await Assert
                .That(draftOnly.Body.Replace("secret", "secrex", StringComparison.Ordinal))
                .IsEqualTo(unknown.Body);
            _ = await Assert.That(draftOnly.Header("Cache-Control")).IsEqualTo(unknown.Header("Cache-Control"));
            _ = await Assert.That(draftOnly.Header("Location")).IsEqualTo(unknown.Header("Location"));
        }
    }

    [Test]
    public async Task NoTerms_NoOverview(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(StandardSite.Pages(), ct: ct);

        _ = await Assert.That((await host.GetAsync("/tags/", cancellationToken: ct)).Status).IsEqualTo(404);
        _ = await Assert.That((await host.GetAsync("/categories/", cancellationToken: ct)).Status).IsEqualTo(404);
    }

    [Test]
    public async Task RealContentAtATermAddress_Wins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = Pages().Append(new SeedPage("pages/tags/dotnet.md", "Real dotnet", "real")).ToList();
        await using var host = await StartAsync(pages, ct: ct);

        var real = await host.GetAsync("/tags/dotnet", cancellationToken: ct);
        var slash = await host.GetAsync("/tags/dotnet/", cancellationToken: ct);
        var other = await host.GetAsync("/tags/web-api/", cancellationToken: ct);
        var overview = await host.GetAsync("/tags/", cancellationToken: ct);

        _ = await Assert.That(real.Status).IsEqualTo(200);
        _ = await Assert.That(real.Body).Contains("Real dotnet");
        _ = await Assert.That(slash.Status).IsEqualTo(301);
        _ = await Assert.That(slash.Header("Location")).IsEqualTo("/tags/dotnet");
        _ = await Assert.That(other.Status).IsEqualTo(200);
        // The folder pages/tags is an automatic section overview, real content too: it lists the real page.
        _ = await Assert.That(overview.Body).Contains("Real dotnet").And.DoesNotContain("(4)");
    }

    [Test]
    public async Task HiddenItems_AreNeverCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(Pages(dotnet: 1))
        {
            new("posts/wip/_index.md", "WIP", "x", Meta(("cascade", Meta(("draft", true))))),
            new("posts/wip/h1.md", "Hidden cascade", "x", Meta(("tags", "dotnet"))),
            new("posts/a/dup.md", "Dup A", "x", Meta(("tags", "dotnet"))),
            new("posts/b/dup.md", "Dup B", "x", Meta(("tags", "dotnet"))),
        };
        await using var host = await StartAsync(pages, ct: ct);

        var overview = await host.GetAsync("/tags/", cancellationToken: ct);
        var page = await host.GetAsync("/tags/dotnet/", cancellationToken: ct);

        _ = await Assert.That(page.Body).DoesNotContain("Hidden cascade");
        _ = await Assert.That(overview.Body).Contains("<a href=\"/tags/dotnet/\">dotnet</a> (2)");
        _ = await Assert.That(page.Body).DoesNotContain("Dup A").And.DoesNotContain("Dup B");
    }

    [Test]
    public async Task Overview_HostileTermName_IsEncoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hostile = "\"><script>alert(1)</script><img src=x onerror=alert(2)>";
        var pages = new List<SeedPage>
        {
            new("posts/a.md", "A", "x", Meta(("tags", L(hostile, "a&b'c"))), StandardSite.Day),
        };
        await using var host = await StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/tags/", cancellationToken: ct);

        _ = await Assert.That(response.Body).DoesNotContain("<script>").And.DoesNotContain("<img");
        _ = await Assert.That(response.Body).DoesNotContain("onerror=alert(2)>");
        _ = await Verify(response.Body, "html");
    }

    [Test]
    public async Task TermPage_HostileTermName_IsEncoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>
        {
            new("posts/a.md", "A", "x", Meta(("tags", L("<script>alert(1)</script>"))), StandardSite.Day),
        };
        await using var host = await StartAsync(pages, ct: ct);

        var response = await host.GetAsync("/tags/script-alert-1-script/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("<script>");
        _ = await Assert.That(response.Body).Contains("&lt;script&gt;alert(1)&lt;/script&gt;");
    }

    [Test]
    public async Task UnicodeTerm_IsServedAndLinkedEncoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage> { new("posts/a.md", "A", "x", Meta(("tags", "Ärger")), StandardSite.Day) };
        await using var host = await StartAsync(pages, ct: ct);

        var overview = await host.GetAsync("/tags/", cancellationToken: ct);
        var page = await host.GetAsync("/tags/ärger/", cancellationToken: ct);

        _ = await Assert.That(overview.Body).Contains("href=\"/tags/%C3%A4rger/\"");
        _ = await Assert.That(page.Status).IsEqualTo(200);
    }

    [Test]
    [Arguments("हिन्दी")]
    [Arguments("ที่พัก")]
    public async Task CombiningMarkTerm_HasACompleteAddress_LinkedPercentEncoded(string term, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage> { new("posts/a.md", "A", "x", Meta(("tags", term)), StandardSite.Day) };
        await using var host = await StartAsync(pages, ct: ct);

        var overview = await host.GetAsync("/tags/", cancellationToken: ct);
        var page = await host.GetAsync("/tags/" + Uri.EscapeDataString(term) + "/", cancellationToken: ct);

        _ = await Assert.That(overview.Body).Contains($"href=\"/tags/{Uri.EscapeDataString(term)}/\"");
        _ = await Assert.That(page.Status).IsEqualTo(200);
        _ = await Assert.That(page.Body).Contains(">A</a>");
    }

    [Test]
    public async Task HostComponent_ReplacesTheCoreDefault(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            services: s =>
                s.Configure<ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<TermOverview, CustomTermOverview>())
                ),
            ct: ct
        );

        var response = await host.GetAsync("/tags/", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("custom overview of 2 terms").And.DoesNotContain("<h1>Tags</h1>");
    }

    [Test]
    public async Task Post_ListsItsTermsWithLinksAndCounts_AndLeavesOutRejectedAndUnservedTerms(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>(Pages(dotnet: 1))
        {
            new(
                "posts/tagged.md",
                "Tagged",
                "x",
                Meta(("tags", L("dotnet", "!!!", "taken", 5)), ("categories", "News")),
                StandardSite.Day
            ),
            new("pages/tags/taken.md", "Real taken", "x"),
        };
        await using var host = await StartAsync(
            pages,
            services: s =>
                s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<PostLayout, TaggedPostLayout>())),
            ct: ct
        );

        var response = await host.GetAsync("/posts/tagged", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<a href=\"/tags/dotnet/\">dotnet</a>[3]");
        _ = await Assert.That(response.Body).Contains("<a href=\"/categories/news/\">News</a>[2]");
        _ = await Assert.That(response.Body).DoesNotContain("taken").And.DoesNotContain("!!!");
    }

    [Test]
    public async Task Cache_TermPageIsServedFromTheCache_AndAnyContentChangeClearsIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/tags/dotnet/", cancellationToken: ct);
        _ = await host.GetAsync("/tags/dotnet/", cancellationToken: ct);
        var cached = host.Parts.Counter.Renders;
        var unrelated = host.Parts.Items.First(i => i.Path.Value == "pages/about.md");
        await host.PublishAsync(Changed(unrelated), ct);
        _ = await host.GetAsync("/tags/dotnet/", cancellationToken: ct);

        _ = await Assert.That(cached).IsEqualTo(1);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(2);
    }

    [Test]
    public async Task Cache_OverviewIsServedFromTheCache_AndAnyContentChangeClearsIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/tags/", cancellationToken: ct);
        _ = await host.GetAsync("/tags/", cancellationToken: ct);
        var cached = host.Parts.CountingIndex.TermCalls;
        await host.PublishAsync(Changed(host.Parts.Items.First(i => i.Path.Value == "posts/d1.md")), ct);
        _ = await host.GetAsync("/tags/", cancellationToken: ct);

        _ = await Assert.That(cached).IsEqualTo(1);
        _ = await Assert.That(host.Parts.CountingIndex.TermCalls).IsEqualTo(2);
    }

    [Test]
    public async Task Cache_KeysComeOnlyFromTheConfirmedRoute_NotFoundIsNeverCached(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        _ = await host.GetAsync("/tags/secret/", cancellationToken: ct);
        _ = await host.GetAsync("/tags/secret/", cancellationToken: ct);
        _ = await host.GetAsync("/tags/dotnet/page/9/", cancellationToken: ct);
        _ = await host.GetAsync("/tags/dotnet/page/9/", cancellationToken: ct);

        // Four not-found pages, none from the cache.
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(4);
    }

    [Test]
    public async Task Methods_OtherThanGetAndHead_AreRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var head = await host.SendAsync("HEAD", "/tags/dotnet/", cancellationToken: ct);
        var post = await host.SendAsync("POST", "/tags/dotnet/", cancellationToken: ct);

        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Body).IsEmpty();
        _ = await Assert.That(post.Status).IsEqualTo(405);
    }
}
