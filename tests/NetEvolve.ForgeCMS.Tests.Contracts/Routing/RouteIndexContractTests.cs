namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using TUnit.Assertions.Enums;

/// <summary>
/// Contract every <see cref="IContentRouteIndex"/> implementation must pass. It covers the lookup table of the
/// concept (section 4.3) case by case, the worked example (4.8) and the handling of untrusted request paths.
/// To run it against an implementation, derive a concrete test class and override <see cref="CreateAsync"/>;
/// TUnit runs the inherited tests. Each test builds its own index from the given collections and files.
/// </summary>
public abstract partial class RouteIndexContractTests
{
    private static readonly RouteSeedSource Pages = new("pages", "pages", "/{path}");
    private static readonly RouteSeedSource Posts = new("posts", "posts", "/posts/{slug}");
    private static readonly RouteSeedSource Flat = new("flat", "flat", "/{slug}");

    /// <summary>Creates an index over the given collections and files.</summary>
    /// <param name="collections">The collections, in configuration order.</param>
    /// <param name="files">The files below the content root.</param>
    /// <param name="reserved">The reserved prefixes the host hands to the index (the fixed ones and its own).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The index under test.</returns>
    protected abstract ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        ReservedPrefixSet reserved,
        CancellationToken ct
    );

    // Lookup table of section 4.3, rank by rank.

    [Test]
    public async Task Rank1_IndexMdInFolder_ServesPageAtFolderUrl()
    {
        var index = await Make([Pages], [F("pages/docs/getting-started/index.md", ("title", "Start"))]);

        var page = await Expect<PageRoute>(index, "/docs/getting-started/");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/docs/getting-started/index.md");
        _ = await Assert.That(page.Collection).IsEqualTo("pages");
        _ = await Assert.That(page.Metadata["title"]).IsEqualTo("Start");
    }

    [Test]
    public async Task Rank1_RootIndexMd_ServesRoot()
    {
        var index = await Make([Pages], [F("pages/index.md")]);

        var page = await Expect<PageRoute>(index, "/");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/index.md");
    }

    [Test]
    public async Task Rank2_PlainMd_ServesPage()
    {
        var index = await Make([Pages], [F("pages/about.md"), F("pages/docs/configuration.md")]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).Path.Value).IsEqualTo("pages/about.md");
        _ = await Assert
            .That((await Expect<PageRoute>(index, "/docs/configuration")).Path.Value)
            .IsEqualTo("pages/docs/configuration.md");
    }

    [Test]
    public async Task Rank1BeatsRank2_OnlyIndexMdServesTheUrl()
    {
        var index = await Make([Pages], [F("pages/about.md"), F("pages/about/index.md")]);

        var page = await Expect<PageRoute>(index, "/about/");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/about/index.md");
    }

    [Test]
    public async Task Rank2BeatsRank3_PageWinsOverSectionOverview()
    {
        var index = await Make(
            [Pages],
            [F("pages/docs.md"), F("pages/docs/_index.md", ("title", "Docs")), F("pages/docs/a.md")]
        );

        var page = await Expect<PageRoute>(index, "/docs");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/docs.md");
    }

    [Test]
    public async Task Rank3_SectionFile_ServesOverviewWithSectionData()
    {
        var index = await Make(
            [Pages],
            [
                new RouteSeedFile("pages/docs/_index.md", Fm(("title", "Documentation")), "Everything you need."),
                F("pages/docs/a.md"),
            ]
        );

        var overview = await Expect<SectionOverviewRoute>(index, "/docs/");

        _ = await Assert.That(overview.Collection).IsEqualTo("pages");
        _ = await Assert.That(overview.Folder.Value).IsEqualTo("pages/docs");
        _ = await Assert.That(overview.Title).IsEqualTo("Documentation");
        _ = await Assert.That(overview.Section).IsNotNull();
        _ = await Assert.That(overview.Section!.Path.Value).IsEqualTo("pages/docs/_index.md");
        _ = await Assert.That(overview.Section.Body).IsEqualTo("Everything you need.");
        _ = await Assert.That(overview.Section.FrontMatter["title"]).IsEqualTo("Documentation");
    }

    [Test]
    public async Task Rank3_FolderWithPagesBelow_ServesAutomaticOverviewWithDefaultTitle()
    {
        var index = await Make([Pages], [F("pages/getting-started/deep_dive/a.md")]);

        var outer = await Expect<SectionOverviewRoute>(index, "/getting-started/");
        var inner = await Expect<SectionOverviewRoute>(index, "/getting-started/deep_dive/");

        _ = await Assert.That(outer.Title).IsEqualTo("Getting started");
        _ = await Assert.That(outer.Folder.Value).IsEqualTo("pages/getting-started");
        _ = await Assert.That(outer.Section).IsNull();
        _ = await Assert.That(inner.Title).IsEqualTo("Deep dive");
        _ = await Assert.That(inner.Folder.Value).IsEqualTo("pages/getting-started/deep_dive");
    }

    [Test]
    public async Task Rank3_CollectionRootWithoutIndexMd_ServesOverviewTitledWithCollectionName()
    {
        var index = await Make([Pages], [F("pages/a.md")]);

        var overview = await Expect<SectionOverviewRoute>(index, "/");

        _ = await Assert.That(overview.Title).IsEqualTo("pages");
        _ = await Assert.That(overview.Folder.Value).IsEqualTo("pages");
    }

    [Test]
    public async Task Rank3_SectionFileBesideIndexMd_ServesPageWithSectionData()
    {
        var index = await Make(
            [Pages],
            [F("pages/docs/index.md"), new RouteSeedFile("pages/docs/_index.md", Fm(("title", "Docs")), "Intro")]
        );

        var page = await Expect<PageRoute>(index, "/docs/");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/docs/index.md");
        _ = await Assert.That(page.Section!.Body).IsEqualTo("Intro");
    }

    [Test]
    public async Task Rank3_SectionFileWithoutAnyPage_ServesNothing()
    {
        var index = await Make([Pages], [F("pages/docs/_index.md", ("title", "Docs"))]);

        _ = await Assert.That(await index.ResolveAsync("/docs", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task Rank3_FolderWithOnlyDrafts_ServesNoOverview()
    {
        var index = await Make([Pages], [F("pages/docs/a.md", ("draft", true))]);

        _ = await Assert.That(await index.ResolveAsync("/docs", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/docs/a");
    }

    [Test]
    public async Task NoMatch_IsNotFound()
    {
        var index = await Make([Pages], [F("pages/about.md")]);

        _ = await Assert.That(await index.ResolveAsync("/missing", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/about/team", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task EmptyIndex_IsNotFoundEverywhere()
    {
        var index = await Make([Pages], []);

        _ = await Assert.That(await index.ResolveAsync("/", default)).IsEqualTo(RouteNotFound.Instance);
    }

    // Other .md files, section data and cascade.

    [Test]
    public async Task OtherMdBesideIndexMd_StaysAPage()
    {
        var index = await Make([Pages], [F("pages/about/index.md"), F("pages/about/team.md")]);

        _ = await Assert
            .That((await Expect<PageRoute>(index, "/about/team")).Path.Value)
            .IsEqualTo("pages/about/team.md");
    }

    [Test]
    public async Task Cascade_InheritedByEveryPageBelow_PageValueWins()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/docs/_index.md", ("cascade", Fm(("showToc", true), ("layout", "wide")))),
                F("pages/docs/a.md"),
                F("pages/docs/deep/b.md", ("layout", "narrow")),
            ]
        );

        var a = await Expect<PageRoute>(index, "/docs/a");
        var b = await Expect<PageRoute>(index, "/docs/deep/b");

        _ = await Assert.That(a.Metadata["showToc"] is true).IsTrue();
        _ = await Assert.That(a.Metadata["layout"]).IsEqualTo("wide");
        _ = await Assert.That(b.Metadata["showToc"] is true).IsTrue();
        _ = await Assert.That(b.Metadata["layout"]).IsEqualTo("narrow");
        _ = await Assert.That(a.Section!.Path.Value).IsEqualTo("pages/docs/_index.md");
    }

    [Test]
    public async Task Cascade_NearerSectionWinsAndOnlyKeysBelowCascadeAreInherited()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/docs/_index.md", ("cascade", Fm(("theme", "far"), ("kept", "yes"))), ("title", "Docs")),
                F("pages/docs/deep/_index.md", ("cascade", Fm(("theme", "near")))),
                F("pages/docs/deep/b.md"),
            ]
        );

        var page = await Expect<PageRoute>(index, "/docs/deep/b");

        _ = await Assert.That(page.Metadata["theme"]).IsEqualTo("near");
        _ = await Assert.That(page.Metadata["kept"]).IsEqualTo("yes");
        _ = await Assert.That(page.Metadata.ContainsKey("title")).IsFalse();
        _ = await Assert.That(page.Section!.Path.Value).IsEqualTo("pages/docs/deep/_index.md");
    }

    [Test]
    public async Task Cascade_CanMakeAPageADraft()
    {
        var index = await Make(
            [Pages],
            [F("pages/wip/_index.md", ("cascade", Fm(("draft", true)))), F("pages/wip/a.md")]
        );

        _ = await Assert.That((await Expect<PageRoute>(index, "/wip/a")).IsDraft).IsTrue();
    }

    // Page-local assets.

    [Test]
    public async Task PageAsset_BesideIndexMd_IsServedUnderThePageUrl()
    {
        var index = await Make(
            [Pages],
            [F("pages/docs/getting-started/index.md"), F("pages/docs/getting-started/diagram.png")]
        );

        var asset = await Expect<PageAssetRoute>(index, "/docs/getting-started/diagram.png");

        _ = await Assert.That(asset.Path.Value).IsEqualTo("pages/docs/getting-started/diagram.png");
        _ = await Assert.That(asset.IsDraft).IsFalse();
    }

    [Test]
    public async Task PageAsset_BesideRootIndexMd_IsServedAtRoot()
    {
        var index = await Make([Pages], [F("pages/index.md"), F("pages/logo.svg")]);

        _ = await Assert
            .That((await Expect<PageAssetRoute>(index, "/logo.svg")).Path.Value)
            .IsEqualTo("pages/logo.svg");
    }

    [Test]
    public async Task PageAsset_BesidePlainMdOrInSubFolder_IsNotServed()
    {
        var index = await Make(
            [Pages],
            [F("pages/about.md"), F("pages/team.jpg"), F("pages/docs/index.md"), F("pages/docs/img/x.png")]
        );

        _ = await Assert.That(await index.ResolveAsync("/team.jpg", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/docs/img/x.png", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task PageAsset_BesideADraftPage_IsReportedAsDraft()
    {
        var index = await Make([Pages], [F("pages/wip/index.md", ("draft", true)), F("pages/wip/a.png")]);

        _ = await Assert.That((await Expect<PageAssetRoute>(index, "/wip/a.png")).IsDraft).IsTrue();
    }

    [Test]
    public async Task IgnoredFiles_DotFoldersAndUnderscoreFiles_AreNotServed()
    {
        var index = await Make(
            [Pages],
            [F("pages/.hidden/a.md"), F("pages/_partial.md"), F("pages/x/index.md"), F("pages/x/_note.png")]
        );

        _ = await Assert.That(await index.ResolveAsync("/.hidden/a", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/_partial", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/x/_note.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/x/");
    }

    // {slug} collections.

    [Test]
    public async Task Slug_FileNameWithoutDatePrefix_SubFoldersDoNotEnterTheUrl()
    {
        var index = await Make(
            [Posts],
            [F("posts/2027/2027-01-15-release-1-0.md"), F("posts/plain.md"), F("posts/my-post/index.md")]
        );

        _ = await Assert
            .That((await Expect<PageRoute>(index, "/posts/release-1-0")).Path.Value)
            .IsEqualTo("posts/2027/2027-01-15-release-1-0.md");
        _ = await Expect<PageRoute>(index, "/posts/plain");
        _ = await Assert
            .That((await Expect<PageRoute>(index, "/posts/my-post/")).Path.Value)
            .IsEqualTo("posts/my-post/index.md");
        _ = await Assert
            .That(await index.ResolveAsync("/posts/2027/release-1-0", default))
            .IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task Slug_CollectionRoot_IsTheOnlyOverview()
    {
        var index = await Make([Posts], [F("posts/2027/a.md"), F("posts/b.md")]);

        var overview = await Expect<SectionOverviewRoute>(index, "/posts/");

        _ = await Assert.That(overview.Folder.Value).IsEqualTo("posts");
        _ = await Assert.That(overview.Title).IsEqualTo("posts");
        _ = await Assert.That(await index.ResolveAsync("/posts/2027", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task Slug_AssetBesideIndexMd_IsServedUnderTheSlug()
    {
        var index = await Make([Posts], [F("posts/my-post/index.md"), F("posts/my-post/cover.png")]);

        _ = await Assert
            .That((await Expect<PageAssetRoute>(index, "/posts/my-post/cover.png")).Path.Value)
            .IsEqualTo("posts/my-post/cover.png");
    }

    // Collisions.

    [Test]
    public async Task Collision_SameSlugInOneCollection_NoFileIsServedAndOthersStillAre()
    {
        var index = await Make(
            [Posts],
            [F("posts/2027/2027-01-15-same.md"), F("posts/2028/same.md"), F("posts/other.md")]
        );

        _ = await Assert.That(await index.ResolveAsync("/posts/same", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/posts/other");
        _ = await Expect<SectionOverviewRoute>(index, "/posts/");
    }

    [Test]
    public async Task Collision_IndexMdAndPlainMdWithSameSlug_NothingIsServed()
    {
        var index = await Make([Posts], [F("posts/a/index.md"), F("posts/a.md"), F("posts/a/x.png")]);

        _ = await Assert.That(await index.ResolveAsync("/posts/a", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/posts/a/x.png", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task Collision_TwoCollectionsProduceTheSameRoute_NoneIsServed()
    {
        var other = new RouteSeedSource("news", "news", "/news/{path}");
        var clash = new RouteSeedSource("clash", "clash", "/news/{path}");
        var index = await Make([other, clash], [F("news/a.md"), F("clash/a.md"), F("news/b.md")]);

        _ = await Assert.That(await index.ResolveAsync("/news/a", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That((await Expect<PageRoute>(index, "/news/b")).Collection).IsEqualTo("news");
    }

    // Drafts and ids.

    [Test]
    public async Task Draft_IsReportedWithTheFlag_PublishedIsNot()
    {
        var index = await Make([Pages], [F("pages/wip.md", ("draft", true)), F("pages/done.md")]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/wip")).IsDraft).IsTrue();
        _ = await Assert.That((await Expect<PageRoute>(index, "/done")).IsDraft).IsFalse();
    }

    [Test]
    public async Task Id_FromFrontMatter_OtherwiseStableAndDistinctPerPath()
    {
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var index = await Make([Pages], [F("pages/a.md", ("id", id.ToString())), F("pages/b.md"), F("pages/c.md")]);

        var a = await Expect<PageRoute>(index, "/a");
        var b1 = await Expect<PageRoute>(index, "/b");
        var b2 = await Expect<PageRoute>(index, "/b");
        var c = await Expect<PageRoute>(index, "/c");

        _ = await Assert.That(a.Id.Value).IsEqualTo(id);
        _ = await Assert.That(b1.Id).IsEqualTo(b2.Id);
        _ = await Assert.That(b1.Id).IsNotEqualTo(c.Id);
    }

    // Worked example of section 4.8.

    [Test]
    public async Task WorkedExample_ProducesExactlyTheListedUrls()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/index.md"),
                F("pages/about.md"),
                F("pages/docs/_index.md", ("title", "Documentation"), ("cascade", Fm(("showToc", true)))),
                F("pages/docs/getting-started/index.md"),
                F("pages/docs/getting-started/diagram.png"),
                F("pages/docs/configuration.md"),
                F("posts/2027/2027-01-15-release-1-0.md"),
            ]
        );

        _ = await Assert.That((await Expect<PageRoute>(index, "/")).Path.Value).IsEqualTo("pages/index.md");
        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).Path.Value).IsEqualTo("pages/about.md");
        var docs = await Expect<SectionOverviewRoute>(index, "/docs/");
        _ = await Assert.That(docs.Title).IsEqualTo("Documentation");
        var start = await Expect<PageRoute>(index, "/docs/getting-started/");
        _ = await Assert.That(start.Metadata["showToc"] is true).IsTrue();
        _ = await Expect<PageAssetRoute>(index, "/docs/getting-started/diagram.png");
        _ = await Expect<PageRoute>(index, "/docs/configuration");
        _ = await Expect<PageRoute>(index, "/posts/release-1-0");
        var posts = await Expect<SectionOverviewRoute>(index, "/posts/");
        _ = await Assert.That(posts.Title).IsEqualTo("posts");
        _ = await Assert.That(await index.ResolveAsync("/media/logo.svg", default)).IsEqualTo(RouteNotFound.Instance);
    }

    // Untrusted request paths: no exception, no match.

    [Test]
    [Arguments("")]
    [Arguments("about")]
    [Arguments("/about//")]
    [Arguments("//about")]
    [Arguments("/docs//a")]
    [Arguments("/../about")]
    [Arguments("/docs/../about")]
    [Arguments("/./about")]
    [Arguments("/docs/./a")]
    [Arguments("/..")]
    [Arguments("\\about")]
    [Arguments("/docs\\a")]
    [Arguments("..\\..\\etc\\passwd")]
    [Arguments("/%2e%2e/about")]
    [Arguments("/docs/%2e%2e/about")]
    [Arguments("/%2E%2E%2Fabout")]
    [Arguments("/docs%2fa")]
    [Arguments("/ABOUT")]
    [Arguments("/About")]
    [Arguments("/about?x=1")]
    [Arguments("/about#top")]
    [Arguments("/about ")]
    [Arguments(" /about")]
    [Arguments("/pages/about.md")]
    [Arguments("/about.md")]
    [Arguments("/_index")]
    [Arguments("/docs/_index.md")]
    [Arguments("file:///etc/passwd")]
    [Arguments("http://example.org/about")]
    [Arguments("/etc/passwd")]
    [Arguments("C:\\windows\\system.ini")]
    public async Task UntrustedPath_ResolvesToNotFound(string requestPath)
    {
        var index = await Make(
            [Pages],
            [
                F("pages/about.md"),
                F("pages/docs/a.md"),
                F("pages/docs/_index.md"),
                F("pages/index.md"),
                F("pages/x.png"),
            ]
        );

        _ = await Assert.That(await index.ResolveAsync(requestPath, default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task UntrustedPath_VeryLongInput_ResolvesToNotFound()
    {
        var index = await Make([Pages], [F("pages/about.md")]);

        _ = await Assert
            .That(await index.ResolveAsync("/" + new string('a', 1_000_000), default))
            .IsEqualTo(RouteNotFound.Instance);
        _ = await Assert
            .That(await index.ResolveAsync(string.Concat(Enumerable.Repeat("/..", 100_000)), default))
            .IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task UntrustedPath_ControlAndNonAsciiCharacters_ResolveToNotFound()
    {
        var index = await Make([Pages], [F("pages/about.md")]);

        foreach (
            var path in new[]
            {
                "/about\0",
                "/ab\0out",
                "\0",
                "/\0/about",
                "/about\r\n",
                "/about\t",
                "/\u202eabout",
                "/ab\u200bout",
                "/\ud800",
                "/abou\u0074\u0301",
            }
        )
        {
            _ = await Assert.That(await index.ResolveAsync(path, default)).IsEqualTo(RouteNotFound.Instance);
        }
    }

    [Test]
    public async Task NullPath_Throws()
    {
        var index = await Make([Pages], []);

        _ = await Assert.That(async () => await index.ResolveAsync(null!, default)).Throws<ArgumentNullException>();
    }

    // Reverse lookup: address of a content item and overview address of a collection.

    [Test]
    public async Task AddressOf_Pages_IsTheDerivedAddressWithDraftFlag()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/about.md"),
                F("pages/docs/getting-started/index.md"),
                F("pages/index.md"),
                F("pages/secret.md", ("draft", true)),
                F("posts/2027-01-15-hello.md"),
            ]
        );

        await ExpectAddress(index, "pages/about.md", "/about", false);
        await ExpectAddress(index, "pages/docs/getting-started/index.md", "/docs/getting-started/", false);
        await ExpectAddress(index, "pages/index.md", "/", false);
        await ExpectAddress(index, "pages/secret.md", "/secret", true);
        await ExpectAddress(index, "posts/2027-01-15-hello.md", "/posts/hello", false);
    }

    [Test]
    public async Task AddressOf_ItemsWithoutRoute_IsNull()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/about.md"),
                F("pages/about/index.md"),
                F("pages/docs/_index.md"),
                F("pages/docs/a.md"),
                F("pages/team/index.md"),
                F("pages/team/photo.png"),
                F("pages/_draft.md"),
                F("pages/.hidden/x.md"),
                F("posts/2027/2027-01-15-same.md"),
                F("posts/2028/same.md"),
            ]
        );

        foreach (
            var path in new[]
            {
                "pages/about.md", // ignored: about/index.md serves /about
                "pages/docs/_index.md", // section file, not a page
                "pages/team/photo.png", // page-local asset
                "pages/_draft.md",
                "pages/.hidden/x.md",
                "pages/unknown.md",
                "other/x.md",
                "posts/2027/2027-01-15-same.md", // collided route
                "posts/2028/same.md",
            }
        )
        {
            _ = await Assert.That(await index.GetAddressAsync(new ContentPath(path), default)).IsNull();
        }

        await ExpectAddress(index, "pages/about/index.md", "/about/", false);
    }

    [Test]
    public async Task OverviewAddress_KnownCollection_IsTheCollectionRoot()
    {
        var index = await Make([Pages, Posts], [F("pages/a.md")]);

        _ = await Assert.That(await index.GetOverviewAddressAsync("pages", default)).IsEqualTo("/");
        _ = await Assert.That(await index.GetOverviewAddressAsync("posts", default)).IsEqualTo("/posts/");
    }

    [Test]
    public async Task OverviewAddress_UnknownCollection_IsNull_AndNullThrows()
    {
        var index = await Make([Pages, Posts], []);

        _ = await Assert.That(await index.GetOverviewAddressAsync("missing", default)).IsNull();
        _ = await Assert.That(await index.GetOverviewAddressAsync("Posts", default)).IsNull();
        _ = await Assert.That(await index.GetOverviewAddressAsync("", default)).IsNull();
        _ = await Assert
            .That(async () => await index.GetOverviewAddressAsync(null!, default))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ReverseLookup_CancelledToken_Throws()
    {
        var index = await Make([Pages], [F("pages/a.md")]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await index.GetAddressAsync(new ContentPath("pages/a.md"), cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await index.GetOverviewAddressAsync("pages", cts.Token))
            .Throws<OperationCanceledException>();
    }

    // Permalinks.

    [Test]
    public async Task Permalink_Valid_ServesPageAtPermalinkAndRedirectsDerivedAddress()
    {
        var index = await Make([Pages], [F("pages/about.md", ("permalink", "/company/about-us"))]);

        var page = await Expect<PageRoute>(index, "/company/about-us");
        var redirect = await Expect<RouteRedirect>(index, "/about");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/about.md");
        _ = await Assert.That(redirect.Target).IsEqualTo("/company/about-us");
        _ = await Assert.That(redirect.IsDraft).IsFalse();
        await ExpectAddress(index, "pages/about.md", "/company/about-us", false);
    }

    [Test]
    public async Task Permalink_RootAndPostsAndIndexPages_AreSupported()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/welcome.md", ("permalink", "/start")),
                F("posts/hello.md", ("permalink", "/hello")),
                F("pages/team/index.md", ("permalink", "/crew")),
            ]
        );

        _ = await Assert.That((await Expect<PageRoute>(index, "/start")).Path.Value).IsEqualTo("pages/welcome.md");
        _ = await Assert.That((await Expect<PageRoute>(index, "/hello")).Path.Value).IsEqualTo("posts/hello.md");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/posts/hello")).Target).IsEqualTo("/hello");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/team/")).Target).IsEqualTo("/crew/");
        _ = await Assert.That((await Expect<PageRoute>(index, "/crew/")).Path.Value).IsEqualTo("pages/team/index.md");
    }

    [Test]
    public async Task Permalink_Root_MovesThePageToTheRoot()
    {
        var index = await Make([Posts], [F("posts/hello.md", ("permalink", "/"))]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/")).Path.Value).IsEqualTo("posts/hello.md");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/posts/hello")).Target).IsEqualTo("/");
        await ExpectAddress(index, "posts/hello.md", "/", false);
    }

    // Page-local files follow the permalink of their page.

    [Test]
    public async Task PermalinkFiles_MoveWithThePage_AndDerivedAddressRedirects()
    {
        var index = await Make(
            [Pages],
            [F("pages/team/index.md", ("permalink", "/crew")), F("pages/team/photo.png"), F("pages/team/b.pdf")]
        );

        var moved = await Expect<PageAssetRoute>(index, "/crew/photo.png");
        var redirect = await Expect<RouteRedirect>(index, "/team/photo.png");

        _ = await Assert.That(moved.Path.Value).IsEqualTo("pages/team/photo.png");
        _ = await Assert.That(moved.IsDraft).IsFalse();
        _ = await Assert.That(redirect.Target).IsEqualTo("/crew/photo.png");
        _ = await Assert.That(redirect.IsDraft).IsFalse();
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/team/b.pdf")).Target).IsEqualTo("/crew/b.pdf");
        _ = await Expect<PageAssetRoute>(index, "/crew/b.pdf");
    }

    [Test]
    public async Task PermalinkFiles_OfADraft_CarryTheDraftFlag()
    {
        var index = await Make(
            [Pages],
            [F("pages/team/index.md", ("permalink", "/crew"), ("draft", true)), F("pages/team/photo.png")]
        );

        _ = await Assert.That((await Expect<PageAssetRoute>(index, "/crew/photo.png")).IsDraft).IsTrue();
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/team/photo.png")).IsDraft).IsTrue();
    }

    [Test]
    public async Task PermalinkFiles_RootPermalink_PlacesFilesAtTheRoot()
    {
        var index = await Make([Posts], [F("posts/hello/index.md", ("permalink", "/")), F("posts/hello/photo.png")]);

        _ = await Expect<PageAssetRoute>(index, "/photo.png");
        _ = await Assert
            .That((await Expect<RouteRedirect>(index, "/posts/hello/photo.png")).Target)
            .IsEqualTo("/photo.png");
    }

    [Test]
    public async Task PermalinkFiles_RootIndexAndSlugCollection_Follow()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/index.md", ("permalink", "/home")),
                F("pages/logo.png"),
                F("posts/a/index.md", ("permalink", "/a")),
                F("posts/a/pic.png"),
            ]
        );

        _ = await Expect<PageAssetRoute>(index, "/home/logo.png");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/logo.png")).Target).IsEqualTo("/home/logo.png");
        _ = await Expect<PageAssetRoute>(index, "/a/pic.png");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/posts/a/pic.png")).Target).IsEqualTo("/a/pic.png");
    }

    [Test]
    public async Task PermalinkFiles_PageWithoutPermalink_OrOwnAddress_StaysUnchanged()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/team/index.md"),
                F("pages/team/photo.png"),
                F("pages/own/index.md", ("permalink", "/own")),
                F("pages/own/pic.png"),
            ]
        );

        _ = await Expect<PageAssetRoute>(index, "/team/photo.png");
        _ = await Expect<PageAssetRoute>(index, "/own/pic.png");
    }

    [Test]
    public async Task PermalinkFiles_FilesBesideAPlainPage_AreStillNotServed()
    {
        var index = await Make([Pages], [F("pages/note.md", ("permalink", "/n")), F("pages/pic.png")]);

        _ = await Assert.That(await index.ResolveAsync("/n/pic.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/pic.png", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    [Arguments("/bad//path")]
    [Arguments("/bad//")]
    [Arguments("//evil.example/x")]
    [Arguments("/a/../b")]
    [Arguments("/media/x")]
    [Arguments("/a%41")]
    public async Task PermalinkFiles_InvalidPermalink_MovesNothing(string permalink)
    {
        var index = await Make(
            [Pages],
            [F("pages/team/index.md", ("permalink", permalink)), F("pages/team/photo.png")]
        );

        _ = await Expect<PageRoute>(index, "/team/");
        _ = await Expect<PageAssetRoute>(index, "/team/photo.png");
        await ExpectNoRedirectAnywhere(index);
    }

    [Test]
    public async Task PermalinkFiles_CollidedPermalink_MovesNothing()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/team/index.md", ("permalink", "/same")),
                F("pages/team/photo.png"),
                F("pages/other.md", ("permalink", "/same")),
            ]
        );

        _ = await Expect<PageAssetRoute>(index, "/team/photo.png");
        _ = await Assert.That(await index.ResolveAsync("/same/photo.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/same", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    [Arguments("caf\u00e9.png")]
    [Arguments("a%b.png")]
    [Arguments("100%.png")]
    [Arguments("v1.2.tar.gz")]
    [Arguments("-x")]
    [Arguments("noextension")]
    public async Task PermalinkFiles_AcceptedFileNames_Move(string name)
    {
        var index = await Make([Pages], [F("pages/team/index.md", ("permalink", "/crew")), F("pages/team/" + name)]);

        _ = await Expect<PageAssetRoute>(index, "/crew/" + name);
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/team/" + name)).Target).IsEqualTo("/crew/" + name);
    }

    [Test]
    [Arguments("my photo.png")]
    [Arguments("a%41.png")]
    [Arguments("a%2fb.png")]
    [Arguments("what?.png")]
    [Arguments("tag#1.png")]
    [Arguments("tab\t.png")]
    [Arguments("nbsp\u00a0x.png")]
    public async Task PermalinkFiles_FileNameThatCannotBeAValidAddress_IsNotMovedAndNotFoundAnywhere(string name)
    {
        var index = await Make(
            [Pages],
            [F("pages/team/index.md", ("permalink", "/crew")), F("pages/team/" + name), F("pages/team/ok.png")]
        );

        _ = await Assert.That(await index.ResolveAsync("/crew/" + name, default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/team/" + name, default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/crew/");
        _ = await Expect<PageAssetRoute>(index, "/crew/ok.png");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/team/ok.png")).Target).IsEqualTo("/crew/ok.png");
    }

    [Test]
    public async Task PermalinkFiles_FileNameUnderReservedPrefixAtRoot_IsNotMoved()
    {
        var index = await Make([Posts], [F("posts/hello/index.md", ("permalink", "/")), F("posts/hello/media")]);

        _ = await Assert.That(await index.ResolveAsync("/media", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert
            .That(await index.ResolveAsync("/posts/hello/media", default))
            .IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/");
    }

    [Test]
    public async Task PermalinkFiles_ReservedForgeCmsPermalink_MovesNothing()
    {
        var index = await Make(
            [Pages],
            [F("pages/team/index.md", ("permalink", "/_forgecms/x")), F("pages/team/a.png")]
        );

        _ = await Assert
            .That(await index.ResolveAsync("/_forgecms/x/a.png", default))
            .IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/team/");
        _ = await Expect<PageAssetRoute>(index, "/team/a.png");
    }

    [Test]
    public async Task PermalinkFiles_MovedAddressOverMaximumLength_IsNotMoved()
    {
        var permalink = "/" + new string('a', 2040);
        var index = await Make(
            [Pages],
            [F("pages/team/index.md", ("permalink", permalink)), F("pages/team/short"), F("pages/team/longer-name.png")]
        );

        _ = await Expect<PageAssetRoute>(index, permalink + "/short");
        _ = await Assert
            .That(await index.ResolveAsync(permalink + "/longer-name.png", default))
            .IsEqualTo(RouteNotFound.Instance);
        _ = await Assert
            .That(await index.ResolveAsync("/team/longer-name.png", default))
            .IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task PermalinkFiles_RedirectTargets_AreAlwaysValidSiteRelativeAddresses()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/a/index.md", ("permalink", "/deep")),
                F("pages/a/x.png"),
                F("pages/b/index.md", ("permalink", "/deep/er")),
                F("pages/b/y y.png"),
                F("pages/b/z.png"),
            ]
        );

        foreach (var path in new[] { "/a/x.png", "/b/y y.png", "/b/z.png", "/a", "/b" })
        {
            if (await index.ResolveAsync(path, default) is RouteRedirect redirect)
            {
                var t = redirect.Target;
                _ = await Assert.That(t[0] == '/').IsTrue();
                _ = await Assert.That(t.StartsWith("//", StringComparison.Ordinal)).IsFalse();
                _ = await Assert.That(t.IndexOfAny(['\\', '?', '#', '%', ' '])).IsEqualTo(-1);
                _ = await Assert.That(t.Any(char.IsControl)).IsFalse();
                _ = await Assert.That(t.Split('/').Any(seg => seg is "." or "..")).IsFalse();
            }
        }

        _ = await Assert.That((await Expect<RouteRedirect>(index, "/a/x.png")).Target).IsEqualTo("/deep/x.png");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/b/z.png")).Target).IsEqualTo("/deep/er/z.png");
    }

    [Test]
    public async Task PermalinkFilesCollision_WithAPage_IsNotFoundForBoth_FileIsNotMovedAndNotFoundAtOldAddress()
    {
        var index = await Make(
            [Posts, Flat],
            [
                F("posts/hello/index.md", ("permalink", "/")),
                F("posts/hello/photo.png"),
                F("posts/hello/ok.png"),
                F("flat/photo.png/index.md", ("draft", true)),
            ]
        );

        _ = await Assert.That(await index.ResolveAsync("/photo.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert
            .That(await index.ResolveAsync("/posts/hello/photo.png", default))
            .IsEqualTo(RouteNotFound.Instance);
        _ = await Assert
            .That(await index.GetAddressAsync(new ContentPath("flat/photo.png/index.md"), default))
            .IsNull();
        _ = await Expect<PageRoute>(index, "/");
        _ = await Expect<PageAssetRoute>(index, "/ok.png");
        _ = await Expect<RouteRedirect>(index, "/posts/hello/ok.png");
    }

    [Test]
    public async Task PermalinkFilesCollision_WithAnOverview_IsNotFound()
    {
        var index = await Make(
            [Posts],
            [F("posts/hello/index.md", ("permalink", "/")), F("posts/hello/posts"), F("posts/hello/ok.png")]
        );

        _ = await Assert.That(await index.ResolveAsync("/posts", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert
            .That(await index.ResolveAsync("/posts/hello/posts", default))
            .IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/");
        _ = await Expect<PageAssetRoute>(index, "/ok.png");
    }

    [Test]
    public async Task PermalinkFilesCollision_WithAPermalink_VoidsThatPermalinkAndThePageStays()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/team/index.md", ("permalink", "/crew")),
                F("pages/team/photo.png"),
                F("pages/note.md", ("permalink", "/crew/photo.png")),
            ]
        );

        _ = await Assert.That(await index.ResolveAsync("/crew/photo.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/team/photo.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/note");
        await ExpectAddress(index, "pages/note.md", "/note", false);
        _ = await Expect<PageRoute>(index, "/crew/");
    }

    [Test]
    public async Task PermalinkFilesCollision_DoesNotDependOnOrder()
    {
        RouteSeedFile[] files =
        [
            F("pages/team/index.md", ("permalink", "/crew")),
            F("pages/team/photo.png"),
            F("pages/note.md", ("permalink", "/crew/photo.png")),
        ];
        var forward = await Make([Pages], files);
        var backward = await Make([Pages], [.. files.Reverse()]);

        foreach (var index in new[] { forward, backward })
        {
            _ = await Assert
                .That(await index.ResolveAsync("/crew/photo.png", default))
                .IsEqualTo(RouteNotFound.Instance);
            _ = await Expect<PageRoute>(index, "/note");
            _ = await Expect<PageRoute>(index, "/crew/");
        }
    }

    [Test]
    public async Task Permalink_EqualToOwnDerivedAddress_IsNoRedirect()
    {
        var index = await Make([Pages], [F("pages/about.md", ("permalink", "/about"))]);

        _ = await Expect<PageRoute>(index, "/about");
        await ExpectAddress(index, "pages/about.md", "/about", false);
    }

    [Test]
    public async Task Permalink_OnDraft_StaysADraftEverywhere()
    {
        var index = await Make([Pages], [F("pages/wip.md", ("permalink", "/soon"), ("draft", true))]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/soon")).IsDraft).IsTrue();
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/wip")).IsDraft).IsTrue();
        await ExpectAddress(index, "pages/wip.md", "/soon", true);
    }

    [Test]
    public async Task Permalink_InheritedThroughCascade_IsIgnored()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/docs/_index.md", ("cascade", Fm(("permalink", "/same")))),
                F("pages/docs/a.md"),
                F("pages/docs/b.md"),
            ]
        );

        _ = await Expect<PageRoute>(index, "/docs/a");
        _ = await Expect<PageRoute>(index, "/docs/b");
        _ = await Assert.That(await index.ResolveAsync("/same", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    [Arguments("/a")]
    [Arguments("/a/b/c")]
    [Arguments("/_private")]
    [Arguments("/media2")]
    [Arguments("/mediafiles/x")]
    [Arguments("/a.b")]
    [Arguments("/..a")]
    [Arguments("/a..")]
    [Arguments("/a:b")]
    [Arguments("/a@b")]
    [Arguments("/100%")]
    [Arguments("/a%zz")]
    [Arguments("/%")]
    [Arguments("/\u00fcber")]
    public async Task Permalink_ValidValue_IsAccepted(string permalink)
    {
        var index = await Make([Pages], [F("pages/x.md", ("permalink", permalink))]);

        _ = await Assert.That((await Expect<PageRoute>(index, permalink)).Path.Value).IsEqualTo("pages/x.md");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/x")).Target).IsEqualTo(permalink);
    }

    [Test]
    public async Task Permalink_ValidAtMaximumLength_IsAcceptedAndOneMoreIsIgnored()
    {
        var max = "/" + new string('a', 2047);
        var index = await Make(
            [Pages],
            [F("pages/x.md", ("permalink", max)), F("pages/y.md", ("permalink", max + "a"))]
        );

        _ = await Assert.That((await Expect<RouteRedirect>(index, "/x")).Target).IsEqualTo(max);
        _ = await Expect<PageRoute>(index, "/y");
        await ExpectAddress(index, "pages/y.md", "/y", false);
    }

    [Test]
    [Arguments("")]
    [Arguments("about")]
    [Arguments("about/us")]
    [Arguments("//evil.example")]
    [Arguments("//evil.example/a")]
    [Arguments("///a")]
    [Arguments("/\\evil.example")]
    [Arguments("\\evil.example")]
    [Arguments("/\\/evil.example")]
    [Arguments("/a\\b")]
    [Arguments("http://evil.example/a")]
    [Arguments("https://evil.example")]
    [Arguments("javascript:alert(1)")]
    [Arguments("/http://evil.example")]
    [Arguments("/a//b")]
    [Arguments("/a//")]
    [Arguments("/a/b//")]
    [Arguments("/a/./b")]
    [Arguments("/a/../b")]
    [Arguments("/.")]
    [Arguments("/..")]
    [Arguments("/./a")]
    [Arguments("/../a")]
    [Arguments("/a/..")]
    [Arguments("/a?x=1")]
    [Arguments("/a#top")]
    [Arguments("/?x")]
    [Arguments("/#x")]
    [Arguments("/a b")]
    [Arguments(" /a")]
    [Arguments("/a ")]
    [Arguments("/a\tb")]
    [Arguments("/a\nb")]
    [Arguments("/a\r\nLocation: http://evil.example")]
    [Arguments("/a\u0000b")]
    [Arguments("/a\u007fb")]
    [Arguments("/a\u0085b")]
    [Arguments("/a\u2028b")]
    [Arguments("/a\u202eb")]
    [Arguments("/a\u200bb")]
    [Arguments("/a%2fb")]
    [Arguments("/a%2Fb")]
    [Arguments("/a%5cb")]
    [Arguments("/a%5Cb")]
    [Arguments("/%2e%2e/a")]
    [Arguments("/%2E/a")]
    [Arguments("/a/%2e%2E")]
    [Arguments("/a%00b")]
    [Arguments("/a%0d%0aLocation:%20x")]
    [Arguments("/a%09b")]
    [Arguments("/a%7fb")]
    [Arguments("/a%41")]
    [Arguments("/media")]
    [Arguments("/media/logo.png")]
    [Arguments("/Media/logo.png")]
    [Arguments("/_framework")]
    [Arguments("/_framework/blazor.js")]
    [Arguments("/_content/pkg/a.css")]
    [Arguments("/_blazor")]
    [Arguments("/_blazor/negotiate")]
    [Arguments("/_BLAZOR/x")]
    [Arguments("/_forgecms")]
    [Arguments("/_forgecms/x")]
    [Arguments("/_FORGECMS/x")]
    public async Task Permalink_Hostile_IsIgnoredAndPageStaysAtDerivedAddress(string value)
    {
        var index = await Make([Pages], [F("pages/x.md", ("permalink", value)), F("pages/y.md")]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/x")).Path.Value).IsEqualTo("pages/x.md");
        await ExpectAddress(index, "pages/x.md", "/x", false);
        await ExpectNoRedirectAnywhere(index);
        _ = await Assert.That(await index.ResolveAsync(value, default)).IsNotTypeOf<PageRoute>();
    }

    [Test]
    public async Task Permalink_NonStringValues_AreIgnored()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/a.md", ("permalink", 42)),
                F("pages/b.md", ("permalink", true)),
                F("pages/c.md", ("permalink", null)),
                F("pages/d.md", ("permalink", new List<object?> { "/d2" })),
                F("pages/e.md", ("permalink", Fm(("path", "/e2")))),
            ]
        );

        foreach (var name in new[] { "a", "b", "c", "d", "e" })
        {
            _ = await Expect<PageRoute>(index, "/" + name);
            await ExpectAddress(index, $"pages/{name}.md", "/" + name, false);
        }

        await ExpectNoRedirectAnywhere(index);
    }

    [Test]
    public async Task PermalinkCollision_SamePermalinkOnTwoPages_IsNotFoundAndPagesStayWhereTheyAre()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/a.md", ("permalink", "/shared")),
                F("posts/b.md", ("permalink", "/shared")),
                F("pages/c.md", ("permalink", "/own")),
            ]
        );

        _ = await Assert.That(await index.ResolveAsync("/shared", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/a");
        _ = await Expect<PageRoute>(index, "/posts/b");
        await ExpectAddress(index, "pages/a.md", "/a", false);
        await ExpectAddress(index, "posts/b.md", "/posts/b", false);
        _ = await Expect<RouteRedirect>(index, "/c");
    }

    [Test]
    public async Task PermalinkCollision_WithThePageAtThatAddress_IsNotFoundForBothAndNoRedirect()
    {
        var index = await Make([Pages], [F("pages/a.md", ("permalink", "/b")), F("pages/b.md"), F("pages/c.md")]);

        _ = await Assert.That(await index.ResolveAsync("/b", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/a");
        _ = await Expect<PageRoute>(index, "/c");
        await ExpectAddress(index, "pages/a.md", "/a", false);
        _ = await Assert.That(await index.GetAddressAsync(new ContentPath("pages/b.md"), default)).IsNull();
    }

    [Test]
    public async Task PermalinkCollision_WithAnOverview_IsNotFoundAndPageStays()
    {
        var index = await Make([Pages], [F("pages/docs/a.md"), F("pages/note.md", ("permalink", "/docs"))]);

        _ = await Assert.That(await index.ResolveAsync("/docs", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/note");
        _ = await Expect<PageRoute>(index, "/docs/a");
        await ExpectAddress(index, "pages/note.md", "/note", false);
    }

    [Test]
    public async Task PermalinkCollision_WithAPageLocalAsset_IsNotFoundAndPageStays()
    {
        var index = await Make(
            [Pages],
            [F("pages/team/index.md"), F("pages/team/photo.png"), F("pages/note.md", ("permalink", "/team/photo.png"))]
        );

        _ = await Assert.That(await index.ResolveAsync("/team/photo.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/note");
        _ = await Expect<PageRoute>(index, "/team/");
        await ExpectAddress(index, "pages/note.md", "/note", false);
    }

    [Test]
    public async Task PermalinkCollision_DraftPermalinkTakesPart()
    {
        var index = await Make(
            [Pages],
            [F("pages/live.md", ("permalink", "/same")), F("pages/wip.md", ("permalink", "/same"), ("draft", true))]
        );

        _ = await Assert.That(await index.ResolveAsync("/same", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/live");
        await ExpectAddress(index, "pages/live.md", "/live", false);
        await ExpectAddress(index, "pages/wip.md", "/wip", true);
    }

    [Test]
    public async Task PermalinkCollision_DoesNotDependOnOrder_AndMovedPagesStillCount()
    {
        // b moves to /x, a wants b's derived address: contested, so a stays and b's derived address is not found.
        var index = await Make([Pages], [F("pages/a.md", ("permalink", "/b")), F("pages/b.md", ("permalink", "/x"))]);

        _ = await Assert.That(await index.ResolveAsync("/b", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/a");
        _ = await Expect<PageRoute>(index, "/x");
        await ExpectAddress(index, "pages/a.md", "/a", false);
        await ExpectAddress(index, "pages/b.md", "/x", false);
    }

    // Folder addresses end with a slash (WP-120d): the form without it redirects once, a single file keeps its address.

    [Test]
    public async Task FolderAddress_IndexMdPage_ServesWithSlashAndPlainFormRedirects()
    {
        var index = await Make([Pages], [F("pages/docs/guide/index.md")]);

        var page = await Expect<PageRoute>(index, "/docs/guide/");
        var redirect = await Expect<RouteRedirect>(index, "/docs/guide");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/docs/guide/index.md");
        _ = await Assert.That(redirect.Target).IsEqualTo("/docs/guide/");
        _ = await Assert.That(redirect.IsDraft).IsFalse();
        await ExpectAddress(index, "pages/docs/guide/index.md", "/docs/guide/", false);
    }

    [Test]
    public async Task FolderAddress_SingleFilePage_KeepsPlainAddressAndSlashFormRedirects()
    {
        var index = await Make([Pages], [F("pages/about.md")]);

        _ = await Expect<PageRoute>(index, "/about");
        var redirect = await Expect<RouteRedirect>(index, "/about/");

        _ = await Assert.That(redirect.Target).IsEqualTo("/about");
        await ExpectAddress(index, "pages/about.md", "/about", false);
    }

    [Test]
    public async Task FolderAddress_Overviews_EndWithSlash()
    {
        var index = await Make(
            [Pages],
            [F("pages/docs/_index.md", ("title", "Docs")), F("pages/docs/a.md"), F("pages/auto/b.md")]
        );

        _ = await Expect<SectionOverviewRoute>(index, "/docs/");
        _ = await Expect<SectionOverviewRoute>(index, "/auto/");
        _ = await Expect<SectionOverviewRoute>(index, "/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/docs")).Target).IsEqualTo("/docs/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/auto")).Target).IsEqualTo("/auto/");
    }

    [Test]
    public async Task FolderAddress_OverviewAddressOfACollection_EndsWithSlash()
    {
        var index = await Make([Pages, Posts, Flat], [F("posts/a.md"), F("flat/b.md"), F("pages/c.md")]);

        _ = await Assert.That(await index.GetOverviewAddressAsync("posts", default)).IsEqualTo("/posts/");
        _ = await Assert.That(await index.GetOverviewAddressAsync("pages", default)).IsEqualTo("/");
        _ = await Expect<SectionOverviewRoute>(index, "/posts/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/posts")).Target).IsEqualTo("/posts/");
    }

    [Test]
    public async Task FolderAddress_SlugCollectionIndexMdPage_IsAFolderPage()
    {
        var index = await Make([Posts], [F("posts/hello/index.md"), F("posts/hello/cover.png")]);

        _ = await Expect<PageRoute>(index, "/posts/hello/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/posts/hello")).Target).IsEqualTo("/posts/hello/");
        _ = await Expect<PageAssetRoute>(index, "/posts/hello/cover.png");
        await ExpectAddress(index, "posts/hello/index.md", "/posts/hello/", false);
    }

    [Test]
    public async Task FolderAddress_PageLocalFile_ResolvesBelowTheFolderAddress_AndNotWithSlash()
    {
        var index = await Make([Pages], [F("pages/docs/guide/index.md"), F("pages/docs/guide/pic.png")]);

        var asset = await Expect<PageAssetRoute>(index, "/docs/guide/pic.png");

        _ = await Assert.That(asset.Path.Value).IsEqualTo("pages/docs/guide/pic.png");
        _ = await Assert
            .That(await index.ResolveAsync("/docs/guide/pic.png/", default))
            .IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    public async Task FolderAddress_FilePageAndFolderPageOfOneUrl_RankRuleStillDecides()
    {
        var index = await Make([Pages], [F("pages/docs/guide.md"), F("pages/docs/guide/index.md")]);

        var page = await Expect<PageRoute>(index, "/docs/guide/");

        _ = await Assert.That(page.Path.Value).IsEqualTo("pages/docs/guide/index.md");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/docs/guide")).Target).IsEqualTo("/docs/guide/");
        await ExpectAddress(index, "pages/docs/guide/index.md", "/docs/guide/", false);
        _ = await Assert.That(await index.GetAddressAsync(new ContentPath("pages/docs/guide.md"), default)).IsNull();
    }

    [Test]
    public async Task FolderAddress_FilePageAndOverviewOfTwoCollections_AreOneCollisionInBothForms()
    {
        var index = await Make([Pages, Posts], [F("pages/posts.md"), F("posts/a.md")]);

        foreach (var path in new[] { "/posts", "/posts/" })
        {
            _ = await Assert.That(await index.ResolveAsync(path, default)).IsEqualTo(RouteNotFound.Instance);
        }
    }

    [Test]
    public async Task FolderAddress_DraftFolderPage_RedirectCarriesTheDraftFlag()
    {
        var index = await Make(
            [Pages],
            [F("pages/docs/wip/index.md", ("draft", true)), F("pages/wip2.md", ("draft", true))]
        );

        _ = await Assert.That((await Expect<PageRoute>(index, "/docs/wip/")).IsDraft).IsTrue();
        var redirect = await Expect<RouteRedirect>(index, "/docs/wip");
        _ = await Assert.That(redirect.Target).IsEqualTo("/docs/wip/");
        _ = await Assert.That(redirect.IsDraft).IsTrue();
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/wip2/")).IsDraft).IsTrue();
        await ExpectAddress(index, "pages/docs/wip/index.md", "/docs/wip/", true);
    }

    [Test]
    public async Task FolderAddress_NeverRedirectsMoreThanOnce_AndNeverToItself()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/a/index.md"),
                F("pages/b.md"),
                F("pages/c/index.md", ("permalink", "/moved")),
                F("pages/d.md", ("permalink", "/e/f")),
                F("pages/g/index.md", ("permalink", "/h")),
                F("pages/g/pic.png"),
                F("posts/x.md"),
            ]
        );

        foreach (
            var path in new[]
            {
                "/",
                "/a",
                "/a/",
                "/b",
                "/b/",
                "/c",
                "/c/",
                "/moved",
                "/moved/",
                "/d",
                "/d/",
                "/e/f",
                "/e/f/",
                "/g",
                "/g/",
                "/h",
                "/h/",
                "/g/pic.png",
                "/h/pic.png",
                "/posts",
                "/posts/",
                "/posts/x",
                "/posts/x/",
            }
        )
        {
            var result = await index.ResolveAsync(path, default);
            if (result is RouteRedirect redirect)
            {
                _ = await Assert.That(redirect.Target).IsNotEqualTo(path);
                _ = await Assert.That(await index.ResolveAsync(redirect.Target, default)).IsNotTypeOf<RouteRedirect>();
                _ = await Assert.That(await index.ResolveAsync(redirect.Target, default)).IsNotTypeOf<RouteNotFound>();
            }
        }
    }

    [Test]
    public async Task FolderAddress_Permalink_OnIndexMdPage_KeepsFolderFormAndFilesFollow()
    {
        var index = await Make([Pages], [F("pages/g/index.md", ("permalink", "/start")), F("pages/g/pic.png")]);

        _ = await Expect<PageRoute>(index, "/start/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/start")).Target).IsEqualTo("/start/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/g")).Target).IsEqualTo("/start/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/g/")).Target).IsEqualTo("/start/");
        _ = await Expect<PageAssetRoute>(index, "/start/pic.png");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/g/pic.png")).Target).IsEqualTo("/start/pic.png");
        await ExpectAddress(index, "pages/g/index.md", "/start/", false);
    }

    [Test]
    public async Task FolderAddress_Permalink_OnSingleFilePage_KeepsPlainForm()
    {
        var index = await Make([Pages], [F("pages/about.md", ("permalink", "/start"))]);

        _ = await Expect<PageRoute>(index, "/start");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/start/")).Target).IsEqualTo("/start");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/about")).Target).IsEqualTo("/start");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/about/")).Target).IsEqualTo("/start");
    }

    [Test]
    public async Task FolderAddress_Permalink_WithOneTrailingSlash_OnIndexMdPage_MeansTheSameAsWithout()
    {
        var index = await Make([Pages], [F("pages/g/index.md", ("permalink", "/start/")), F("pages/g/pic.png")]);

        _ = await Expect<PageRoute>(index, "/start/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/start")).Target).IsEqualTo("/start/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/g")).Target).IsEqualTo("/start/");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/g/")).Target).IsEqualTo("/start/");
        await ExpectAddress(index, "pages/g/index.md", "/start/", false);
    }

    [Test]
    public async Task FolderAddress_Permalink_WithOneTrailingSlash_OnSingleFilePage_KeepsPlainForm()
    {
        var index = await Make([Pages], [F("pages/about.md", ("permalink", "/start/"))]);

        _ = await Expect<PageRoute>(index, "/start");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/start/")).Target).IsEqualTo("/start");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/about")).Target).IsEqualTo("/start");
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/about/")).Target).IsEqualTo("/start");
        await ExpectAddress(index, "pages/about.md", "/start", false);
    }

    [Test]
    public async Task FolderAddress_Permalink_WithTwoTrailingSlashes_IsStillInvalidAndIgnored()
    {
        var index = await Make([Pages], [F("pages/g/index.md", ("permalink", "/start//"))]);

        _ = await Expect<PageRoute>(index, "/g/");
        await ExpectAddress(index, "pages/g/index.md", "/g/", false);
        _ = await Assert.That(await index.ResolveAsync("/start/", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/start", default)).IsEqualTo(RouteNotFound.Instance);
    }

    [Test]
    [Arguments("//")]
    [Arguments("/a//")]
    [Arguments("/a//b/")]
    [Arguments("/a?x/")]
    [Arguments("/a%41/")]
    [Arguments("/media/")]
    [Arguments("/a\\b/")]
    public async Task FolderAddress_Permalink_WithTrailingSlash_StaysStrictOtherwise(string permalink)
    {
        var index = await Make([Pages], [F("pages/g/index.md", ("permalink", permalink))]);

        _ = await Expect<PageRoute>(index, "/g/");
        await ExpectAddress(index, "pages/g/index.md", "/g/", false);
    }

    [Test]
    public async Task FolderAddress_Permalink_SlashAndPlainForm_CollideAsEqualPermalinks()
    {
        var index = await Make(
            [Pages],
            [F("pages/a.md", ("permalink", "/start")), F("pages/b.md", ("permalink", "/start/"))]
        );

        _ = await Assert.That(await index.ResolveAsync("/start", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/start/", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/a");
        _ = await Expect<PageRoute>(index, "/b");
        await ExpectAddress(index, "pages/a.md", "/a", false);
        await ExpectAddress(index, "pages/b.md", "/b", false);
    }

    [Test]
    public async Task FolderAddress_Permalink_WithTrailingSlash_PageLocalFilesFollowTheNormalizedPermalink()
    {
        var index = await Make([Pages], [F("pages/g/index.md", ("permalink", "/start/")), F("pages/g/pic.png")]);

        _ = await Expect<PageAssetRoute>(index, "/start/pic.png");
        _ = await Assert.That(await index.ResolveAsync("/start//pic.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That((await Expect<RouteRedirect>(index, "/g/pic.png")).Target).IsEqualTo("/start/pic.png");
    }

    [Test]
    public async Task FolderAddress_Permalink_WithTrailingSlash_NeverChainsRedirects()
    {
        var index = await Make(
            [Pages],
            [F("pages/g/index.md", ("permalink", "/start/")), F("pages/about.md", ("permalink", "/solo/"))]
        );

        foreach (var path in new[] { "/start", "/start/", "/g", "/g/", "/solo", "/solo/", "/about", "/about/" })
        {
            var result = await index.ResolveAsync(path, default);
            if (result is RouteRedirect redirect)
            {
                _ = await Assert.That(await index.ResolveAsync(redirect.Target, default)).IsTypeOf<PageRoute>();
            }
        }
    }

    [Test]
    public async Task FolderAddress_MoreThanOneTrailingSlash_IsNotFound()
    {
        var index = await Make([Pages], [F("pages/docs/guide/index.md"), F("pages/about.md")]);

        _ = await Assert.That(await index.ResolveAsync("/docs/guide//", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/about//", default)).IsEqualTo(RouteNotFound.Instance);
    }

    // Permalink validation before saving (ValidatePermalinkAsync): same rules as indexing.

    private static readonly string[] HostilePermalinks =
    [
        "",
        "about",
        "about/us",
        "//evil.example",
        "//evil.example/a",
        "///a",
        "/\\evil.example",
        "\\evil.example",
        "/\\/evil.example",
        "/a\\b",
        "http://evil.example/a",
        "https://evil.example",
        "javascript:alert(1)",
        "/http://evil.example",
        "/a//b",
        "/a//",
        "/a/b//",
        "/a/./b",
        "/a/../b",
        "/.",
        "/..",
        "/./a",
        "/../a",
        "/a/..",
        "/a?x=1",
        "/a#top",
        "/?x",
        "/#x",
        "/a b",
        " /a",
        "/a ",
        "/a\tb",
        "/a\nb",
        "/a\r\nLocation: http://evil.example",
        "/a\u0000b",
        "/a\u007fb",
        "/a\u0085b",
        "/a\u2028b",
        "/a\u202eb",
        "/a\u200bb",
        "/a%2fb",
        "/a%2Fb",
        "/a%5cb",
        "/a%5Cb",
        "/%2e%2e/a",
        "/%2E/a",
        "/a/%2e%2E",
        "/a%00b",
        "/a%0d%0aLocation:%20x",
        "/a%09b",
        "/a%7fb",
        "/a%41",
        "/media",
        "/media/logo.png",
        "/Media/logo.png",
        "/_framework",
        "/_framework/blazor.js",
        "/_content/pkg/a.css",
        "/_blazor",
        "/_blazor/negotiate",
        "/_BLAZOR/x",
        "/_forgecms",
        "/_forgecms/x",
        "/_FORGECMS/x",
    ];

    /// <summary>Gets the hostile permalinks the indexing tests use, one per test case.</summary>
    /// <returns>The values.</returns>
    public static IEnumerable<Func<string>> Hostile() => HostilePermalinks.Select(v => (Func<string>)(() => v));

    [Test]
    [MethodDataSource(nameof(Hostile))]
    public async Task ValidatePermalink_Hostile_IsInvalid(string value)
    {
        var index = await Make([Pages], [F("pages/x.md"), F("pages/y.md")]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Code).IsEqualTo("InvalidPermalink");
        _ = await Assert.That(result.Message).IsNotNull();
    }

    [Test]
    [Arguments("/new")]
    [Arguments("/new/")]
    [Arguments("/a/b/c")]
    [Arguments("/media2")]
    [Arguments("/\u00fcber")]
    public async Task ValidatePermalink_ValidValue_IsValid(string value)
    {
        var index = await Make([Pages], [F("pages/x.md")]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

        _ = await Assert.That(result).IsEqualTo(PermalinkValidation.Valid);
    }

    [Test]
    public async Task ValidatePermalink_Root_IsValidWhenNothingElseHasIt_AndACollisionWithTheRootOverview()
    {
        var posts = await Make([Posts], [F("posts/x.md")]);
        var pages = await Make([Pages], [F("pages/x.md")]);

        _ = await Assert
            .That(await posts.ValidatePermalinkAsync(new ContentPath("posts/x.md"), "/", default))
            .IsEqualTo(PermalinkValidation.Valid);
        _ = await Assert
            .That((await pages.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/", default)).Code)
            .IsEqualTo("PermalinkCollision");
    }

    [Test]
    public async Task ValidatePermalink_AtMaximumLength_IsValidAndOneMoreIsNot()
    {
        var index = await Make([Pages], [F("pages/x.md")]);
        var max = "/" + new string('a', 2047);

        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), max, default)).IsValid)
            .IsTrue();
        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), max + "a", default)).IsValid)
            .IsFalse();
    }

    [Test]
    public async Task ValidatePermalink_Null_Throws()
    {
        var index = await Make([Pages], [F("pages/x.md")]);

        _ = await Assert
            .That(async () => await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), null!, default))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task ValidatePermalink_Cancelled_Throws()
    {
        var index = await Make([Pages], [F("pages/x.md")]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/a", cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    [Arguments("/media")]
    [Arguments("/Media/logo.png")]
    [Arguments("/_framework/x")]
    [Arguments("/_content/x")]
    [Arguments("/_BLAZOR")]
    [Arguments("/_forgecms")]
    [Arguments("/_forgecms/x")]
    [Arguments("/_FORGECMS/x")]
    public async Task ValidatePermalink_ReservedPrefix_IsInvalid(string value)
    {
        var index = await Make([Pages], [F("pages/x.md")]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

        _ = await Assert.That(result.Code).IsEqualTo("InvalidPermalink");
    }

    [Test]
    public async Task ValidatePermalink_AddressOfAnotherPage_IsACollision_WithOrWithoutTrailingSlash()
    {
        var index = await Make([Pages], [F("pages/x.md"), F("pages/other.md"), F("pages/docs/guide/index.md")]);

        foreach (var value in new[] { "/other", "/other/", "/docs/guide", "/docs/guide/" })
        {
            var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

            _ = await Assert.That(result.IsValid).IsFalse();
            _ = await Assert.That(result.Code).IsEqualTo("PermalinkCollision");
            _ = await Assert.That(result.Message).IsNotNull();
        }
    }

    [Test]
    public async Task ValidatePermalink_PermalinkOfAnotherPage_IsACollision()
    {
        var index = await Make([Pages], [F("pages/x.md"), F("pages/other.md", ("permalink", "/taken"))]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/taken", default);

        _ = await Assert.That(result.Code).IsEqualTo("PermalinkCollision");
    }

    [Test]
    public async Task ValidatePermalink_OverviewOrAssetOfAnotherItem_IsACollision()
    {
        var index = await Make(
            [Pages],
            [F("pages/x.md"), F("pages/docs/a.md"), F("pages/team/index.md"), F("pages/team/photo.png")]
        );

        foreach (var value in new[] { "/docs", "/team/photo.png" })
        {
            var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

            _ = await Assert.That(result.Code).IsEqualTo("PermalinkCollision");
        }
    }

    [Test]
    public async Task ValidatePermalink_OwnDerivedAddressAndOwnPermalink_AreNoCollision()
    {
        var index = await Make([Pages], [F("pages/x.md", ("permalink", "/mine")), F("pages/y.md")]);

        foreach (var value in new[] { "/x", "/mine", "/mine/" })
        {
            var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

            _ = await Assert.That(result).IsEqualTo(PermalinkValidation.Valid);
        }
    }

    [Test]
    public async Task ValidatePermalink_NewItem_IsComparedWithEveryExistingAddress()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/new.md"), "/fresh", default)).IsValid)
            .IsTrue();
        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/new.md"), "/other", default)).Code)
            .IsEqualTo("PermalinkCollision");
    }

    [Test]
    public async Task ValidatePermalink_ContestedAddress_StaysACollision_AndNothingChanges()
    {
        var index = await Make(
            [Pages],
            [F("pages/x.md"), F("pages/a.md", ("permalink", "/same")), F("pages/b.md", ("permalink", "/same"))]
        );

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/same", default);

        _ = await Assert.That(result.Code).IsEqualTo("PermalinkCollision");
        _ = await Expect<PageRoute>(index, "/x");
        await ExpectAddress(index, "pages/x.md", "/x", false);
    }

    [Test]
    public async Task ValidatePermalink_AddressOfADraft_IsACollision()
    {
        var index = await Make([Pages], [F("pages/x.md"), F("pages/wip.md", ("draft", true))]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/wip", default);

        _ = await Assert.That(result.Code).IsEqualTo("PermalinkCollision");
    }

    // Moved page-local files take part in the collision check as in indexing.

    [Test]
    public async Task ValidatePermalink_AddressOfAMovedFileOfAnotherPage_IsACollision()
    {
        var index = await Make(
            [Pages],
            [F("pages/x.md"), F("pages/a/index.md", ("permalink", "/moved")), F("pages/a/pic.png")]
        );

        foreach (var value in new[] { "/moved/pic.png", "/moved/pic.png/" })
        {
            var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

            _ = await Assert.That(result.Code).IsEqualTo("PermalinkCollision");
        }
    }

    [Test]
    public async Task ValidatePermalink_OwnMovedFileAddress_IsNoCollision()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md", ("permalink", "/moved")), F("pages/a/pic.png"), F("pages/b.md")]
        );

        var own = await index.ValidatePermalinkAsync(new ContentPath("pages/a/index.md"), "/moved/pic.png", default);
        var other = await index.ValidatePermalinkAsync(new ContentPath("pages/b.md"), "/moved/pic.png", default);

        _ = await Assert.That(own).IsEqualTo(PermalinkValidation.Valid);
        _ = await Assert.That(other.Code).IsEqualTo("PermalinkCollision");
    }

    [Test]
    public async Task ValidatePermalink_MovedFileOfAPageWithoutValidPermalink_ClaimsNothingNew()
    {
        var index = await Make(
            [Pages],
            [F("pages/x.md"), F("pages/a/index.md", ("permalink", "/bad space")), F("pages/a/pic.png")]
        );

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/bad space/pic.png", default);

        _ = await Assert.That(result.Code).IsEqualTo("InvalidPermalink");
    }

    // The address a not yet stored path would get (GetProspectiveAddressAsync): same rules as indexing.

    private static ValueTask<string?> Prospective(IContentRouteIndex index, string path, string? permalink = null) =>
        index.GetProspectiveAddressAsync(new ContentPath(path), permalink, default);

    [Test]
    public async Task Prospective_NewSingleFilePage_GetsTheDerivedAddress()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        _ = await Assert.That(await Prospective(index, "pages/docs/new.md")).IsEqualTo("/docs/new");
        _ = await Assert.That(await Prospective(index, "pages/new.md")).IsEqualTo("/new");
    }

    [Test]
    public async Task Prospective_NewFolderPage_EndsWithASlash()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        _ = await Assert.That(await Prospective(index, "pages/docs/guide/index.md")).IsEqualTo("/docs/guide/");
        _ = await Assert.That(await Prospective(index, "pages/index.md")).IsEqualTo("/");
    }

    [Test]
    public async Task Prospective_NewPageInASlugCollection_StripsTheDatePrefix()
    {
        var index = await Make([Posts], [F("posts/2025-01-01-old.md")]);

        _ = await Assert.That(await Prospective(index, "posts/2026-03-04-hello.md")).IsEqualTo("/posts/hello");
        _ = await Assert.That(await Prospective(index, "posts/plain.md")).IsEqualTo("/posts/plain");
        _ = await Assert
            .That(await Prospective(index, "posts/2026-03-04-hello/index.md"))
            .IsEqualTo("/posts/2026-03-04-hello/");
    }

    [Test]
    public async Task Prospective_ValidPermalink_MovesThePage_TheFormFollowsTheFile()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        foreach (var value in new[] { "/start", "/start/" })
        {
            _ = await Assert.That(await Prospective(index, "pages/new.md", value)).IsEqualTo("/start");
            _ = await Assert.That(await Prospective(index, "pages/setup/index.md", value)).IsEqualTo("/start/");
        }

        _ = await Assert.That(await Prospective(index, "pages/new.md", "/")).IsEqualTo("/");
        _ = await Assert.That(await Prospective(index, "pages/setup/index.md", "/a/b")).IsEqualTo("/a/b/");
    }

    [Test]
    public async Task Prospective_InvalidPermalink_FallsBackToTheDerivedAddress()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        foreach (
            var value in new[] { "start", "/a b", "//evil.example", "/media/x", "/a//", "/a?x", "http://evil.example" }
        )
        {
            _ = await Assert.That(await Prospective(index, "pages/new.md", value)).IsEqualTo("/new");
        }

        _ = await Assert.That(await Prospective(index, "pages/new.md", null)).IsEqualTo("/new");
        _ = await Assert.That(await Prospective(index, "pages/new.md", string.Empty)).IsEqualTo("/new");
    }

    [Test]
    [MethodDataSource(nameof(Hostile))]
    public async Task Prospective_HostilePermalink_NeverThrows_AndIsIgnored(string value)
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        _ = await Assert.That(await Prospective(index, "pages/new.md", value)).IsEqualTo("/new");
    }

    [Test]
    public async Task Prospective_VeryLongInput_IsBounded_AndIgnored()
    {
        var index = await Make([Pages], [F("pages/other.md")]);
        var long1 = "/" + new string('a', 100_000);

        _ = await Assert.That(await Prospective(index, "pages/new.md", long1)).IsEqualTo("/new");
        _ = await Assert
            .That(await Prospective(index, "pages/" + new string('b', 5000) + ".md"))
            .IsEqualTo("/" + new string('b', 5000));
    }

    [Test]
    public async Task Prospective_PathOutsideEveryCollection_IsNull()
    {
        var index = await Make([Pages, Posts], [F("pages/other.md")]);

        foreach (var path in new[] { "elsewhere/x.md", "x.md", "pagesx/x.md", "pages" })
        {
            _ = await Assert.That(await Prospective(index, path, "/start")).IsNull();
        }
    }

    [Test]
    public async Task Prospective_NotAPage_IsNull()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        foreach (var path in new[] { "pages/pic.png", "pages/docs/readme.txt", "pages/new.md.bak", "pages/.md" })
        {
            _ = await Assert.That(await Prospective(index, path)).IsNull();
        }
    }

    [Test]
    public async Task Prospective_IgnoredNames_AreNull()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        foreach (
            var path in new[]
            {
                "pages/_private.md",
                "pages/docs/_private.md",
                "pages/.hidden.md",
                "pages/.git/x.md",
                "pages/docs/.draft/index.md",
                "pages/_index.md",
                "pages/docs/_index.md",
            }
        )
        {
            _ = await Assert.That(await Prospective(index, path, "/start")).IsNull();
        }
    }

    [Test]
    public async Task Prospective_KnownPath_UsesTheGivenPermalink_NotTheStoredOne()
    {
        var index = await Make([Pages], [F("pages/x.md", ("permalink", "/mine")), F("pages/y.md")]);

        _ = await Assert.That(await Prospective(index, "pages/x.md", "/mine")).IsEqualTo("/mine");
        _ = await Assert.That(await Prospective(index, "pages/x.md", "/changed")).IsEqualTo("/changed");
        _ = await Assert.That(await Prospective(index, "pages/x.md")).IsEqualTo("/x");
        _ = await Assert.That(await Prospective(index, "pages/y.md", "/mine/")).IsEqualTo("/mine");
    }

    [Test]
    public async Task Prospective_AddressOfAnExistingPage_IsReturned_AndValidationReportsTheCollision()
    {
        var index = await Make([Pages], [F("pages/about/index.md"), F("pages/other.md")]);

        _ = await Assert.That(await Prospective(index, "pages/about.md")).IsEqualTo("/about");
        _ = await Assert.That(await Prospective(index, "pages/new.md", "/other")).IsEqualTo("/other");
        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/about.md"), "/about", default)).Code)
            .IsEqualTo("PermalinkCollision");
    }

    [Test]
    public async Task Prospective_StoresNothing()
    {
        var index = await Make([Pages], [F("pages/other.md")]);

        _ = await Prospective(index, "pages/new.md", "/start");
        _ = await Prospective(index, "pages/docs/guide/index.md");

        _ = await Assert.That(await index.ResolveAsync("/start", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/new", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/docs/guide/", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.GetAddressAsync(new ContentPath("pages/new.md"), default)).IsNull();
        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/z.md"), "/start", default)).IsValid)
            .IsTrue();
    }

    [Test]
    public async Task Prospective_Cancelled_Throws()
    {
        var index = await Make([Pages], [F("pages/other.md")]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await index.GetProspectiveAddressAsync(new ContentPath("pages/n.md"), null, cts.Token))
            .Throws<OperationCanceledException>();
    }

    // The addresses a prospective item claims that another item has (GetProspectiveCollisionsAsync): moved
    // page-local files and a derived address that is not a valid permalink form.

    private static async Task<IReadOnlyList<(string Address, string Code)>> Collisions(
        IContentRouteIndex index,
        string path,
        string? permalink = null
    ) =>
        [
            .. (await index.GetProspectiveCollisionsAsync(new ContentPath(path), permalink, default)).Select(c =>
                (c.Address, c.Code)
            ),
        ];

    [Test]
    public async Task Collisions_MovedFile_AgainstAPage_IsReported()
    {
        // The draft page of the name "pic.png" holds /moved/pic.png without making an overview of /moved.
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("pages/moved/pic.png.md", ("draft", true))]
        );

        _ = await Assert
            .That(await Collisions(index, "pages/a/index.md", "/moved"))
            .IsEquivalentTo([("/moved/pic.png", "PermalinkCollision")]);
        _ = await Assert
            .That(await Collisions(index, "pages/a/index.md", "/moved/"))
            .IsEquivalentTo([("/moved/pic.png", "PermalinkCollision")]);
        _ = await Assert.That(await Collisions(index, "pages/a/index.md", "/free")).IsEmpty();
    }

    [Test]
    public async Task Collisions_MovedFile_AgainstAnOverview_IsReported()
    {
        var index = await Make(
            [Pages, new("deep", "deep", "/moved/pic.png/{slug}")],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("deep/p.md")]
        );

        _ = await Assert
            .That(await Collisions(index, "pages/a/index.md", "/moved"))
            .IsEquivalentTo([("/moved/pic.png", "PermalinkCollision")]);
    }

    [Test]
    public async Task Collisions_MovedFile_AgainstAPermalink_IsReported()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("pages/b.md", ("permalink", "/moved/pic.png"))]
        );

        _ = await Assert
            .That(await Collisions(index, "pages/a/index.md", "/moved"))
            .IsEquivalentTo([("/moved/pic.png", "PermalinkCollision")]);
    }

    [Test]
    public async Task Collisions_RootPermalink_ComparesTheFilesAtTheRoot()
    {
        var index = await Make(
            [Pages, Flat],
            [F("pages/a/index.md", ("draft", true)), F("pages/a/pic.png"), F("flat/pic.png.md", ("draft", true))]
        );

        _ = await Assert
            .That(await Collisions(index, "pages/a/index.md", "/"))
            .IsEquivalentTo([("/pic.png", "PermalinkCollision")]);
    }

    [Test]
    public async Task Collisions_OnlyTheCollidingFilesAreReported()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/a/index.md"),
                F("pages/a/pic.png"),
                F("pages/a/other.png"),
                F("pages/moved/pic.png.md", ("draft", true)),
            ]
        );

        _ = await Assert
            .That(await Collisions(index, "pages/a/index.md", "/moved"))
            .IsEquivalentTo([("/moved/pic.png", "PermalinkCollision")]);
    }

    [Test]
    public async Task Collisions_OwnFilesAndOwnCurrentAddresses_AreNoCollision()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md", ("permalink", "/moved")), F("pages/a/pic.png"), F("pages/other.md")]
        );

        // The same permalink again, a new one, and none: the page never collides with its own files.
        _ = await Assert.That(await Collisions(index, "pages/a/index.md", "/moved")).IsEmpty();
        _ = await Assert.That(await Collisions(index, "pages/a/index.md", "/elsewhere")).IsEmpty();
        _ = await Assert.That(await Collisions(index, "pages/a/index.md")).IsEmpty();
    }

    [Test]
    public async Task Collisions_PageWithoutPageLocalFiles_ClaimsNothingMore()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/a/index.md"),
                F("pages/s.md"),
                F("pages/f/index.md"),
                F("pages/f/pic.png"),
                F("pages/f/sibling.md"),
                F("pages/moved/pic.png.md", ("draft", true)),
            ]
        );

        // A page beside an index.md with files is not that folder page: the files do not follow it.
        _ = await Assert.That(await Collisions(index, "pages/f/sibling.md", "/moved")).IsEmpty();

        _ = await Assert.That(await Collisions(index, "pages/a/index.md", "/moved")).IsEmpty();
        _ = await Assert.That(await Collisions(index, "pages/s.md", "/moved")).IsEmpty();
        _ = await Assert.That(await Collisions(index, "pages/new/index.md", "/moved")).IsEmpty();
    }

    [Test]
    public async Task Collisions_ContestedPermalink_MovesNothing_SoNoFileIsReported()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/a/index.md"),
                F("pages/a/pic.png"),
                F("pages/b.md", ("permalink", "/moved")),
                F("pages/moved/pic.png.md", ("draft", true)),
            ]
        );

        _ = await Assert.That(await Collisions(index, "pages/a/index.md", "/moved")).IsEmpty();
        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/a/index.md"), "/moved", default)).Code)
            .IsEqualTo("PermalinkCollision");
    }

    [Test]
    public async Task Collisions_FileWhoseMovedAddressIsInvalid_IsNotReported()
    {
        // A file name with a space is not moved (and not served); it claims no address, so nothing collides.
        var index = await Make(
            [Pages],
            [
                F("pages/a/index.md"),
                F("pages/a/my pic.png"),
                F("pages/b.md", ("permalink", "/moved/my pic.png")),
                F("pages/moved/my pic.png.md", ("draft", true)),
            ]
        );

        _ = await Assert.That(await Collisions(index, "pages/a/index.md", "/moved")).IsEmpty();
    }

    [Test]
    public async Task Collisions_DerivedAddressThatIsNotAValidPermalink_IsComparedWithExistingAddresses()
    {
        var index = await Make([Pages, Flat], [F("pages/my page.md"), F("flat/other page.md"), F("flat/my page.md")]);

        // The derived address contains a space: the permalink validation would only say "invalid form".
        _ = await Assert
            .That(await Collisions(index, "pages/my page.md"))
            .IsEquivalentTo([("/my page", "DuplicateRoute")]);
        _ = await Assert
            .That(await Collisions(index, "pages/my page.md", "/free"))
            .IsEquivalentTo([("/my page", "DuplicateRoute")]);
        _ = await Assert.That(await Collisions(index, "pages/new page.md")).IsEmpty();
        _ = await Assert
            .That(await Collisions(index, "pages/other page.md"))
            .IsEquivalentTo([("/other page", "DuplicateRoute")]);
    }

    [Test]
    public async Task Collisions_DerivedAddress_OfAnotherPagesPermalink_AndOfAFilePage_IsReported()
    {
        var index = await Make(
            [Pages],
            [F("pages/b.md", ("permalink", "/taken")), F("pages/c/index.md"), F("pages/c/pic.png")]
        );

        _ = await Assert.That(await Collisions(index, "pages/taken.md")).IsEquivalentTo([("/taken", "DuplicateRoute")]);
        _ = await Assert
            .That(await Collisions(index, "pages/c/pic.png.md"))
            .IsEquivalentTo([("/c/pic.png", "DuplicateRoute")]);
        _ = await Assert.That(await Collisions(index, "pages/b.md", "/taken")).IsEmpty();
    }

    [Test]
    public async Task Collisions_ValidPermalinkEqualToTheDerivedAddress_IsLeftToTheValidation()
    {
        var index = await Make([Pages, Flat], [F("pages/x.md"), F("flat/x.md")]);

        _ = await Assert.That(await Collisions(index, "pages/x.md", "/x")).IsEmpty();
        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/new.md"), "/x", default)).Code)
            .IsEqualTo("PermalinkCollision");
    }

    [Test]
    public async Task Collisions_FilesBeyondTheCap_AreNotCompared()
    {
        var files = new List<RouteSeedFile> { F("pages/a/index.md") };
        files.AddRange(Enumerable.Range(0, 300).Select(i => F($"pages/a/f{i:000}.png")));
        // Names in ordinal order: f255 is the last file that is compared, f256 the first that is not.
        files.Add(F("posts/f255.png.md", ("draft", true)));
        files.Add(F("posts/f256.png.md", ("draft", true)));
        var index = await Make([Pages, new("posts", "posts", "/blog/{slug}")], files);

        _ = await Assert
            .That(await Collisions(index, "pages/a/index.md", "/blog"))
            .IsEquivalentTo([("/blog/f255.png", "PermalinkCollision")]);
    }

    [Test]
    [MethodDataSource(nameof(Hostile))]
    public async Task Collisions_HostilePermalink_NeverThrows_AndIsIgnored(string value)
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("pages/moved/pic.png.md", ("draft", true))]
        );

        _ = await Assert.That(await Collisions(index, "pages/a/index.md", value)).IsEmpty();
    }

    [Test]
    public async Task Collisions_VeryLongOrMalformedInput_IsBounded_AndNeverThrows()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/pic.png")]);
        var long1 = "/" + new string('a', 100_000);

        _ = await Assert.That(await Collisions(index, "pages/a/index.md", long1)).IsEmpty();
        _ = await Assert.That(await Collisions(index, "pages/a/index.md", string.Empty)).IsEmpty();
        _ = await Assert.That(await Collisions(index, "pages/" + new string('b', 5000) + ".md")).IsEmpty();
        foreach (var path in new[] { "elsewhere/x.md", "x.md", "pages", "pages/pic.png", "pages/_x.md", "pages/.x.md" })
        {
            _ = await Assert.That(await Collisions(index, path, "/moved")).IsEmpty();
        }
    }

    [Test]
    public async Task Collisions_StoresNothing()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("pages/moved/pic.png.md", ("draft", true))]
        );

        _ = await Collisions(index, "pages/a/index.md", "/moved");
        _ = await Collisions(index, "pages/new/index.md", "/start");

        _ = await Assert.That(await index.ResolveAsync("/moved/pic.png", default)).IsTypeOf<PageRoute>();
        _ = await Assert.That(await index.ResolveAsync("/moved", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/start/", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.GetAddressAsync(new ContentPath("pages/a/index.md"), default)).IsNotNull();
        _ = await Assert.That((await Collisions(index, "pages/a/index.md", "/moved")).Count).IsEqualTo(1);
    }

    [Test]
    public async Task Collisions_Cancelled_Throws_AndNullPermalinkIsAllowed()
    {
        var index = await Make([Pages], [F("pages/other.md")]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await index.GetProspectiveCollisionsAsync(new ContentPath("pages/n.md"), null, cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert.That(await Collisions(index, "pages/n.md", null)).IsEmpty();
    }

    // The page-local files that would not follow the permalink (GetProspectiveUnmovedFilesAsync): the files for which
    // indexing reports AssetNotMoved.

    private static async Task<IReadOnlyList<string>> Unmoved(
        IContentRouteIndex index,
        string path,
        string? permalink = null
    ) =>
        [
            .. (await index.GetProspectiveUnmovedFilesAsync(new ContentPath(path), permalink, default)).Select(f =>
                f.FileName
            ),
        ];

    [Test]
    [Arguments("my pic.png")]
    [Arguments("a?b.png")]
    [Arguments("a#b.png")]
    [Arguments("a%41b.png")]
    [Arguments("a\u0007b.png")]
    public async Task Unmoved_FileNameThatBreaksTheAddressRules_IsReported(string name)
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/" + name), F("pages/a/pic.png")]);

        var found = await index.GetProspectiveUnmovedFilesAsync(new ContentPath("pages/a/index.md"), "/moved", default);

        _ = await Assert.That(found.Select(f => f.FileName)).IsEquivalentTo([name]);
        _ = await Assert.That(string.IsNullOrWhiteSpace(found[0].Reason)).IsFalse();
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/moved/")).IsEquivalentTo([name]);
    }

    [Test]
    public async Task Unmoved_ValidFileNames_AreNotReported()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("pages/a/Doc-1_x.v2.pdf"), F("pages/a/ünï.png")]
        );

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/moved")).IsEmpty();
    }

    [Test]
    public async Task Unmoved_ReportsInOrdinalOrder()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/z z.png"), F("pages/a/b b.png")]);

        _ = await Assert
            .That(string.Join('|', await Unmoved(index, "pages/a/index.md", "/moved")))
            .IsEqualTo("b b.png|z z.png");
    }

    [Test]
    public async Task Unmoved_RootPermalink_PutsTheFileAtTheRoot()
    {
        // A draft does not claim the overview of "/", so the root permalink is not contested.
        var index = await Make(
            [Pages],
            [F("pages/a/index.md", ("draft", true)), F("pages/a/my pic.png"), F("pages/a/pic.png")]
        );

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/")).IsEquivalentTo(["my pic.png"]);
    }

    [Test]
    public async Task Unmoved_PermalinkThatMakesTheMovedAddressTooLong_IsReported()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/pic.png")]);
        var permalink = "/" + new string('a', 2040);

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", permalink)).IsEquivalentTo(["pic.png"]);
    }

    [Test]
    public async Task Unmoved_NoEntryWithoutAValidUsablePermalink()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/my pic.png")]);

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", null)).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/bad path")).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/media/x")).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/a")).IsEmpty();
    }

    [Test]
    public async Task Unmoved_PermalinkEqualToTheDerivedAddress_MovesNothing()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/my pic.png")]);

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/a/")).IsEmpty();
    }

    [Test]
    public async Task Unmoved_ContestedPermalink_MovesNothing()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/my pic.png"), F("pages/b.md", ("permalink", "/moved"))]
        );

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/moved")).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/free")).IsEquivalentTo(["my pic.png"]);
    }

    [Test]
    public async Task Unmoved_ContestedDerivedAddress_MovesNothing()
    {
        // The page of a name that is no valid permalink form contests the derived address of another collection.
        var index = await Make(
            [Pages, Flat],
            [F("pages/a/index.md"), F("pages/a/my pic.png"), F("flat/a.md", ("draft", true))]
        );

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/moved")).IsEmpty();
    }

    [Test]
    public async Task Unmoved_SingleFilePageAndPageWithoutFiles_HaveNoEntry()
    {
        var index = await Make([Pages], [F("pages/b.md"), F("pages/b/my pic.png"), F("pages/c/index.md")]);

        _ = await Assert.That(await Unmoved(index, "pages/b.md", "/moved")).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/c/index.md", "/moved")).IsEmpty();
    }

    [Test]
    public async Task Unmoved_KeepingTheStoredPermalink_GivesTheAnswerOfIndexingForTheStoredState()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md", ("permalink", "/moved")), F("pages/a/my pic.png"), F("pages/a/pic.png")]
        );

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/moved")).IsEquivalentTo(["my pic.png"]);
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/other")).IsEquivalentTo(["my pic.png"]);
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", null)).IsEmpty();
    }

    [Test]
    public async Task Unmoved_NewItemAndUnknownPaths_AreHandled()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/my pic.png")]);

        _ = await Assert.That(await Unmoved(index, "pages/new/index.md", "/moved")).IsEmpty();
        foreach (var path in new[] { "elsewhere/x.md", "x.md", "pages", "pages/pic.png", "pages/_x.md", "pages/.x.md" })
        {
            _ = await Assert.That(await Unmoved(index, path, "/moved")).IsEmpty();
        }
    }

    [Test]
    public async Task Unmoved_FilesBeyondTheCap_AreNotLookedAt()
    {
        var files = new List<RouteSeedFile> { F("pages/a/index.md") };
        files.AddRange(Enumerable.Range(0, 300).Select(i => F($"pages/a/f{i:000}.png")));
        // Ordinal order: ' ' sorts before '.', so "f255 x.png" is the 256th name and "f256 x.png" is beyond the cap.
        files.Add(F("pages/a/f255 x.png"));
        files.Add(F("pages/a/f256 x.png"));
        var index = await Make([Pages], files);

        var found = await Unmoved(index, "pages/a/index.md", "/moved");

        _ = await Assert.That(found).Contains("f255 x.png");
        _ = await Assert.That(found).DoesNotContain("f256 x.png");
    }

    [Test]
    [MethodDataSource(nameof(Hostile))]
    public async Task Unmoved_HostilePermalink_NeverThrows_AndIsIgnored(string value)
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/my pic.png")]);

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", value)).IsEmpty();
    }

    [Test]
    public async Task Unmoved_VeryLongOrMalformedInput_IsBounded_AndNeverThrows()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/my pic.png")]);

        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/" + new string('a', 100_000))).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", string.Empty)).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/" + new string('b', 5000) + ".md", "/moved")).IsEmpty();
    }

    [Test]
    public async Task Unmoved_StoresNothing()
    {
        var index = await Make([Pages], [F("pages/a/index.md"), F("pages/a/my pic.png"), F("pages/a/pic.png")]);

        _ = await Unmoved(index, "pages/a/index.md", "/moved");

        _ = await Assert.That(await index.ResolveAsync("/moved/pic.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await index.ResolveAsync("/a/pic.png", default)).IsTypeOf<PageAssetRoute>();
        _ = await Assert.That(await index.ResolveAsync("/a/my pic.png", default)).IsTypeOf<PageAssetRoute>();
        _ = await Assert.That((await Unmoved(index, "pages/a/index.md", "/moved")).Count).IsEqualTo(1);
    }

    [Test]
    public async Task Unmoved_Cancelled_Throws()
    {
        var index = await Make([Pages], [F("pages/other.md")]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () =>
                await index.GetProspectiveUnmovedFilesAsync(new ContentPath("pages/n.md"), null, cts.Token)
            )
            .Throws<OperationCanceledException>();
    }

    // Host-reserved prefixes (ForgeCmsOptions.ReservedPrefixes): a permalink below one is invalid like any other.

    private static readonly ReservedPrefixSet HostApi = new(["/api", "/files/private"]);

    [Test]
    [Arguments("/api")]
    [Arguments("/api/landing")]
    [Arguments("/api/landing/")]
    [Arguments("/API/Landing")]
    [Arguments("/files/private/x")]
    public async Task HostReserved_Permalink_IsIgnoredAndPageStaysAtDerivedAddress(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var index = await Make([Pages], [F("pages/about.md", ("permalink", value)), F("pages/y.md")], HostApi);

        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).Path.Value).IsEqualTo("pages/about.md");
        await ExpectAddress(index, "pages/about.md", "/about", false);
        await ExpectNoRedirectAnywhere(index);
        _ = await Assert.That(await index.ResolveAsync(Normalize(value), default)).IsNotTypeOf<PageRoute>();
    }

    private static string Normalize(string value) => value.Length > 1 && value[^1] == '/' ? value[..^1] : value;

    [Test]
    [Arguments("/apix")]
    [Arguments("/files/privat")]
    [Arguments("/files/private-x")]
    [Arguments("/files")]
    [Arguments("/x/api")]
    public async Task HostReserved_PrefixIsSegmentExact_SimilarPermalinkIsValid(string value)
    {
        var index = await Make([Pages], [F("pages/about.md", ("permalink", value))], HostApi);

        _ = await Assert.That((await Expect<PageRoute>(index, value)).Path.Value).IsEqualTo("pages/about.md");
        await ExpectAddress(index, "pages/about.md", value, false);
        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/about.md"), value, default);
        _ = await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    [Arguments("/api")]
    [Arguments("/api/x")]
    [Arguments("/API/x/")]
    [Arguments("/files/private")]
    public async Task HostReserved_ValidatePermalink_IsInvalid(string value)
    {
        var index = await Make([Pages], [F("pages/x.md")], HostApi);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), value, default);

        _ = await Assert.That(result.IsValid).IsFalse();
        _ = await Assert.That(result.Code).IsEqualTo("InvalidPermalink");
    }

    [Test]
    public async Task HostReserved_NotGiven_TheSameAddressIsValid()
    {
        var index = await Make([Pages], [F("pages/x.md")]);

        var result = await index.ValidatePermalinkAsync(new ContentPath("pages/x.md"), "/api/x", default);

        _ = await Assert.That(result.IsValid).IsTrue();
    }

    [Test]
    public async Task HostReserved_Prospective_FallsBackAndMovesNothing()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md"), F("pages/a/pic.png"), F("pages/other.md"), F("pages/n.md")],
            HostApi
        );

        _ = await Assert.That(await Prospective(index, "pages/n.md", "/api/new")).IsEqualTo("/n");
        _ = await Assert.That(await Prospective(index, "pages/a/index.md", "/api/new")).IsEqualTo("/a/");
        _ = await Assert.That(await Collisions(index, "pages/a/index.md", "/api/new")).IsEmpty();
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/api/new")).IsEmpty();
        _ = await Assert.That(await Prospective(index, "pages/n.md", "/apix")).IsEqualTo("/apix");
    }

    [Test]
    public async Task HostReserved_PermalinkPage_MovesNothing()
    {
        var index = await Make(
            [Pages],
            [F("pages/team/index.md", ("permalink", "/api/team")), F("pages/team/a.png")],
            HostApi
        );

        _ = await Assert.That(await index.ResolveAsync("/api/team/a.png", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Expect<PageRoute>(index, "/team/");
        _ = await Expect<PageAssetRoute>(index, "/team/a.png");
    }

    [Test]
    public async Task HostReserved_MovedFileBelowAPrefix_IsNotMoved()
    {
        var index = await Make(
            [Pages],
            [F("pages/a/index.md", ("permalink", "/files")), F("pages/a/private"), F("pages/a/pic.png")],
            HostApi
        );

        _ = await Expect<PageAssetRoute>(index, "/files/pic.png");
        _ = await Assert.That(await index.ResolveAsync("/files/private", default)).IsEqualTo(RouteNotFound.Instance);
        _ = await Assert.That(await Unmoved(index, "pages/a/index.md", "/files")).IsEquivalentTo(["private"]);
    }

    // Publicly listed items of an overview page (GetListedItemsAsync).

    private static readonly ContentSort OrderAsc = new(ContentSortField.Order, SortDirection.Ascending);

    [Test]
    public async Task Listed_ReturnsThePathsOfThePageInOrderAndTheTotal()
    {
        var index = await Make(
            [Posts],
            [F("posts/c.md", ("order", 3)), F("posts/a.md", ("order", 1)), F("posts/b.md", ("order", 2))]
        );

        var first = await index.GetListedItemsAsync("posts", null, null, 1, 2, default);
        var second = await index.GetListedItemsAsync("posts", null, null, 2, 2, default);

        _ = await Assert.That(Paths(first)).IsEquivalentTo(["posts/a.md", "posts/b.md"]);
        _ = await Assert.That(first.TotalCount).IsEqualTo(3);
        _ = await Assert.That(Paths(second)).IsEquivalentTo(["posts/c.md"]);
        _ = await Assert.That(second.TotalCount).IsEqualTo(3);
    }

    [Test]
    public async Task Listed_DraftByOwnFlagAndByCascade_AreNotListed()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/a.md"),
                F("posts/own.md", ("draft", true)),
                new RouteSeedFile("posts/wip/_index.md", Fm(("cascade", Fm(("draft", true))))),
                F("posts/wip/b.md"),
            ]
        );

        var result = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Listed_CascadeDraftOverriddenByTheItemItself_IsListed()
    {
        var index = await Make(
            [Posts],
            [
                new RouteSeedFile("posts/wip/_index.md", Fm(("cascade", Fm(("draft", true))))),
                F("posts/wip/b.md", ("draft", false)),
                F("posts/wip/c.md"),
            ]
        );

        var result = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["posts/wip/b.md"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Listed_DuplicateRoute_NeitherFileIsListed()
    {
        var index = await Make([Posts], [F("posts/a/x.md"), F("posts/b/x.md"), F("posts/other.md")]);

        var result = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["posts/other.md"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Listed_PermalinkTakingTheAddressOfAnotherPage_HidesThatPageNotTheMovedOne()
    {
        var index = await Make([Posts], [F("posts/a.md", ("permalink", "/posts/b")), F("posts/b.md"), F("posts/c.md")]);

        var result = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);

        // /posts/b is contested and served by nobody; the moved page stays at its derived address.
        _ = await Assert.That(Paths(result)).IsEquivalentTo(["posts/a.md", "posts/c.md"]);
        _ = await Assert.That(result.TotalCount).IsEqualTo(2);
    }

    [Test]
    public async Task Listed_ItemWithAPermalink_IsListedByItsFilePath()
    {
        var index = await Make([Posts], [F("posts/a.md", ("permalink", "/moved")), F("posts/b.md")]);

        var result = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["posts/a.md", "posts/b.md"]);
    }

    [Test]
    public async Task Listed_SectionFileAndPageLocalFiles_AreNeverItems()
    {
        var index = await Make(
            [Pages],
            [F("pages/docs/_index.md", ("title", "Docs")), F("pages/docs/a/index.md"), F("pages/docs/a/pic.png")]
        );

        var result = await index.GetListedItemsAsync("pages", null, null, 1, 10, default);

        _ = await Assert.That(Paths(result)).IsEquivalentTo(["pages/docs/a/index.md"]);
    }

    [Test]
    public async Task Listed_OtherCollectionsAndUnknownCollection()
    {
        var index = await Make([Pages, Posts], [F("pages/a.md"), F("posts/p.md")]);

        var posts = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);
        var none = await index.GetListedItemsAsync("nope", null, null, 1, 10, default);

        _ = await Assert.That(Paths(posts)).IsEquivalentTo(["posts/p.md"]);
        _ = await Assert.That(Paths(none)).IsEmpty();
        _ = await Assert.That(none.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Listed_FolderOfAPathCollection_ListsDirectPagesAndSubfolderIndexPages()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/docs/a.md", ("order", 1)),
                F("pages/docs/b/index.md", ("order", 2)),
                F("pages/docs/b/deep.md", ("order", 3)),
                F("pages/docs/c/d/index.md", ("order", 4)),
                F("pages/docs/_index.md"),
                F("pages/other.md", ("order", 5)),
            ]
        );

        var folder = await index.GetListedItemsAsync("pages", new ContentPath("pages/docs"), null, 1, 10, default);
        var outside = await index.GetListedItemsAsync("pages", new ContentPath("elsewhere"), null, 1, 10, default);

        _ = await Assert.That(Paths(folder)).IsEquivalentTo(["pages/docs/a.md", "pages/docs/b/index.md"]);
        _ = await Assert.That(folder.TotalCount).IsEqualTo(2);
        _ = await Assert.That(outside.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Listed_FolderOfASlugCollection_IsOnlyTheCollectionFolderAndListsEveryDepth()
    {
        var index = await Make([Posts], [F("posts/a.md"), F("posts/2026/b.md")]);

        var root = await index.GetListedItemsAsync("posts", new ContentPath("posts"), null, 1, 10, default);
        var sub = await index.GetListedItemsAsync("posts", new ContentPath("posts/2026"), null, 1, 10, default);

        _ = await Assert.That(Paths(root)).IsEquivalentTo(["posts/2026/b.md", "posts/a.md"]);
        _ = await Assert.That(sub.TotalCount).IsEqualTo(0);
    }

    [Test]
    public async Task Listed_Sort_TiesByPathAndMissingValuesLastInBothDirections()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/d.md", ("order", 2)),
                F("posts/b.md", ("order", 2)),
                F("posts/a.md", ("order", 1)),
                F("posts/z.md"),
                F("posts/y.md"),
            ]
        );

        var asc = await index.GetListedItemsAsync("posts", null, OrderAsc, 1, 10, default);
        var desc = await index.GetListedItemsAsync(
            "posts",
            null,
            new ContentSort(ContentSortField.Order, SortDirection.Descending),
            1,
            10,
            default
        );

        _ = await Assert
            .That(Paths(asc))
            .IsEquivalentTo(
                ["posts/a.md", "posts/b.md", "posts/d.md", "posts/y.md", "posts/z.md"],
                CollectionOrdering.Matching
            );
        _ = await Assert
            .That(Paths(desc))
            .IsEquivalentTo(
                ["posts/b.md", "posts/d.md", "posts/a.md", "posts/y.md", "posts/z.md"],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task Listed_SortByDate_Descending_TiesByPath()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/b.md", ("date", "2026-01-02")),
                F("posts/a.md", ("date", "2026-01-02")),
                F("posts/c.md", ("date", "2026-03-01")),
                F("posts/old.md", ("date", "2025-01-01")),
            ]
        );

        var result = await index.GetListedItemsAsync(
            "posts",
            null,
            new ContentSort(ContentSortField.Date, SortDirection.Descending),
            1,
            10,
            default
        );

        _ = await Assert
            .That(Paths(result))
            .IsEquivalentTo(["posts/c.md", "posts/a.md", "posts/b.md", "posts/old.md"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Listed_SortByTitle_IgnoresCase()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/1.md", ("title", "banana")),
                F("posts/2.md", ("title", "Apple")),
                F("posts/3.md", ("title", "cherry")),
            ]
        );

        var result = await index.GetListedItemsAsync(
            "posts",
            null,
            new ContentSort(ContentSortField.Title, SortDirection.Ascending),
            1,
            10,
            default
        );

        _ = await Assert
            .That(Paths(result))
            .IsEquivalentTo(["posts/2.md", "posts/1.md", "posts/3.md"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Listed_PageBeyondTheLast_IsEmptyWithTheRealTotal()
    {
        var index = await Make([Posts], [F("posts/a.md"), F("posts/b.md"), F("posts/c.md")]);

        var result = await index.GetListedItemsAsync("posts", null, null, 3, 2, default);
        var huge = await index.GetListedItemsAsync("posts", null, null, int.MaxValue, 100, default);

        _ = await Assert.That(Paths(result)).IsEmpty();
        _ = await Assert.That(result.TotalCount).IsEqualTo(3);
        _ = await Assert.That(Paths(huge)).IsEmpty();
        _ = await Assert.That(huge.TotalCount).IsEqualTo(3);
    }

    [Test]
    public async Task Listed_InvalidArguments_Throw()
    {
        var index = await Make([Posts], [F("posts/a.md")]);

        _ = await Assert
            .That(async () => await index.GetListedItemsAsync("posts", null, null, 0, 10, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetListedItemsAsync("posts", null, null, 1, 0, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetListedItemsAsync("posts", null, null, 1, 101, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetListedItemsAsync(null!, null, null, 1, 10, default))
            .Throws<ArgumentNullException>();
        _ = await Assert
            .That((await index.GetListedItemsAsync("posts", null, null, 1, 100, default)).TotalCount)
            .IsEqualTo(1);
    }

    // Terms: tags and categories (WP-208).

    private static List<object?> L(params object?[] values) => [.. values];

    private static string DayOf(int n) => $"2026-03-{n:00}T00:00:00Z";

    [Test]
    public async Task Terms_TermPage_ListsExactlyThePublishedItemsWithTheTag()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/a.md", ("tags", L("dotnet"))),
                F("posts/b.md", ("tags", L("dotnet", "web")), ("draft", true)),
                F("posts/c.md", ("tags", L("web"))),
                F("posts/d.md", ("tags", L("dotnet"))),
                F("posts/e.md"),
            ]
        );

        var listing = await index.GetTermItemsAsync(TermKind.Tag, "dotnet", 1, 10, default);

        _ = await Assert.That(listing).IsNotNull();
        _ = await Assert.That(listing!.Title).IsEqualTo("dotnet");
        _ = await Assert.That(listing.Items.TotalCount).IsEqualTo(2);
        _ = await Assert.That(Paths(listing.Items)).IsEquivalentTo(["posts/a.md", "posts/d.md"]);
    }

    [Test]
    public async Task Terms_Addresses_ResolveToTermRoutesAndRedirectWithoutTheSlash()
    {
        var index = await Make([Posts], [F("posts/a.md", ("tags", L("Web API")), ("categories", "News"))]);

        var tag = await Expect<TermRoute>(index, "/tags/web-api/");
        var category = await Expect<TermRoute>(index, "/categories/news/");
        var overview = await Expect<TermOverviewRoute>(index, "/tags/");
        var categories = await Expect<TermOverviewRoute>(index, "/categories/");
        var redirect = await Expect<RouteRedirect>(index, "/tags/web-api");
        var overviewRedirect = await Expect<RouteRedirect>(index, "/tags");

        _ = await Assert.That(tag.Kind).IsEqualTo(TermKind.Tag);
        _ = await Assert.That(tag.Slug).IsEqualTo("web-api");
        _ = await Assert.That(tag.Title).IsEqualTo("Web API");
        _ = await Assert.That(category.Kind).IsEqualTo(TermKind.Category);
        _ = await Assert.That(overview.Kind).IsEqualTo(TermKind.Tag);
        _ = await Assert.That(categories.Kind).IsEqualTo(TermKind.Category);
        _ = await Assert.That(redirect.Target).IsEqualTo("/tags/web-api/");
        _ = await Assert.That(redirect.IsDraft).IsFalse();
        _ = await Assert.That(overviewRedirect.Target).IsEqualTo("/tags/");
        _ = await Assert.That(await index.ResolveAsync("/tags/unknown/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/tags/web-api//", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/tags/Web-API/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/tags/web-api/page/2/", default)).IsTypeOf<RouteNotFound>();
    }

    [Test]
    public async Task Terms_TermUsedOnlyByDrafts_HasNoPageNoOverviewEntryAndNoOverview()
    {
        var index = await Make([Posts], [F("posts/a.md", ("tags", L("secret")), ("draft", true))]);

        _ = await Assert.That(await index.GetTermItemsAsync(TermKind.Tag, "secret", 1, 10, default)).IsNull();
        _ = await Assert.That(await index.GetTermsAsync(TermKind.Tag, default)).IsEmpty();
        _ = await Assert.That(await index.ResolveAsync("/tags/secret/", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/tags/secret", default)).IsTypeOf<RouteNotFound>();
        _ = await Assert.That(await index.ResolveAsync("/tags/", default)).IsTypeOf<RouteNotFound>();
    }

    [Test]
    public async Task Terms_DraftAndPublished_CountOnlyThePublished()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/a.md", ("tags", L("x"))),
                F("posts/b.md", ("tags", L("x")), ("draft", true)),
                F("posts/c.md", ("tags", L("y")), ("draft", true)),
            ]
        );

        var terms = await index.GetTermsAsync(TermKind.Tag, default);

        _ = await Assert.That(terms.Select(t => (t.Slug, t.Name, t.Count))).IsEquivalentTo([("x", "x", 1)]);
    }

    [Test]
    public async Task Terms_HiddenItems_AreNeverCounted()
    {
        // A cascaded draft and two files claiming one address are not listed in overviews, so they are not on term pages.
        var index = await Make(
            [Posts, Pages],
            [
                F("posts/ok.md", ("tags", L("t"))),
                F("posts/wip/_index.md", ("cascade", Fm(("draft", true)))),
                F("posts/wip/h.md", ("tags", L("t"))),
                F("posts/dup.md", ("tags", L("t"))),
                F("pages/posts/dup.md", ("tags", L("t"))),
                F("pages/page.md", ("tags", L("t"))),
            ]
        );

        var listing = await index.GetTermItemsAsync(TermKind.Tag, "t", 1, 10, default);

        _ = await Assert.That(Paths(listing!.Items)).IsEquivalentTo(["pages/page.md", "posts/ok.md"]);
        _ = await Assert.That(listing.Items.TotalCount).IsEqualTo(2);
        _ = await Assert.That((await index.GetTermsAsync(TermKind.Tag, default)).Single().Count).IsEqualTo(2);
    }

    [Test]
    public async Task Terms_Items_AreNewestFirstDatelessLastThenByTitle()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/old.md", ("tags", "t"), ("date", DayOf(1)), ("title", "Old")),
                F("posts/new.md", ("tags", "t"), ("date", DayOf(3)), ("title", "New")),
                F("posts/same-b.md", ("tags", "t"), ("date", DayOf(2)), ("title", "beta")),
                F("posts/same-a.md", ("tags", "t"), ("date", DayOf(2)), ("title", "Alpha")),
                F("posts/zz-nodate-b.md", ("tags", "t"), ("title", "Zed")),
                F("posts/aa-nodate-a.md", ("tags", "t"), ("title", "yak")),
            ]
        );

        var listing = await index.GetTermItemsAsync(TermKind.Tag, "t", 1, 100, default);

        _ = await Assert
            .That(Paths(listing!.Items))
            .IsEquivalentTo(
                [
                    "posts/new.md",
                    "posts/same-a.md",
                    "posts/same-b.md",
                    "posts/old.md",
                    "posts/aa-nodate-a.md",
                    "posts/zz-nodate-b.md",
                ],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task Terms_Paging_ReturnsPagesAndTheRealTotal()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/a.md", ("tags", "t"), ("date", DayOf(1))),
                F("posts/b.md", ("tags", "t"), ("date", DayOf(2))),
                F("posts/c.md", ("tags", "t"), ("date", DayOf(3))),
            ]
        );

        var second = await index.GetTermItemsAsync(TermKind.Tag, "t", 2, 2, default);
        var beyond = await index.GetTermItemsAsync(TermKind.Tag, "t", 3, 2, default);
        var huge = await index.GetTermItemsAsync(TermKind.Tag, "t", int.MaxValue, 100, default);

        _ = await Assert.That(Paths(second!.Items)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(second.Items.TotalCount).IsEqualTo(3);
        _ = await Assert.That(Paths(beyond!.Items)).IsEmpty();
        _ = await Assert.That(beyond.Items.TotalCount).IsEqualTo(3);
        _ = await Assert.That(Paths(huge!.Items)).IsEmpty();
        _ = await Assert.That(huge.Items.TotalCount).IsEqualTo(3);
    }

    [Test]
    public async Task Terms_InvalidArguments_Throw()
    {
        var index = await Make([Posts], [F("posts/a.md", ("tags", "t"))]);

        _ = await Assert
            .That(async () => await index.GetTermItemsAsync(TermKind.Tag, "t", 0, 10, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetTermItemsAsync(TermKind.Tag, "t", 1, 0, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetTermItemsAsync(TermKind.Tag, "t", 1, 101, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetTermItemsAsync(TermKind.Tag, null!, 1, 10, default))
            .Throws<ArgumentNullException>();
        _ = await Assert.That(await index.GetTermItemsAsync(TermKind.Tag, "other", 1, 10, default)).IsNull();
    }

    [Test]
    public async Task Terms_SlugRule_NormalizesAndKeepsLettersAndDigits()
    {
        var index = await Make(
            [Posts],
            [
                F(
                    "posts/a.md",
                    ("tags", L("Web API", "ÄRGER", "Ｆｕｌｌ", "a  b--c", "<script>alert(1)</script>", "../x/y"))
                ),
            ]
        );

        var slugs = (await index.GetTermsAsync(TermKind.Tag, default))
            .Select(t => t.Slug)
            .Order(StringComparer.Ordinal);

        _ = await Assert
            .That(slugs)
            .IsEquivalentTo(
                ["a-b-c", "full", "script-alert-1-script", "web-api", "x-y", "ärger"],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task Terms_InvalidEntries_AreIgnored()
    {
        var index = await Make(
            [Posts],
            [
                F(
                    "posts/a.md",
                    ("tags", L("ok", "!!!", "   ", "", new string('x', 65), 42, null, Fm(("k", "v")), L("nested")))
                ),
                F("posts/b.md", ("tags", Fm(("k", "v")))),
                F("posts/c.md", ("tags", 7)),
                F("posts/d.md", ("categories", true)),
            ]
        );

        _ = await Assert
            .That((await index.GetTermsAsync(TermKind.Tag, default)).Select(t => t.Slug))
            .IsEquivalentTo(["ok"]);
        _ = await Assert.That(await index.GetTermsAsync(TermKind.Category, default)).IsEmpty();
    }

    [Test]
    public async Task Terms_TermOfExactly64Characters_IsKept()
    {
        var name = new string('x', 64);
        var index = await Make([Posts], [F("posts/a.md", ("tags", name))]);

        _ = await Assert.That(await index.GetTermItemsAsync(TermKind.Tag, name, 1, 10, default)).IsNotNull();
    }

    [Test]
    public async Task Terms_ScalarText_CountsAsOneTerm()
    {
        var index = await Make([Posts], [F("posts/a.md", ("tags", "one, two"))]);

        _ = await Assert
            .That((await index.GetTermsAsync(TermKind.Tag, default)).Select(t => t.Slug))
            .IsEquivalentTo(["one-two"]);
    }

    [Test]
    public async Task Terms_MoreThan50TermsOnAPage_TheRestIsIgnored()
    {
        var many = Enumerable.Range(1, 60).Select(n => (object?)$"t{n:00}").ToArray();
        var index = await Make([Posts], [F("posts/a.md", ("tags", L(many)), ("categories", L(many)))]);

        var tags = await index.GetTermsAsync(TermKind.Tag, default);
        var categories = await index.GetTermsAsync(TermKind.Category, default);

        _ = await Assert.That(tags.Count).IsEqualTo(50);
        _ = await Assert.That(tags[^1].Slug).IsEqualTo("t50");
        _ = await Assert.That(categories.Count).IsEqualTo(50);
    }

    [Test]
    public async Task Terms_MoreThan5000DistinctTermsOnTheSite_TheRestIsIgnored()
    {
        var files = Enumerable
            .Range(0, 101)
            .Select(f =>
                F(
                    $"posts/f{f:000}.md",
                    ("tags", L(Enumerable.Range(0, 50).Select(n => (object?)$"t{f * 50 + n:00000}").ToArray()))
                )
            )
            .Append(F("posts/zlate.md", ("tags", L("t00000", "late-new")), ("categories", "c")))
            .ToList();
        var index = await Make([Posts], files);

        var tags = await index.GetTermsAsync(TermKind.Tag, default);

        _ = await Assert.That(tags.Count).IsEqualTo(5000);
        _ = await Assert.That(tags.Any(t => t.Slug == "late-new")).IsFalse();
        _ = await Assert.That(tags.Single(t => t.Slug == "t00000").Count).IsEqualTo(2);
        _ = await Assert.That(await index.GetTermItemsAsync(TermKind.Tag, "late-new", 1, 10, default)).IsNull();
        // The bound is per kind.
        _ = await Assert.That((await index.GetTermsAsync(TermKind.Category, default)).Count).IsEqualTo(1);
    }

    [Test]
    public async Task Terms_SpellingsWithOneSlug_AreMergedAndTheFirstFileInSortedOrderNames()
    {
        var index = await Make(
            [Posts],
            [
                F("posts/b.md", ("tags", L("dotnet"))),
                F("posts/a.md", ("tags", L("DotNet"))),
                F("posts/c.md", ("tags", L("C#"))),
                F("posts/d.md", ("tags", L("C"))),
            ]
        );

        var terms = await index.GetTermsAsync(TermKind.Tag, default);
        var route = await Expect<TermRoute>(index, "/tags/dotnet/");

        _ = await Assert
            .That(terms.Select(t => (t.Slug, t.Name, t.Count)))
            .IsEquivalentTo([("c", "C#", 2), ("dotnet", "DotNet", 2)]);
        _ = await Assert.That(route.Title).IsEqualTo("DotNet");
        _ = await Assert
            .That((await index.GetTermItemsAsync(TermKind.Tag, "c", 1, 10, default))!.Title)
            .IsEqualTo("C#");
    }

    [Test]
    public async Task Terms_SameItemTwice_IsListedOnce()
    {
        var index = await Make([Posts], [F("posts/a.md", ("tags", L("Dup", "dup", "DUP")))]);

        var listing = await index.GetTermItemsAsync(TermKind.Tag, "dup", 1, 10, default);

        _ = await Assert.That(listing!.Items.TotalCount).IsEqualTo(1);
    }

    [Test]
    public async Task Terms_TagsAndCategories_AreIndependent()
    {
        var index = await Make([Posts], [F("posts/a.md", ("tags", "x")), F("posts/b.md", ("categories", "x"))]);

        var tag = await index.GetTermItemsAsync(TermKind.Tag, "x", 1, 10, default);
        var category = await index.GetTermItemsAsync(TermKind.Category, "x", 1, 10, default);

        _ = await Assert.That(Paths(tag!.Items)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(Paths(category!.Items)).IsEquivalentTo(["posts/b.md"]);
    }

    [Test]
    public async Task Terms_RealContentAtATermAddress_Wins()
    {
        var index = await Make(
            [Pages, Posts],
            [
                F("pages/tags/dotnet.md", ("title", "Real")),
                F("pages/categories/index.md", ("title", "Real categories")),
                F("posts/a.md", ("tags", L("dotnet", "web")), ("categories", "news")),
            ]
        );

        var real = await Expect<PageRoute>(index, "/tags/dotnet");
        var redirectToReal = await Expect<RouteRedirect>(index, "/tags/dotnet/");
        var realOverview = await Expect<PageRoute>(index, "/categories/");
        var web = await Expect<TermRoute>(index, "/tags/web/");
        // The folder pages/tags has an automatic section overview, which is real content as well.
        var tagsOverview = await Expect<SectionOverviewRoute>(index, "/tags/");

        _ = await Assert.That(real.Path.Value).IsEqualTo("pages/tags/dotnet.md");
        _ = await Assert.That(redirectToReal.Target).IsEqualTo("/tags/dotnet");
        _ = await Assert.That(realOverview.Path.Value).IsEqualTo("pages/categories/index.md");
        _ = await Assert.That(web.Slug).IsEqualTo("web");
        _ = await Assert.That(tagsOverview.Collection).IsEqualTo("pages");
        _ = await Assert.That(await index.GetTermItemsAsync(TermKind.Tag, "dotnet", 1, 10, default)).IsNull();
        _ = await Assert
            .That((await index.GetTermsAsync(TermKind.Tag, default)).Select(t => t.Slug))
            .IsEquivalentTo(["web"]);
        // The term page of the same name in the other kind is not affected, the category term page is.
        _ = await Assert.That(await index.ResolveAsync("/categories/news/", default)).IsTypeOf<TermRoute>();
    }

    [Test]
    public async Task Terms_RealContentAtTheFollowingPageAddress_IsReachedFirst()
    {
        var index = await Make(
            [Pages, Posts],
            [F("pages/p.md", ("permalink", "/tags/t/page/2")), F("posts/a.md", ("tags", "t"))]
        );

        _ = await Assert.That(await index.ResolveAsync("/tags/t/page/2", default)).IsTypeOf<PageRoute>();
        _ = await Assert.That(await index.ResolveAsync("/tags/t/", default)).IsTypeOf<TermRoute>();
    }

    [Test]
    public async Task Terms_TermWords_AreNotReservedPrefixes()
    {
        var index = await Make(
            [Pages],
            [F("pages/tags/x.md", ("permalink", "/tags/custom")), F("pages/categories/y.md")]
        );

        _ = await Assert.That(await index.ResolveAsync("/tags/custom", default)).IsTypeOf<PageRoute>();
        _ = await Assert.That(await index.ResolveAsync("/categories/y", default)).IsTypeOf<PageRoute>();
    }

    [Test]
    public async Task Terms_FromEveryCollection_AreSiteWide()
    {
        var index = await Make(
            [Pages, Posts],
            [F("pages/about.md", ("tags", "shared")), F("posts/a.md", ("tags", "shared"))]
        );

        var listing = await index.GetTermItemsAsync(TermKind.Tag, "shared", 1, 10, default);

        _ = await Assert.That(Paths(listing!.Items)).IsEquivalentTo(["pages/about.md", "posts/a.md"]);
    }

    [Test]
    public async Task Terms_UnicodeSlug_IsServedDecoded()
    {
        var index = await Make([Posts], [F("posts/a.md", ("tags", "Ärger"))]);

        _ = await Assert.That(await index.ResolveAsync("/tags/ärger/", default)).IsTypeOf<TermRoute>();
    }

    private static string[] Paths(ListedItems result) => [.. result.Paths.Select(p => p.Value)];

    private ValueTask<IContentRouteIndex> Make(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        ReservedPrefixSet? reserved = null
    ) => CreateAsync(collections, files, reserved ?? ReservedPrefixSet.Default, default);

    private static async Task<T> Expect<T>(IContentRouteIndex index, string path)
        where T : RouteResolution
    {
        var result = await index.ResolveAsync(path, default);
        _ = await Assert.That(result).IsTypeOf<T>();
        return (T)result;
    }

    private static async Task ExpectAddress(IContentRouteIndex index, string path, string address, bool draft)
    {
        var result = await index.GetAddressAsync(new ContentPath(path), default);
        _ = await Assert.That(result).IsNotNull();
        _ = await Assert.That(result!.Address).IsEqualTo(address);
        _ = await Assert.That(result.IsDraft).IsEqualTo(draft);
    }

    private static async Task ExpectNoRedirectAnywhere(IContentRouteIndex index)
    {
        foreach (var path in new[] { "/x", "/y", "/a", "/b", "/c", "/d", "/e" })
        {
            _ = await Assert.That(await index.ResolveAsync(path, default)).IsNotTypeOf<RouteRedirect>();
        }
    }

    private static RouteSeedFile F(string path, params (string Key, object? Value)[] frontMatter) =>
        new(path, Fm(frontMatter));

    private static Dictionary<string, object?> Fm(params (string Key, object? Value)[] values) =>
        values.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);
}
