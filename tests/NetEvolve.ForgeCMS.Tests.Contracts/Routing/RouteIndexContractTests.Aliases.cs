namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.ForgeCMS.Abstractions.Routing;
using TUnit.Assertions.Enums;

/// <summary>The <c>aliases</c> front matter key (WP-212): old addresses that redirect to the declaring page.</summary>
public abstract partial class RouteIndexContractTests
{
    private static async Task ExpectRedirect(IContentRouteIndex index, string path, string target, bool draft = false)
    {
        var redirect = await Expect<RouteRedirect>(index, path);
        _ = await Assert.That(redirect.Target).IsEqualTo(target);
        _ = await Assert.That(redirect.IsDraft).IsEqualTo(draft);
    }

    private static async Task ExpectNotFound(IContentRouteIndex index, string path) =>
        _ = await Assert.That(await index.ResolveAsync(path, default)).IsTypeOf<RouteNotFound>();

    [Test]
    public async Task Alias_RedirectsToTheDeclaringPage_BothForms()
    {
        var index = await Make(
            [Pages],
            [F("pages/about.md", ("aliases", new List<object?> { "/old", "/older/path" }))]
        );

        await ExpectRedirect(index, "/old", "/about");
        await ExpectRedirect(index, "/old/", "/about");
        await ExpectRedirect(index, "/older/path", "/about");
        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).Path.Value).IsEqualTo("pages/about.md");
    }

    [Test]
    public async Task Alias_ASingleString_CountsAsOneAlias()
    {
        var index = await Make([Pages], [F("pages/about.md", ("aliases", "/old"))]);

        await ExpectRedirect(index, "/old", "/about");
    }

    [Test]
    public async Task Alias_TrailingSlashWritten_IsTheSameAliasAsWithout()
    {
        var index = await Make([Pages], [F("pages/about.md", ("aliases", new List<object?> { "/old/", "/old" }))]);

        await ExpectRedirect(index, "/old", "/about");
        _ = await Assert.That((await index.GetAliasesAsync(default)).Select(a => a.Alias)).IsEquivalentTo(["/old"]);
    }

    [Test]
    public async Task Alias_OfAFolderPage_TargetsTheCanonicalFormWithSlash()
    {
        var index = await Make([Pages], [F("pages/docs/guide/index.md", ("aliases", new List<object?> { "/guide" }))]);

        await ExpectRedirect(index, "/guide", "/docs/guide/");
        await ExpectRedirect(index, "/guide/", "/docs/guide/");
    }

    [Test]
    public async Task Alias_OfAMovedPage_TargetsThePermalink_NeverAChain()
    {
        var index = await Make(
            [Pages],
            [F("pages/about.md", ("permalink", "/team"), ("aliases", new List<object?> { "/old" }))]
        );

        await ExpectRedirect(index, "/old", "/team");
        await ExpectRedirect(index, "/about", "/team");
    }

    [Test]
    public async Task Alias_AuthorsCannotChooseATarget_ValueIsAnAddressOnly()
    {
        var index = await Make(
            [Pages],
            [F("pages/about.md", ("aliases", new List<object?> { "https://evil.example/x", "//evil.example", "/ok" }))]
        );

        await ExpectRedirect(index, "/ok", "/about");
        await ExpectNotFound(index, "https://evil.example/x");
        await ExpectNotFound(index, "//evil.example");
        var aliases = await index.GetAliasesAsync(default);
        _ = await Assert.That(aliases.Select(a => a.Alias)).IsEquivalentTo(["/ok"]);
    }

    [Test]
    public async Task Alias_CollidingWithAPage_PageWins_AliasIsDropped()
    {
        var index = await Make(
            [Pages],
            [F("pages/about.md", ("aliases", new List<object?> { "/team", "/fine" })), F("pages/team.md")]
        );

        _ = await Assert.That((await Expect<PageRoute>(index, "/team")).Path.Value).IsEqualTo("pages/team.md");
        await ExpectRedirect(index, "/fine", "/about");
        _ = await Assert.That((await index.GetAliasesAsync(default)).Select(a => a.Alias)).IsEquivalentTo(["/fine"]);
    }

    [Test]
    public async Task Alias_CollidingWithOverviewPageLocalFileAndOtherForm_RealContentWins()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/docs/a.md"),
                F("pages/team/index.md"),
                F("pages/team/pic.png"),
                F("pages/about.md", ("aliases", new List<object?> { "/docs", "/team/pic.png", "/team", "/about" })),
            ]
        );

        _ = await Expect<SectionOverviewRoute>(index, "/docs/");
        _ = await Expect<PageAssetRoute>(index, "/team/pic.png");
        _ = await Expect<PageRoute>(index, "/team/");
        _ = await Expect<PageRoute>(index, "/about");
        _ = await Assert.That(await index.GetAliasesAsync(default)).IsEmpty();
    }

    [Test]
    public async Task Alias_CollidingWithTheDerivedAddressOfAMovedPage_TheRedirectWins()
    {
        var index = await Make(
            [Pages],
            [F("pages/old.md", ("permalink", "/new")), F("pages/other.md", ("aliases", new List<object?> { "/old" }))]
        );

        await ExpectRedirect(index, "/old", "/new");
        _ = await Assert.That(await index.GetAliasesAsync(default)).IsEmpty();
    }

    [Test]
    public async Task Alias_CollidingWithAPermalink_PermalinkWins()
    {
        var index = await Make(
            [Pages],
            [F("pages/a.md", ("permalink", "/taken")), F("pages/b.md", ("aliases", new List<object?> { "/taken" }))]
        );

        _ = await Assert.That((await Expect<PageRoute>(index, "/taken")).Path.Value).IsEqualTo("pages/a.md");
    }

    [Test]
    public async Task Alias_ClaimedByTwoPages_AddressIsNotFound_OtherAliasesStay()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/a.md", ("aliases", new List<object?> { "/shared", "/only-a" })),
                F("pages/b.md", ("aliases", new List<object?> { "/shared/" })),
            ]
        );

        await ExpectNotFound(index, "/shared");
        await ExpectNotFound(index, "/shared/");
        await ExpectRedirect(index, "/only-a", "/a");
        _ = await Assert.That((await index.GetAliasesAsync(default)).Select(a => a.Alias)).IsEquivalentTo(["/only-a"]);
    }

    [Test]
    public async Task Alias_OfADraft_BehavesLikeTheDraft_AndStillClaimsTheAddress()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/wip.md", ("draft", true), ("aliases", new List<object?> { "/old-wip" })),
                F("pages/live.md", ("aliases", new List<object?> { "/old-wip" })),
            ]
        );

        // The draft claims the alias too, so publishing it later cannot change the live page silently.
        await ExpectNotFound(index, "/old-wip");

        var alone = await Make(
            [Pages],
            [F("pages/wip.md", ("draft", true), ("aliases", new List<object?> { "/old-wip" }))]
        );
        await ExpectRedirect(alone, "/old-wip", "/wip", draft: true);
        var listed = await alone.GetAliasesAsync(default);
        _ = await Assert.That(listed.Single().IsDraft).IsTrue();
    }

    [Test]
    public async Task Alias_OfADraftByCascade_IsADraftAlias()
    {
        var index = await Make(
            [Pages],
            [
                new RouteSeedFile("pages/wip/_index.md", Fm(("cascade", Fm(("draft", true))))),
                F("pages/wip/a.md", ("aliases", new List<object?> { "/old-a" })),
            ]
        );

        await ExpectRedirect(index, "/old-a", "/wip/a", draft: true);
    }

    [Test]
    public async Task Alias_InheritedThroughCascade_DoesNotCount()
    {
        var index = await Make(
            [Pages],
            [new RouteSeedFile("pages/_index.md", Fm(("cascade", Fm(("aliases", "/everyone"))))), F("pages/a.md")]
        );

        await ExpectNotFound(index, "/everyone");
        _ = await Assert.That(await index.GetAliasesAsync(default)).IsEmpty();
    }

    [Test]
    public async Task Alias_OfAPageThatIsNotServed_IsNotServed()
    {
        var index = await Make(
            [Posts],
            [F("posts/2026-01-01-same.md", ("aliases", new List<object?> { "/gone" })), F("posts/2026-02-02-same.md")]
        );

        await ExpectNotFound(index, "/gone");
    }

    [Test]
    [Arguments("old")]
    [Arguments("")]
    [Arguments("//old")]
    [Arguments("/old//")]
    [Arguments("/a/../b")]
    [Arguments("/a/./b")]
    [Arguments("/a b")]
    [Arguments("/a?b=1")]
    [Arguments("/a#frag")]
    [Arguments("/a\\b")]
    [Arguments("/a\tb")]
    [Arguments("/a%2Fb")]
    [Arguments("/a\u200Bb")]
    [Arguments("/media/x")]
    [Arguments("/_forgecms/x")]
    public async Task Alias_InvalidForm_IsIgnored_PageStaysReachable(string alias)
    {
        var index = await Make([Pages], [F("pages/about.md", ("aliases", new List<object?> { alias, "/good" }))]);

        await ExpectRedirect(index, "/good", "/about");
        _ = await Expect<PageRoute>(index, "/about");
        _ = await Assert.That((await index.GetAliasesAsync(default)).Select(a => a.Alias)).IsEquivalentTo(["/good"]);
        await ExpectNotFound(index, alias);
    }

    [Test]
    public async Task Alias_TooLong_IsIgnored()
    {
        var index = await Make(
            [Pages],
            [F("pages/about.md", ("aliases", new List<object?> { "/" + new string('a', 2048) }))]
        );

        _ = await Assert.That(await index.GetAliasesAsync(default)).IsEmpty();
        _ = await Expect<PageRoute>(index, "/about");
    }

    [Test]
    public async Task Alias_BelowAHostReservedPrefix_IsIgnored()
    {
        var index = await Make(
            [Pages],
            [F("pages/about.md", ("aliases", new List<object?> { "/api/old", "/files/private/x", "/fine" }))],
            HostApi
        );

        await ExpectRedirect(index, "/fine", "/about");
        await ExpectNotFound(index, "/api/old");
        _ = await Assert.That((await index.GetAliasesAsync(default)).Select(a => a.Alias)).IsEquivalentTo(["/fine"]);
    }

    [Test]
    [Arguments(42)]
    [Arguments(true)]
    public async Task Alias_ValueOfTheWrongType_IsIgnored(object value)
    {
        var index = await Make([Pages], [F("pages/about.md", ("aliases", value))]);

        _ = await Assert.That(await index.GetAliasesAsync(default)).IsEmpty();
        _ = await Expect<PageRoute>(index, "/about");
    }

    [Test]
    public async Task Alias_MappingOrListOfNonStrings_IsIgnored()
    {
        var mapping = await Make([Pages], [F("pages/a.md", ("aliases", Fm(("x", "/y"))))]);
        var mixed = await Make([Pages], [F("pages/b.md", ("aliases", new List<object?> { 1, null, "/ok-b" }))]);

        _ = await Assert.That(await mapping.GetAliasesAsync(default)).IsEmpty();
        _ = await Assert.That((await mixed.GetAliasesAsync(default)).Select(a => a.Alias)).IsEquivalentTo(["/ok-b"]);
    }

    [Test]
    public async Task Alias_MoreThan32PerPage_RestIsIgnored()
    {
        var aliases = Enumerable.Range(1, 40).Select(n => (object?)$"/old-{n}").ToList();
        var index = await Make([Pages], [F("pages/about.md", ("aliases", aliases))]);

        await ExpectRedirect(index, "/old-32", "/about");
        await ExpectNotFound(index, "/old-33");
        _ = await Assert.That((await index.GetAliasesAsync(default)).Count).IsEqualTo(32);
    }

    [Test]
    public async Task Alias_ExactlyThePerPageLimit_IsKept()
    {
        var aliases = Enumerable.Range(1, 32).Select(n => (object?)$"/old-{n}").ToList();
        var index = await Make([Pages], [F("pages/about.md", ("aliases", aliases))]);

        _ = await Assert.That((await index.GetAliasesAsync(default)).Count).IsEqualTo(32);
    }

    [Test]
    public async Task Alias_MoreThan10000InTotal_RestIsIgnored()
    {
        // 313 pages with 32 aliases each: 10,016 aliases; files are used in ordinal order of their path.
        var files = Enumerable
            .Range(0, 313)
            .Select(p =>
                F(
                    $"pages/p{p:D3}.md",
                    ("aliases", Enumerable.Range(0, 32).Select(n => (object?)$"/o{p:D3}-{n}").ToList())
                )
            )
            .ToList();
        var index = await Make([Pages], files);

        var aliases = await index.GetAliasesAsync(default);
        _ = await Assert.That(aliases.Count).IsEqualTo(10_000);
        await ExpectRedirect(index, "/o312-15", "/p312");
        await ExpectNotFound(index, "/o312-16");
        await ExpectNotFound(index, "/o312-31");
    }

    [Test]
    public async Task Alias_Listing_IsOrderedAndNamesTargetAndDraftFlag()
    {
        var index = await Make(
            [Pages],
            [
                F("pages/b.md", ("aliases", new List<object?> { "/z-old", "/a-old" })),
                F("pages/docs/index.md", ("aliases", new List<object?> { "/m-old" }), ("draft", true)),
            ]
        );

        var aliases = await index.GetAliasesAsync(default);

        _ = await Assert
            .That(aliases.Select(a => (a.Alias, a.Target, a.IsDraft)).ToList())
            .IsEquivalentTo(
                [("/a-old", "/b", false), ("/m-old", "/docs/", true), ("/z-old", "/b", false)],
                CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task Alias_Resolution_IsCaseSensitive_AndNeverTouchesOtherPaths()
    {
        var index = await Make([Pages], [F("pages/about.md", ("aliases", new List<object?> { "/Old" }))]);

        await ExpectRedirect(index, "/Old", "/about");
        await ExpectNotFound(index, "/old");
        await ExpectNotFound(index, "/Old//");
    }

    [Test]
    public async Task Alias_WithoutAliases_ListsNothing()
    {
        var index = await Make([Pages], [F("pages/about.md")]);

        _ = await Assert.That(await index.GetAliasesAsync(default)).IsEmpty();
    }
}
