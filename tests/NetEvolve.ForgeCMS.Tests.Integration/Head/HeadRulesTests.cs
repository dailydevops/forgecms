namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using static HeadExpected;

/// <summary>Limits, cleaning and rejected values of the head model (WP-130g).</summary>
public class HeadRulesTests
{
    private static SeedPage Page(string name, string title, params (string Key, object? Value)[] meta) =>
        new($"pages/{name}.md", title, "x", HeadSite.Meta(meta));

    private static async Task<string> HeadOfAsync(
        string name,
        string title,
        (string Key, object? Value)[] meta,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, [Page(name, title, meta)]);
        return await HeadSite.HeadAsync(host, "/" + name, ct: ct);
    }

    [Test]
    public async Task Title_IsCleanedAndCutAt200(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var head = await HeadOfAsync("long", new string('t', 250), [], ct);
        var messy = await HeadOfAsync("messy", "  Tab\there\u0000 and\r\n  lines  ", [], ct);

        _ = await Assert.That(HeadSite.Line(head, "Title")).IsEqualTo(new string('t', 200));
        _ = await Assert.That(HeadSite.Line(messy, "Title")).IsEqualTo("Tab here and lines");
    }

    [Test]
    public async Task Title_WithoutVisibleText_IsTheSiteTitle(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var head = await HeadOfAsync("empty", "\u0001 \u0002", [], ct);

        _ = await Assert.That(HeadSite.Line(head, "Title")).IsEqualTo("Synthetic Site");
    }

    [Test]
    public async Task Description_IsCutAt300_OnATextElementBoundary(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var exact = new string('d', 300);

        var plain = await HeadOfAsync("a", "A", [("description", new string('d', 350))], ct);
        var kept = await HeadOfAsync("b", "B", [("description", exact)], ct);
        var emoji = await HeadOfAsync("c", "C", [("description", new string('d', 299) + "\U0001F44D")], ct);
        var combined = await HeadOfAsync("e", "E", [("description", new string('d', 299) + "e\u0301")], ct);

        _ = await Assert.That(HeadSite.Line(plain, "Desc")).IsEqualTo(exact);
        _ = await Assert.That(HeadSite.Line(kept, "Desc")).IsEqualTo(exact);
        _ = await Assert.That(HeadSite.Line(emoji, "Desc")).IsEqualTo(new string('d', 299));
        _ = await Assert.That(HeadSite.Line(combined, "Desc")).IsEqualTo(new string('d', 299));
    }

    [Test]
    public async Task Description_IsPlainText_NeverEncodedNorInterpreted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(
            ct,
            [Page("hostile", "H", ("description", "<script>alert(1)</script> & \"quotes\" **bold** [x](javascript:y)"))]
        );

        var response = await host.GetAsync("/hostile", cancellationToken: ct);

        _ = await Assert
            .That(HeadSite.Line(HeadSite.Dump(response.Body), "Desc"))
            .IsEqualTo("<script>alert(1)</script> & \"quotes\" **bold** [x](javascript:y)");
        // The layout of the test encodes what it writes, as every output has to.
        _ = await Assert.That(response.Body).DoesNotContain("<script>");
    }

    [Test]
    [Arguments(42)]
    [Arguments(true)]
    public async Task Description_NotAText_IsIgnoredSilently(object value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct, [Page("n", "N", ("description", value))]);

        var response = await host.GetAsync("/n", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(HeadSite.Line(HeadSite.Dump(response.Body), "Desc")).IsEmpty();
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Select(e => e.Message)
                    .Where(m => m.Contains("description", StringComparison.OrdinalIgnoreCase))
            )
            .IsEmpty();
    }

    [Test]
    [Arguments("/img/x.png", "https://example.test/img/x.png")]
    [Arguments("  /img/x.png  ", "https://example.test/img/x.png")]
    [Arguments("/img/a b.png", "")]
    [Arguments("http://cdn.example.org/x.png", "http://cdn.example.org/x.png")]
    [Arguments("https://cdn.example.org/x.png", "https://cdn.example.org/x.png")]
    [Arguments("javascript:alert(1)", "")]
    [Arguments("JaVaScRiPt:alert(1)", "")]
    [Arguments("data:image/png;base64,AAAA", "")]
    [Arguments("ftp://cdn.example.org/x.png", "")]
    [Arguments("//evil.example/x.png", "")]
    [Arguments("/img/a\\b.png", "")]
    [Arguments("/img/a\u0001.png", "")]
    [Arguments("/img/../secret.png", "")]
    [Arguments("/img/x.png?size=1", "")]
    [Arguments("/img/x.png#top", "")]
    [Arguments("img/x.png", "")]
    [Arguments("https://user:secret@cdn.example.org/x.png", "")]
    [Arguments("https:///x.png", "")]
    [Arguments("https://cdn.example.org/a b.png", "")]
    [Arguments("", "")]
    public async Task Image_AcceptsOnlySafeAddresses(string value, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var head = await HeadOfAsync("img", "I", [("image", value)], ct);

        _ = await Assert.That(HeadSite.Line(head, "Image")).IsEqualTo(expected);
    }

    [Test]
    public async Task Image_IsLimitedTo500Characters(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var exact = "/" + new string('a', 499);

        var kept = await HeadOfAsync("k", "K", [("image", exact)], ct);
        var longer = await HeadOfAsync("l", "L", [("image", exact + "a")], ct);
        var absolute = await HeadOfAsync("m", "M", [("image", "https://cdn.example.org/" + new string('a', 480))], ct);

        _ = await Assert.That(HeadSite.Line(kept, "Image")).IsEqualTo("https://example.test" + exact);
        _ = await Assert.That(HeadSite.Line(longer, "Image")).IsEmpty();
        _ = await Assert.That(HeadSite.Line(absolute, "Image")).IsEmpty();
    }

    [Test]
    public async Task Image_NotAText_IsIgnored(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var head = await HeadOfAsync("i", "I", [("image", 7)], ct);

        _ = await Assert.That(HeadSite.Line(head, "Image")).IsEmpty();
    }

    [Test]
    [Arguments("2026-04-01", "2026-04-01T00:00:00Z")]
    [Arguments("2026-04-01T10:00:00+02:00", "2026-04-01T08:00:00Z")]
    [Arguments("yesterday", "")]
    [Arguments("", "")]
    [Arguments(42, "")]
    public async Task Updated_IsTheModifiedDate_WhenItIsADate(object value, string expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var head = await HeadOfAsync("u", "U", [("updated", value)], ct);

        _ = await Assert.That(HeadSite.Line(head, "Modified")).IsEqualTo(expected);
    }

    [Test]
    public async Task Authors_AreLimitedToTenNames_OfAtMost100Characters(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var ids = Enumerable.Range(1, 12).Select(n => $"a{n:00}").ToList();
        List<SeedPage> pages =
        [
            new(
                "posts/many.md",
                "Many",
                "x",
                HeadSite.Meta(("authors", HeadSite.L(ids.Cast<object?>().ToArray()))),
                StandardSite.Day
            ),
            .. ids.Select(id => new SeedPage(
                $"authors/{id}.md",
                id,
                "x",
                HeadSite.Meta(("name", id == "a01" ? new string('n', 100) : $"Name {id}"))
            )),
        ];
        await using var host = await HeadSite.StartAsync(ct, pages);

        var head = await HeadSite.HeadAsync(host, "/posts/many", ct: ct);

        var names = HeadSite.Line(head, "Authors").Split(';');
        _ = await Assert.That(names).Count().IsEqualTo(10);
        _ = await Assert.That(names[0]).IsEqualTo(new string('n', 100));
        _ = await Assert.That(names[9]).IsEqualTo("Name a10");
    }

    [Test]
    public async Task Authors_OnAPage_AreEmpty_AndUnknownAuthorsAreLeftOut(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>
        {
            Page("by", "By", ("authors", HeadSite.L("jane"))),
            new("posts/p.md", "P", "x", HeadSite.Meta(("authors", HeadSite.L("nobody", "jane"))), StandardSite.Day),
            new("authors/jane.md", "jane", "x", HeadSite.Meta(("name", "Jane Doe"))),
        };
        await using var host = await HeadSite.StartAsync(ct, pages);

        var page = await HeadSite.HeadAsync(host, "/by", ct: ct);
        var post = await HeadSite.HeadAsync(host, "/posts/p", ct: ct);

        _ = await Assert.That(HeadSite.Line(page, "Authors")).IsEmpty();
        _ = await Assert.That(HeadSite.Line(post, "Authors")).IsEqualTo("Jane Doe");
    }

    [Test]
    public async Task Breadcrumbs_AreLimitedToTenItems_AndTitlesTo200Characters(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var folders = Enumerable.Range(1, 12).Select(n => $"f{n}").ToList();
        var pages = new List<SeedPage> { new("posts/_index.md", new string('p', 250), "x") };
        for (var depth = 1; depth <= folders.Count; depth++)
        {
            pages.Add(new($"pages/{string.Join('/', folders.Take(depth))}/_index.md", $"Level {depth}", "x"));
        }

        pages.Add(new($"pages/{string.Join('/', folders)}/deep.md", "Deep", "x"));
        pages.Add(new("posts/long.md", "Long", "x", null, StandardSite.Day));
        await using var host = await HeadSite.StartAsync(ct, pages);

        var deep = (await HeadSite.HeadAsync(host, "/" + string.Join('/', folders) + "/deep", ct: ct))
            .Split('\n')
            .First(l => l.StartsWith("Crumbs=", StringComparison.Ordinal))[7..]
            .Split(';');
        var post = HeadSite.Line(await HeadSite.HeadAsync(host, "/posts/long", ct: ct), "Crumbs").Split(';');

        _ = await Assert.That(deep).Count().IsEqualTo(10);
        _ = await Assert.That(deep[0]).IsEqualTo(Home);
        _ = await Assert.That(deep[^1]).EndsWith("/deep");
        _ = await Assert.That(deep[1]).StartsWith("Level 1|");
        _ = await Assert.That(post[1]).IsEqualTo(new string('p', 200) + $"|{Base}/posts/");
    }

    [Test]
    public async Task Feeds_AreOmitted_WhenRealContentOwnsTheAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>
        {
            Page("plain", "Plain"),
            Page("own-rss", "Own RSS", ("permalink", "/rss.xml")),
        };
        await using var host = await HeadSite.StartAsync(ct, pages);

        var head = await HeadSite.HeadAsync(host, "/plain", ct: ct);

        _ = await Assert
            .That(HeadSite.Line(head, "Feeds"))
            .IsEqualTo("Atom|https://example.test/feed.xml|Synthetic Site");
    }

    [Test]
    public async Task Feeds_AreOmitted_WhenContentOwnsBothAddresses_ButNotForADraftThatDoes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var pages = new List<SeedPage>
        {
            Page("plain", "Plain"),
            Page("own-rss", "Own RSS", ("permalink", "/rss.xml")),
            Page("own-atom", "Own Atom", ("permalink", "/feed.xml")),
        };
        await using var both = await HeadSite.StartAsync(ct, pages);
        await using var draft = await HeadSite.StartAsync(
            ct,
            [Page("plain", "Plain"), Page("own-rss", "Own RSS", ("permalink", "/rss.xml"), ("draft", true))]
        );

        var owned = await HeadSite.HeadAsync(both, "/plain", ct: ct);
        var free = await HeadSite.HeadAsync(draft, "/plain", ct: ct);

        _ = await Assert.That(HeadSite.Line(owned, "Feeds")).IsEmpty();
        _ = await Assert.That(HeadSite.Line(free, "Feeds")).IsEqualTo(Feeds);
    }

    [Test]
    public async Task SingleLanguageSite_KeepsTheCanonicalAddressEmpty_ButHasTheSelfAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await HeadSite.StartAsync(ct);

        var head = await HeadSite.HeadAsync(host, "/about", ct: ct);

        _ = await Assert.That(HeadSite.Line(head, "Canonical")).IsEmpty();
        _ = await Assert.That(HeadSite.Line(head, "Alternates")).IsEmpty();
        _ = await Assert.That(HeadSite.Line(head, "Url")).IsEqualTo($"{Base}/about");
    }
}
