namespace NetEvolve.ForgeCMS.Tests.Unit.ReadingAids;

using NetEvolve.ForgeCMS.Tests.Unit.Site;

public class ReadingAidsSiteTests
{
    private static Seed Post(string name, int day, Dictionary<string, object?> meta, string body = "text") =>
        new($"posts/{name}.md", name.ToUpperInvariant(), body, meta, SiteHost.Day.AddDays(day));

    private static async Task<(SiteHost Host, Func<string, Task<string>> Page)> StartAsync(
        CancellationToken ct,
        params Seed[] pages
    )
    {
        ct.ThrowIfCancellationRequested();
        var host = await SiteHost.StartAsync(pages, ct: ct);
        return (host, async path => (await host.GetAsync(path, ct)).Body);
    }

    private static int At(string html, string text) => html.IndexOf(text, StringComparison.Ordinal);

    [Test]
    public async Task Series_ListsItsMembersInOrderAndMarksTheCurrentOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, page) = await StartAsync(
            ct,
            Post("one", 3, new() { ["series"] = "Guide", ["seriesOrder"] = 1 }),
            Post("two", 2, new() { ["series"] = "Guide", ["seriesOrder"] = "2" }),
            Post("alone", 1, new() { ["series"] = "Other" })
        );
        await using var owned = host;

        var html = await page("/posts/two");

        var series = html[At(html, "forge-series")..];
        series = series[..At(series, "</ol>")];
        _ = await Assert.That(series).Contains("Guide");
        _ = await Assert.That(At(series, "ONE")).IsLessThan(At(series, "TWO"));
        _ = await Assert.That(series).Contains("aria-current");
        _ = await Assert.That(series).Contains("href=\"/posts/one\"");
        _ = await Assert.That(await page("/posts/alone")).DoesNotContain("forge-series");
    }

    [Test]
    public async Task Navigation_LinksTheNeighboursByDate(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, page) = await StartAsync(ct, Post("a", 1, []), Post("b", 2, []), Post("c", 3, []));
        await using var owned = host;

        var first = await page("/posts/a");
        var last = await page("/posts/c");

        _ = await Assert.That(first).Contains("<a href=\"/posts/b\" rel=\"next\">B</a>");
        _ = await Assert.That(first).DoesNotContain("rel=\"prev\"");
        _ = await Assert.That(last).Contains("<a href=\"/posts/b\" rel=\"prev\">B</a>");
        _ = await Assert.That(last).DoesNotContain("rel=\"next\"");
    }

    [Test]
    public async Task Related_RanksBySharedTagsThenDateAndLeavesOutDrafts(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        static Dictionary<string, object?> Tags(params string[] tags) => new() { ["tags"] = tags };
        var draft = Tags("x", "y");
        draft["draft"] = true;
        var (host, page) = await StartAsync(
            ct,
            Post("current", 9, Tags("x", "y")),
            Post("one-old", 1, Tags("x")),
            Post("one-new", 2, Tags("y")),
            Post("both", 0, Tags("x", "y")),
            Post("none", 5, Tags("z")),
            Post("draft", 6, draft)
        );
        await using var owned = host;

        var html = await page("/posts/current");

        var related = html[At(html, "forge-related")..];
        related = related[..At(related, "</section>")];
        _ = await Assert.That(At(related, "BOTH")).IsLessThan(At(related, "ONE-NEW"));
        _ = await Assert.That(At(related, "ONE-NEW")).IsLessThan(At(related, "ONE-OLD"));
        _ = await Assert.That(related).DoesNotContain("NONE");
        _ = await Assert.That(related).DoesNotContain("DRAFT");
        _ = await Assert.That(related).DoesNotContain("CURRENT");
    }

    [Test]
    public async Task TableOfContents_NeedsTheFlagAndTwoHeadings(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, page) = await StartAsync(
            ct,
            new Seed("pages/toc.md", "Toc", "## Alpha\n\n## Beta", new() { ["showToc"] = true }),
            new Seed("pages/text.md", "Text", "## Alpha\n\n## Beta", new() { ["showToc"] = "True" }),
            new Seed("pages/one.md", "One", "## Alpha", new() { ["showToc"] = true }),
            new Seed("pages/off.md", "Off", "## Alpha\n\n## Beta")
        );
        await using var owned = host;

        var toc = await page("/toc");

        _ = await Assert.That(toc).Contains("href=\"#alpha\"");
        _ = await Assert.That(toc).Contains("href=\"#beta\"");
        _ = await Assert.That(await page("/text")).Contains("href=\"#beta\"");
        _ = await Assert.That(await page("/one")).DoesNotContain("href=\"#alpha\"");
        _ = await Assert.That(await page("/off")).DoesNotContain("href=\"#alpha\"");
        _ = await Assert.That(toc).DoesNotContain("min read");
    }

    [Test]
    public async Task ReadingTime_CountsTheWordsOfAPost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (host, page) = await StartAsync(ct, Post("long", 1, [], string.Join(' ', Enumerable.Repeat("word", 650))));
        await using var owned = host;

        _ = await Assert.That(await page("/posts/long")).Contains("4 min read");
    }
}
