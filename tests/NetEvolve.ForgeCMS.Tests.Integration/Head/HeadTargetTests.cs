namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Search;
using static HeadExpected;

/// <summary>The head model of every page target: what is filled and what stays empty (WP-130g).</summary>
public class HeadTargetTests
{
    [Test]
    public async Task ContentPage_FillsEverythingThatApplies(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/about", ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(
                Of(
                    "About us",
                    "Page",
                    url: $"{Base}/about",
                    image: $"{Base}/img/about.png",
                    desc: "A description with breaks inside",
                    published: "2026-03-01T00:00:00Z",
                    modified: "2026-04-01T10:00:00Z",
                    crumbs: $"{Home};About us|{Base}/about",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task Post_IsAnArticle_WithAuthorsTrailAndOwnImage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/posts/first", ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(
                Of(
                    "First post",
                    "Article",
                    url: $"{Base}/posts/first",
                    image: "https://cdn.example.org/pic.png",
                    desc: "Post summary",
                    published: "2026-03-02T00:00:00Z",
                    modified: "2026-05-01T00:00:00Z",
                    authors: "Jane Doe;Joe Roe",
                    crumbs: $"{Home};All posts|{Base}/posts/;First post|{Base}/posts/first",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task Post_WithoutAuthorsDescriptionAndImage_LeavesThemEmpty(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/posts/second", ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(
                Of(
                    "Second post",
                    "Article",
                    url: $"{Base}/posts/second",
                    published: "2026-03-03T00:00:00Z",
                    crumbs: $"{Home};All posts|{Base}/posts/;Second post|{Base}/posts/second",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task Home_HasNoBreadcrumbs(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/", ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(Of("Welcome", "Home", url: $"{Base}/", desc: "Start description", feeds: Feeds));
    }

    [Test]
    public async Task Overview_TakesTheDescriptionFromTheSectionFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/posts/", ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(
                Of(
                    "All posts",
                    "Overview",
                    url: $"{Base}/posts/",
                    desc: "Posts description",
                    crumbs: $"{Home};All posts|{Base}/posts/",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task Overview_SecondPage_CarriesItsOwnAddress_AndKeepsTheBaseListingInTheTrail(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/posts/page/2", ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(
                Of(
                    "All posts",
                    "Overview",
                    url: $"{Base}/posts/page/2",
                    desc: "Posts description",
                    crumbs: $"{Home};All posts|{Base}/posts/",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task FolderPage_TrailNamesTheFolderOverviewsThatExist(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/docs/guide/intro", ct: ct);

        _ = await Assert.That(HeadSite.Line(head, "Crumbs")).StartsWith($"{Home};Docs home|{Base}/docs/;");
        _ = await Assert.That(HeadSite.Line(head, "Crumbs")).EndsWith($";Intro|{Base}/docs/guide/intro");
    }

    [Test]
    public async Task TermPage_HasTheTermTrail_AndItsOwnPagingAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var first = await HeadSite.HeadAsync(host, "/tags/news/", ct: ct);
        var second = await HeadSite.HeadAsync(host, "/tags/news/page/2/", ct: ct);

        _ = await Assert
            .That(first)
            .IsEqualTo(
                Of(
                    "news",
                    "TermPage",
                    url: $"{Base}/tags/news/",
                    crumbs: $"{Home};Tags|{Base}/tags/;news|{Base}/tags/news/",
                    feeds: Feeds
                )
            );
        _ = await Assert
            .That(second)
            .IsEqualTo(
                Of(
                    "news",
                    "TermPage",
                    url: $"{Base}/tags/news/page/2/",
                    crumbs: $"{Home};Tags|{Base}/tags/;news|{Base}/tags/news/",
                    feeds: Feeds
                )
            );
    }

    [Test]
    [Arguments("/tags/", "Tags", "tags")]
    [Arguments("/categories/", "Categories", "categories")]
    public async Task TermOverview_HasOneItemTrail(string path, string title, string word, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, path, ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(
                Of(
                    title,
                    "TermOverview",
                    url: $"{Base}/{word}/",
                    crumbs: $"{Home};{title}|{Base}/{word}/",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task AuthorPage_UsesTheAvatarAsImage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var jane = await HeadSite.HeadAsync(host, "/authors/jane/", ct: ct);
        var joe = await HeadSite.HeadAsync(host, "/authors/joe/", ct: ct);

        _ = await Assert
            .That(jane)
            .IsEqualTo(
                Of(
                    "Jane Doe",
                    "Author",
                    url: $"{Base}/authors/jane/",
                    image: $"{Base}/img/jane.png",
                    crumbs: $"{Home};Authors|{Base}/authors/;Jane Doe|{Base}/authors/jane/",
                    feeds: Feeds
                )
            );
        _ = await Assert
            .That(joe)
            .IsEqualTo(
                Of(
                    "Joe Roe",
                    "Author",
                    url: $"{Base}/authors/joe/",
                    crumbs: $"{Home};Authors|{Base}/authors/;Joe Roe|{Base}/authors/joe/",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task AuthorOverview_HasOneItemTrail(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/authors/", ct: ct);

        _ = await Assert
            .That(head)
            .IsEqualTo(
                Of(
                    "Authors",
                    "AuthorOverview",
                    url: $"{Base}/authors/",
                    crumbs: $"{Home};Authors|{Base}/authors/",
                    feeds: Feeds
                )
            );
    }

    [Test]
    public async Task SearchPage_GetsOnlyTitleSiteLanguageAndKind(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct, services: s =>
            s.Configure<NetEvolve.ForgeCMS.Templates.ForgeTemplateOptions>(o =>
                o.Registrations.Add(r =>
                    r.Use<NetEvolve.ForgeCMS.Abstractions.Templates.SiteLayout, HeadDumpSiteLayout>()
                )
            )
        );

        var form = await HeadSite.HeadAsync(host, "/search", ct: ct);
        var results = await HeadSite.HeadAsync(host, "/search", "q=needle", ct: ct);

        _ = await Assert.That(form).IsEqualTo(Of("Search", "Search"));
        _ = await Assert.That(results).IsEqualTo(Of("Search", "Search"));
    }

    [Test]
    public async Task NotFoundPage_GetsOnlyTitleSiteLanguageAndKind(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/no-such-page", ct: ct);

        _ = await Assert.That(head).IsEqualTo(Of("Synthetic Site", "NotFound"));
    }

    [Test]
    public async Task Draft_ForTheAnonymousVisitor_IsTheNotFoundHead(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var draft = await HeadSite.HeadAsync(host, "/draft", ct: ct);
        var unknown = await HeadSite.HeadAsync(host, "/no-such-page", ct: ct);

        _ = await Assert.That(draft).IsEqualTo(unknown);
    }

    [Test]
    public async Task Preview_IsMarkedDraft_AndHasNoAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, preview: true);

        var head = await HeadSite.HeadAsync(host, "/draft", headers: PreviewHost.Editor, ct: ct);

        _ = await Assert.That(head).IsEqualTo(Of("Draft page", "Page", desc: "Draft description", draft: true));
    }

    [Test]
    public async Task PublishedPage_IsNeverMarkedDraft(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, preview: true);

        var head = await HeadSite.HeadAsync(host, "/about", headers: PreviewHost.Editor, ct: ct);

        _ = await Assert.That(HeadSite.Line(head, "Draft")).IsEqualTo("False");
        _ = await Assert.That(HeadSite.Line(head, "Url")).IsEqualTo($"{Base}/about");
    }

    [Test]
    public async Task DescriptionFallsBackToTheSummary_NeverToTheBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var summary = await HeadSite.HeadAsync(host, "/summary", ct: ct);
        var blank = await HeadSite.HeadAsync(host, "/blank", ct: ct);
        var plain = await HeadSite.HeadAsync(host, "/plain", ct: ct);

        _ = await Assert.That(HeadSite.Line(summary, "Desc")).IsEqualTo("From the summary");
        _ = await Assert.That(HeadSite.Line(blank, "Desc")).IsEqualTo("Fallback");
        _ = await Assert.That(HeadSite.Line(plain, "Desc")).IsEmpty();
    }
}
