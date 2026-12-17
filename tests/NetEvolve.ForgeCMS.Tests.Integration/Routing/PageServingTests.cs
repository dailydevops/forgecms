namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.Extensions.Logging;

public class PageServingTests
{
    private static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? pages = null,
        Action<ForgeCmsOptions>? options = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages ?? StandardSite.Pages(),
            options,
            cancellationToken: ct
        );

    [Test]
    public async Task Page_Published_Answers200WithExpectedHtml(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Header("Content-Type")).IsEqualTo("text/html; charset=utf-8");
        _ = await Assert.That(response.Body).StartsWith("<!DOCTYPE html><html lang=\"en-US\">");
        _ = await Assert.That(response.Body).Contains("<title>About us</title>");
        _ = await Assert.That(response.Body).Contains("<h1>About us</h1>");
        _ = await Assert.That(response.Body).Contains("<strong>world</strong>");
    }

    [Test]
    public async Task Page_Directive_IsExpandedByTheThemeComponent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<aside class=\"note\" data-kind=\"warning\">");
        _ = await Assert.That(response.Body).Contains("Careful");
        _ = await Assert.That(response.Body).DoesNotContain("forge-directive");
    }

    [Test]
    public async Task Post_Published_RendersWithDate(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/posts/post-1", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<article class=\"post\"><h1>Post 1</h1><time>2026-03-02</time>");
    }

    [Test]
    public async Task Post_WithoutDate_OmitsTheDate(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([new SeedPage("posts/undated.md", "Undated", "x")], ct: ct);

        var response = await host.GetAsync("/posts/undated", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).DoesNotContain("<time>");
    }

    [Test]
    public async Task Page_StartPage_HasAnEmptyPageTitle(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<title></title>").And.Contains("<h1>Synthetic Site</h1>");
        _ = await Assert.That(response.Body).Contains("Start page body");
    }

    [Test]
    public async Task Page_WithoutTitle_HasAnEmptyPageTitle(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([new SeedPage("pages/blank.md", " ", "x")], ct: ct);

        var response = await host.GetAsync("/blank", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<title></title>").And.Contains("<h1>Synthetic Site</h1>");
    }

    [Test]
    public async Task UnknownPath_Answers404WithTheNotFoundSlot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/nothing/here", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).Contains("<title></title>");
        _ = await Assert.That(response.Body).Contains("<h1>Not found</h1>");
        _ = await Assert.That(response.Body).Contains("<p class=\"path\">/nothing/here</p>");
        _ = await Assert.That(response.Header("Cache-Control")).IsEqualTo("no-store");
    }

    [Test]
    public async Task NotFound_RequestedPath_IsShownAsEncodedText(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/<script>alert(1)</script>", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).DoesNotContain("<script>");
        _ = await Assert.That(response.Body).Contains("&lt;script&gt;alert(1)&lt;/script&gt;");
    }

    [Test]
    public async Task SiteWithoutStartContent_Answers404AtTheRoot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            [StandardSite.Collections()[1]],
            [.. StandardSite.Pages().Where(p => p.Path.StartsWith("posts/", StringComparison.Ordinal))],
            cancellationToken: ct
        );

        var response = await host.GetAsync("/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Menus_ListCollectionsByPlace_LinkingTheOverview(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        var header = Between(response.Body, "<header>", "</header>");
        var sidebar = Between(response.Body, "<aside>", "</aside>");
        var footer = Between(response.Body, "<footer>", "</footer>");
        _ = await Assert.That(header).Contains("<a href=\"/posts/\">All posts</a>");
        _ = await Assert.That(sidebar).Contains("<a href=\"/posts/\">All posts</a>");
        _ = await Assert.That(footer).DoesNotContain("/posts");
        _ = await Assert.That(footer).Contains("<a href=\"/\">Welcome</a>");
        _ = await Assert.That(header).DoesNotContain("href=\"/\"");
    }

    [Test]
    public async Task Slot_FrontMatterOverridesTheCollectionDefault(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("posts/plain.md", "Plain", "x", StandardSite.Meta(("slot", "PageLayout")))],
            ct: ct
        );

        var response = await host.GetAsync("/posts/plain", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<article class=\"page\">");
    }

    [Test]
    [Arguments("NoSuchSlot")]
    [Arguments("TestPageLayout")]
    [Arguments("pagelayout")]
    public async Task Slot_UnknownName_FallsBackToPageLayoutAndWarns(string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [new SeedPage("posts/odd.md", "Odd", "x", StandardSite.Meta(("slot", name)))],
            ct: ct
        );

        var response = await host.GetAsync("/posts/odd", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<article class=\"page\">");
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("PageLayout is used", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task Overview_RendersPostListWithIntroAndEntries(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<title>All posts</title>");
        _ = await Assert.That(response.Body).Contains("<div class=\"intro\"><p>Intro <strong>text</strong></p>");
        _ = await Assert.That(response.Body).Contains("<a href=\"/posts/post-5\">Post 5</a>");
        _ = await Assert.That(response.Body).Contains("<p>Summary 5</p>");
        _ = await Assert.That(response.Body).Contains("<a href=\"/posts/post-4\">Post 4</a>");
        _ = await Assert.That(response.Body).DoesNotContain("Post 3");
        _ = await Assert.That(response.Body).Contains("Page 1 of 3");
    }

    [Test]
    public async Task Overview_WithoutSummary_HasEmptySummary(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync([new SeedPage("posts/a.md", "A", "x", null, StandardSite.Day)], ct: ct);

        var response = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<a href=\"/posts/a\">A</a><time>2026-03-01</time><p></p>");
    }

    [Test]
    public async Task Overview_Drafts_AreNotListed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage("posts/live.md", "Live", "x", null, StandardSite.Day),
                new SeedPage(
                    "posts/wip.md",
                    "Work in progress",
                    "x",
                    StandardSite.Meta(("draft", true)),
                    StandardSite.Day
                ),
            ],
            ct: ct
        );

        var response = await host.GetAsync("/posts/", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("Live");
        _ = await Assert.That(response.Body).DoesNotContain("Work in progress");
    }

    [Test]
    public async Task ContentFromFrontMatterAndConfiguration_IsEncoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            [
                new SeedPage(
                    "posts/x.md",
                    "<img src=x onerror=alert(1)>",
                    "b",
                    StandardSite.Meta(("summary", "<script>1</script>")),
                    StandardSite.Day
                ),
            ],
            ct: ct
        );

        var overview = await host.GetAsync("/posts/", cancellationToken: ct);
        var page = await host.GetAsync("/posts/x", cancellationToken: ct);

        _ = await Assert.That(overview.Body).DoesNotContain("<script>").And.DoesNotContain("<img src=x");
        _ = await Assert.That(overview.Body).Contains("&lt;script&gt;1&lt;/script&gt;");
        _ = await Assert.That(page.Body).DoesNotContain("<img src=x");
    }

    private static string Between(string text, string start, string end)
    {
        var a = text.IndexOf(start, StringComparison.Ordinal) + start.Length;
        return text[a..text.IndexOf(end, a, StringComparison.Ordinal)];
    }
}
