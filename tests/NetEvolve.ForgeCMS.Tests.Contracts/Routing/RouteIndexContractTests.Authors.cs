namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using System.Text.Json;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Author profiles (WP-214): the folder <c>authors</c>, the addresses <c>/authors/</c> and the author listings.</summary>
public abstract partial class RouteIndexContractTests
{
    private static RouteSeedFile Author(string id, params (string Key, object? Value)[] extra) =>
        F($"authors/{id}.md", [("name", $"Name of {id}"), .. extra]);

    private static (string, object?) By(params string[] ids) => ("authors", L([.. ids]));

    [Test]
    public async Task Authors_Page_ListsExactlyThePublishedItemsThatNameTheAuthor()
    {
        var index = await Make(
            [Posts, Pages],
            [
                Author("jane-doe"),
                Author("joe"),
                F("posts/a.md", By("jane-doe"), ("date", DayOf(2))),
                F("posts/b.md", By("jane-doe", "joe"), ("draft", true)),
                F("posts/c.md", By("joe")),
                F("posts/d.md", ("authors", "jane-doe"), ("date", DayOf(3))),
                F("posts/e.md", ("author", "Name of jane-doe")),
                F("posts/f.md", By("jane-doe"), ("publishAt", "2099-01-01T00:00:00Z")),
                F("pages/p.md", By("jane-doe"), ("date", DayOf(1))),
                F("posts/wip/_index.md", ("cascade", Fm(("draft", true)))),
                F("posts/wip/g.md", By("jane-doe")),
                F("posts/dup.md", By("jane-doe")),
                F("pages/posts/dup.md", By("jane-doe")),
            ]
        );

        var listing = await index.GetAuthorItemsAsync("jane-doe", 1, 10, default);

        _ = await Assert.That(listing).IsNotNull();
        _ = await Assert.That(Paths(listing!.Items)).IsEquivalentTo(["posts/d.md", "posts/a.md", "pages/p.md"]);
        _ = await Assert.That(listing.Items.TotalCount).IsEqualTo(3);
        _ = await Assert.That(listing.Author.Count).IsEqualTo(3);
        _ = await Assert.That(listing.Author.Name).IsEqualTo("Name of jane-doe");
        _ = await Assert.That((await index.GetAuthorItemsAsync("joe", 1, 10, default))!.Items.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Authors_Listing_PagesAndRejectsBadArguments()
    {
        var index = await Make(
            [Posts],
            [
                Author("jane-doe"),
                .. Enumerable.Range(1, 5).Select(n => F($"posts/p{n}.md", By("jane-doe"), ("date", DayOf(n)))),
            ]
        );

        var second = await index.GetAuthorItemsAsync("jane-doe", 2, 2, default);
        var beyond = await index.GetAuthorItemsAsync("jane-doe", 9, 2, default);

        _ = await Assert.That(Paths(second!.Items)).IsEquivalentTo(["posts/p3.md", "posts/p2.md"]);
        _ = await Assert.That(second.Items.TotalCount).IsEqualTo(5);
        _ = await Assert.That(beyond!.Items.Paths).IsEmpty();
        _ = await Assert.That(beyond.Items.TotalCount).IsEqualTo(5);
        _ = await Assert.That(await index.GetAuthorItemsAsync("nobody", 1, 2, default)).IsNull();
        _ = await Assert.ThrowsAsync<ArgumentNullException>(async () =>
            await index.GetAuthorItemsAsync(null!, 1, 2, default)
        );
        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await index.GetAuthorItemsAsync("jane-doe", 0, 2, default)
        );
        _ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await index.GetAuthorItemsAsync("jane-doe", 1, 101, default)
        );
    }

    [Test]
    public async Task Authors_Addresses_ResolveToAuthorRoutesAndRedirectWithoutTheSlash()
    {
        var index = await Make([Posts], [Author("jane-doe"), Author("joe")]);

        var page = await Expect<AuthorRoute>(index, "/authors/jane-doe/");
        var overview = await Expect<AuthorOverviewRoute>(index, "/authors/");
        var redirect = await Expect<RouteRedirect>(index, "/authors/jane-doe");
        var overviewRedirect = await Expect<RouteRedirect>(index, "/authors");

        _ = await Assert.That(page.Id).IsEqualTo("jane-doe");
        _ = await Assert.That(page.Name).IsEqualTo("Name of jane-doe");
        _ = await Assert.That(page.Language).IsNull();
        _ = await Assert.That(overview.Language).IsNull();
        _ = await Assert.That(redirect.Target).IsEqualTo("/authors/jane-doe/");
        _ = await Assert.That(redirect.IsDraft).IsFalse();
        _ = await Assert.That(overviewRedirect.Target).IsEqualTo("/authors/");
        _ = await Assert.That(await index.ResolveAsync("/authors/unknown/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/authors/jane-doe//", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/authors/Jane-Doe/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/authors/jane-doe/page/2/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert
            .That((await index.GetAuthorsAsync(default)).Select(a => a.Id))
            .IsEquivalentTo(["jane-doe", "joe"]);
    }

    [Test]
    public async Task Authors_WithoutAProfile_HaveNoOverviewAndNoPage()
    {
        var index = await Make([Posts], [F("posts/a.md", By("jane-doe"))]);

        _ = await Assert.That(await index.ResolveAsync("/authors/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/authors", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/authors/jane-doe/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.GetAuthorsAsync(default)).IsEmpty();
        _ = await Assert.That(await index.GetAuthorItemsAsync("jane-doe", 1, 10, default)).IsNull();
    }

    [Test]
    public async Task Authors_ProfileFiles_AreNotServedAsPagesAndHaveNoAddress()
    {
        var index = await Make(
            [Pages, Flat],
            [Author("jane-doe"), F("authors/_index.md"), F("authors/index.md", ("name", "Index"))]
        );

        _ = await Assert.That(await index.ResolveAsync("/jane-doe", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/authors/jane-doe/", default)).IsNotTypeOf<PageRoute>();
        _ = await Assert.That(await index.GetAddressAsync(new("authors/jane-doe.md"), default)).IsNull();
        _ = await Assert.That((await index.GetAuthorsAsync(default)).Select(a => a.Id)).IsEquivalentTo(["jane-doe"]);
    }

    [Test]
    public async Task Authors_ADraftOrScheduledProfile_IsIndistinguishableFromAMissingOne()
    {
        var index = await Make(
            [Posts],
            [
                Author("draft-one", ("draft", true)),
                Author("later", ("publishAt", "2099-01-01T00:00:00Z")),
                F("posts/a.md", By("draft-one", "later")),
            ]
        );
        var missing = await Make([Posts], [F("posts/a.md", By("draft-one", "later"))]);

        foreach (
            var address in new[]
            {
                "/authors/draft-one/",
                "/authors/draft-one",
                "/authors/later/",
                "/authors/",
                "/authors",
            }
        )
        {
            _ = await Assert.That(await index.ResolveAsync(address, default)).IsTypeOf<RouteNotFound>();
            _ = await Assert
                .That((await missing.ResolveAsync(address, default)).GetType())
                .IsEqualTo(typeof(RouteNotFound));
        }

        _ = await Assert.That(await index.GetAuthorItemsAsync("draft-one", 1, 10, default)).IsNull();
        _ = await Assert.That(await index.GetAuthorItemsAsync("later", 1, 10, default)).IsNull();
        _ = await Assert.That(await index.GetAuthorsAsync(default)).IsEmpty();
    }

    [Test]
    public async Task Authors_RealContentAtTheAddress_Wins()
    {
        var index = await Make(
            [Pages, Posts],
            [
                Author("jane-doe"),
                Author("joe"),
                F("pages/authors/jane-doe.md", ("title", "Real")),
                F("posts/a.md", By("jane-doe", "joe")),
            ]
        );

        var real = await Expect<PageRoute>(index, "/authors/jane-doe");
        _ = await Assert.That(real.Path.Value).IsEqualTo("pages/authors/jane-doe.md");
        _ = await Assert.That(await index.GetAuthorItemsAsync("jane-doe", 1, 10, default)).IsNull();
        _ = await Assert.That((await index.GetAuthorsAsync(default)).Select(a => a.Id)).IsEquivalentTo(["joe"]);
        _ = await Expect<AuthorRoute>(index, "/authors/joe/");

        // The folder of the real page has an automatic section overview, which owns the overview address.
        _ = await Expect<SectionOverviewRoute>(index, "/authors/");
    }

    [Test]
    public async Task Authors_RealContentAtTheOverview_Wins_AndTheAuthorPagesStay()
    {
        var index = await Make([Pages], [Author("joe"), F("pages/authors/index.md", ("title", "Team"))]);

        var real = await Expect<PageRoute>(index, "/authors/");

        _ = await Assert.That(real.Path.Value).IsEqualTo("pages/authors/index.md");
        _ = await Expect<AuthorRoute>(index, "/authors/joe/");
    }

    [Test]
    public async Task Authors_UnknownInvalidAndTooManyIdentifiers_NeverBreakTheListing()
    {
        var many = Enumerable.Range(1, 12).Select(n => $"x{n}").ToArray();
        var index = await Make(
            [Posts],
            [
                Author("jane-doe"),
                F("posts/a.md", By("ghost", "Bad Id", "../jane-doe", "jane-doe")),
                F("posts/b.md", ("authors", Fm(("a", "b")))),
                F("posts/c.md", ("authors", L(5, null, "", "jane-doe"))),
                F("posts/d.md", By([.. many, "jane-doe"])),
                F("posts/e.md", By("jane-doe", "jane-doe")),
            ]
        );

        var listing = await index.GetAuthorItemsAsync("jane-doe", 1, 10, default);

        _ = await Assert.That(Paths(listing!.Items)).IsEquivalentTo(["posts/a.md", "posts/c.md", "posts/e.md"]);
        _ = await Assert.That(await index.GetAuthorItemsAsync("ghost", 1, 10, default)).IsNull();
        _ = await Assert.That(await index.GetAuthorItemsAsync("x1", 1, 10, default)).IsNull();
    }

    [Test]
    public async Task Authors_HostileProfileValues_AreNeverPublishedAsMarkupOrUnsafeAddresses()
    {
        var index = await Make(
            [Posts],
            [
                F(
                    "authors/jane-doe.md",
                    ("name", "<img src=x onerror=alert(1)>\u0007Jane"),
                    ("bio", "<script>alert(1)</script>\u202E\nSecond"),
                    ("avatar", "https://evil.example/a.png"),
                    ("owner", "subject-12345"),
                    ("secret", "hidden-value"),
                    (
                        "links",
                        L(
                            Fm(("title", "ok"), ("url", "https://example.org/jane")),
                            Fm(("title", "mail"), ("url", "mailto:jane@example.org")),
                            Fm(("title", "js"), ("url", "javascript:alert(1)")),
                            Fm(("title", "data"), ("url", "data:text/html,x")),
                            Fm(("title", "rel"), ("url", "/relative"))
                        )
                    )
                ),
                F("authors/Joe Smith.md", ("name", "Joe"), ("avatar", "/assets/../etc/passwd")),
                F("authors/big.md", ("name", new string('n', 101))),
                F("authors/noname.md"),
                F("authors/sub/deep.md", ("name", "Deep")),
                F("authors/Ünï.md", ("name", "Unicode"), ("avatar", "/assets/uni.png")),
            ]
        );

        var authors = await index.GetAuthorsAsync(default);
        var jane = authors.Single(a => a.Id == "jane-doe");

        _ = await Assert.That(authors.Select(a => a.Id)).IsEquivalentTo(["jane-doe", "joe-smith", "ünï"]);
        _ = await Assert.That(jane.Name).IsEqualTo("<img src=x onerror=alert(1)>Jane");
        _ = await Assert.That(jane.Bio).IsEqualTo("<script>alert(1)</script>\nSecond");
        _ = await Assert.That(jane.Avatar).IsNull();
        _ = await Assert.That(jane.Links.Select(l => l.Url.AbsoluteUri)).IsEquivalentTo(["https://example.org/jane"]);
        _ = await Assert.That(authors.Single(a => a.Id == "joe-smith").Avatar).IsNull();
        _ = await Assert.That(authors.Single(a => a.Id == "ünï").Avatar!.OriginalString).IsEqualTo("/assets/uni.png");
        var json = JsonSerializer.Serialize(authors);
        _ = await Assert.That(json).DoesNotContain("subject-12345");
        _ = await Assert.That(json).DoesNotContain("hidden-value");
        _ = await Assert.That(json).DoesNotContain("authors/");
        _ = await Assert.That(json).DoesNotContain(".md");
        _ = await Assert.That(await index.ResolveAsync("/authors/big/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/authors/deep/", default)).IsTypeOf<RouteNotFound>();
    }

    [Test]
    public async Task Authors_MoreThan1000Profiles_TheRestIsIgnored()
    {
        var files = Enumerable.Range(1, 1001).Select(n => Author($"a{n:0000}")).ToList();
        var index = await Make([Posts], files);

        _ = await Assert.That((await index.GetAuthorsAsync(default)).Count).IsEqualTo(1000);
        _ = await Expect<AuthorRoute>(index, "/authors/a1000/");
        _ = await Assert.That(await index.ResolveAsync("/authors/a1001/", default)).IsTypeOf<RouteNotFound>();
    }

    [Test]
    public async Task Authors_TheFolderOfAConfiguredCollection_IsTheProfileFolder()
    {
        var folder = new RouteSeedSource("team", "authors", "/team/{slug}");
        var index = await Make([folder, Posts], [Author("jane-doe"), F("posts/a.md", By("jane-doe"))]);

        _ = await Assert.That(await index.ResolveAsync("/team/jane-doe", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert
            .That((await index.GetAuthorItemsAsync("jane-doe", 1, 10, default))!.Items.TotalCount)
            .IsEqualTo(1);
        _ = await Expect<AuthorRoute>(index, "/authors/jane-doe/");
    }
}
