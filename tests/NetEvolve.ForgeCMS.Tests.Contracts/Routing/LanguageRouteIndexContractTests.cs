namespace NetEvolve.ForgeCMS.Tests.Contracts.Routing;

using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The language rules every <see cref="IContentRouteIndex"/> must follow when the site has a language list (WP-211a):
/// both storage forms give the same addresses, the default language has no prefix, everything is exact per language.
/// The default language of the fixtures is <c>en</c>; <c>de</c> and <c>pt-BR</c> are the other languages.
/// </summary>
public abstract class LanguageRouteIndexContractTests
{
    private static readonly RouteSeedSource Pages = new("pages", "pages", "/{path}");
    private static readonly RouteSeedSource Posts = new("posts", "posts", "/posts/{slug}");

    private static readonly SiteLanguage[] All = [new("en"), new("de", "Deutsch"), new("pt-BR")];

    /// <summary>Creates an index over the given collections and files for a site with the given languages.</summary>
    /// <param name="collections">The collections.</param>
    /// <param name="files">The files below the content root.</param>
    /// <param name="languages">The content languages; the first is the default language.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The index under test.</returns>
    protected abstract ValueTask<IContentRouteIndex> CreateAsync(
        IReadOnlyList<RouteSeedSource> collections,
        IReadOnlyList<RouteSeedFile> files,
        IReadOnlyList<SiteLanguage> languages,
        CancellationToken ct
    );

    /// <summary>Gets the warnings (code and file) the index reported while it was built, or <see langword="null"/> when it cannot tell.</summary>
    /// <param name="index">The index under test.</param>
    /// <returns>The warnings, or <see langword="null"/>.</returns>
    protected abstract IReadOnlyList<(string Code, string File)>? WarningsOf(IContentRouteIndex index);

    private async Task<IContentRouteIndex> Make(
        RouteSeedFile[] files,
        RouteSeedSource[]? collections = null,
        SiteLanguage[]? languages = null
    ) => await CreateAsync(collections ?? [Pages], files, languages ?? All, default);

    private static RouteSeedFile F(string path, params (string Key, object? Value)[] frontMatter) =>
        new(path, frontMatter.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal));

    private static Dictionary<string, object?> Fm(params (string Key, object? Value)[] values) =>
        values.ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);

    private static async Task<T> Expect<T>(IContentRouteIndex index, string path)
        where T : RouteResolution
    {
        var resolved = await index.ResolveAsync(path, default);
        return resolved is T typed ? typed : throw new InvalidOperationException($"{path}: {resolved.GetType().Name}");
    }

    private static async Task ExpectNotFound(IContentRouteIndex index, string path) =>
        _ = await Assert.That(await index.ResolveAsync(path, default)).IsTypeOf<RouteNotFound>();

    private static async Task ExpectRedirect(IContentRouteIndex index, string path, string target) =>
        _ = await Assert.That((await Expect<RouteRedirect>(index, path)).Target).IsEqualTo(target);

    private static async Task<string> Describe(IContentRouteIndex index, string path) =>
        await index.ResolveAsync(path, default) switch
        {
            PageRoute p => $"page {p.Language} {p.Metadata.GetValueOrDefault("title")} draft={p.IsDraft}",
            SectionOverviewRoute o => $"overview {o.Language} {o.Collection} {o.Folder.Value} {o.Title}",
            PageAssetRoute a => $"asset {a.Language} draft={a.IsDraft}",
            RouteRedirect r => $"redirect {r.Target}",
            var other => other.GetType().Name,
        };

    [Test]
    public async Task BothLayouts_GiveTheSameRouteTable()
    {
        (string, object?)[] T(string title) => [("title", title)];
        var suffix = await Make([
            F("pages/index.md", T("Home")),
            F("pages/index.de.md", T("Start")),
            F("pages/about.md", T("About")),
            F("pages/about.de.md", T("Ueber")),
            F("pages/docs/guide/index.md", T("Guide")),
            F("pages/docs/guide/index.de.md", T("Anleitung")),
            F("pages/docs/guide/pic.png"),
            F("pages/docs/_index.md", T("Docs")),
            F("pages/docs/_index.de.md", T("Dokumente")),
        ]);
        var folder = await Make([
            F("pages/index.md", T("Home")),
            F("de/pages/index.md", T("Start")),
            F("pages/about.md", T("About")),
            F("de/pages/about.md", T("Ueber")),
            F("pages/docs/guide/index.md", T("Guide")),
            F("de/pages/docs/guide/index.md", T("Anleitung")),
            F("pages/docs/guide/pic.png"),
            F("de/pages/docs/guide/pic.png"),
            F("pages/docs/_index.md", T("Docs")),
            F("de/pages/docs/_index.md", T("Dokumente")),
        ]);

        foreach (
            var path in new[]
            {
                "/",
                "/de/",
                "/de",
                "/about",
                "/de/about",
                "/docs/",
                "/de/docs/",
                "/docs/guide/",
                "/de/docs/guide/",
                "/docs/guide/pic.png",
                "/de/docs/guide/pic.png",
                "/pt-br/about",
            }
        )
        {
            _ = await Assert.That(await Describe(folder, path)).IsEqualTo(await Describe(suffix, path));
        }

        _ = await Assert.That(await Describe(suffix, "/de/about")).IsEqualTo("page de Ueber draft=False");
        _ = await Assert.That(await Describe(suffix, "/about")).IsEqualTo("page en About draft=False");
    }

    [Test]
    public async Task DefaultLanguageHasNoPrefix_OtherLanguagesHaveTheLowerCaseTag()
    {
        var index = await Make([F("pages/about.md"), F("pages/about.de.md"), F("pages/about.pt-br.md")]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).Language).IsEqualTo("en");
        _ = await Assert.That((await Expect<PageRoute>(index, "/de/about")).Language).IsEqualTo("de");
        var portuguese = await Expect<PageRoute>(index, "/pt-br/about");
        _ = await Assert.That(portuguese.Language).IsEqualTo("pt-BR");
        _ = await Assert.That(portuguese.Path.Value).IsEqualTo("pages/about.pt-br.md");
        await ExpectNotFound(index, "/pt-BR/about");
        await ExpectNotFound(index, "/en/about");
    }

    [Test]
    public async Task Markers_AreComparedIgnoringCase()
    {
        var index = await Make([F("pages/about.PT-br.md"), F("PT-BR/pages/team.md"), F("pages/other.DE.md")]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/pt-br/about")).Language).IsEqualTo("pt-BR");
        _ = await Assert.That((await Expect<PageRoute>(index, "/pt-br/team")).Language).IsEqualTo("pt-BR");
        _ = await Assert.That((await Expect<PageRoute>(index, "/de/other")).Language).IsEqualTo("de");
    }

    [Test]
    public async Task TwoFilesDifferingOnlyInCase_AreADuplicateRoute()
    {
        var index = await Make([F("pages/about.de.md"), F("pages/about.DE.md"), F("pages/x.md")]);

        await ExpectNotFound(index, "/de/about");
        _ = await Assert.That(await index.GetAddressAsync(new ContentPath("pages/about.de.md"), default)).IsNull();
        _ = await Assert.That((await Expect<PageRoute>(index, "/x")).Language).IsEqualTo("en");
        await ExpectWarning(index, ContentDiagnosticCodes.DuplicateRoute, "pages/about.de.md");
    }

    [Test]
    public async Task MissingTranslation_IsNotFoundAtThePrefixedAddress_TheIndexNeverFallsBack()
    {
        var index = await Make([F("pages/about.md")]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).Language).IsEqualTo("en");
        await ExpectNotFound(index, "/de/about");
    }

    [Test]
    public async Task LanguageRoot_RedirectsWithoutSlash_AndIsNotFoundWithoutContent()
    {
        var index = await Make([F("pages/index.de.md"), F("pages/about.md")]);

        await ExpectRedirect(index, "/de", "/de/");
        _ = await Assert.That((await Expect<PageRoute>(index, "/de/")).Language).IsEqualTo("de");
        await ExpectNotFound(index, "/pt-br");
        await ExpectNotFound(index, "/pt-br/");
        await ExpectNotFound(index, "/de//");
    }

    [Test]
    public async Task UnknownSuffix_StaysPartOfTheName_AndIsReported()
    {
        var index = await Make([F("pages/jquery.min.md")]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/jquery.min")).Language).IsEqualTo("en");
        await ExpectWarning(index, ContentDiagnosticCodes.UnknownLanguage, "pages/jquery.min.md");
    }

    [Test]
    public async Task UnknownLanguageFolder_IsNotServedAsTranslation_AndIsReported()
    {
        var index = await Make([F("fr/pages/about.md"), F("pages/about.md")]);

        await ExpectNotFound(index, "/fr/about");
        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).Path.Value).IsEqualTo("pages/about.md");
        await ExpectWarning(index, ContentDiagnosticCodes.UnknownLanguage, "fr/pages/about.md");
    }

    [Test]
    public async Task SuffixAndFolderOfTheSameLanguage_IsFine()
    {
        var index = await Make([F("de/pages/about.de.md")]);

        _ = await Assert
            .That((await Expect<PageRoute>(index, "/de/about")).Path.Value)
            .IsEqualTo("de/pages/about.de.md");
    }

    [Test]
    public async Task SuffixAndFolderOfDifferentLanguages_IgnoreTheFile_AndReport()
    {
        var index = await Make([F("de/pages/about.pt-br.md"), F("pages/other.md")]);

        await ExpectNotFound(index, "/de/about");
        await ExpectNotFound(index, "/pt-br/about");
        await ExpectNotFound(index, "/about");
        _ = await Assert
            .That(await index.GetAddressAsync(new ContentPath("de/pages/about.pt-br.md"), default))
            .IsNull();
        await ExpectWarning(index, ContentDiagnosticCodes.ConflictingLanguage, "de/pages/about.pt-br.md");
    }

    [Test]
    public async Task FilesOfDifferentLanguages_NeverCollide_EvenWithTheSamePermalink()
    {
        var index = await Make([F("pages/a.md", ("permalink", "/start")), F("pages/b.de.md", ("permalink", "/start"))]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/start")).Path.Value).IsEqualTo("pages/a.md");
        _ = await Assert.That((await Expect<PageRoute>(index, "/de/start")).Path.Value).IsEqualTo("pages/b.de.md");
    }

    [Test]
    public async Task Permalink_IsLanguageRelative_TheIndexAddsThePrefix()
    {
        var index = await Make([F("pages/about.md"), F("pages/about.de.md", ("permalink", "/ueber"))]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/de/ueber")).Language).IsEqualTo("de");
        await ExpectRedirect(index, "/de/about", "/de/ueber");
        var address = await index.GetAddressAsync(new ContentPath("pages/about.de.md"), default);
        _ = await Assert.That(address!.Address).IsEqualTo("/de/ueber");
        _ = await Assert
            .That(await index.GetProspectiveAddressAsync(new ContentPath("pages/about.de.md"), "/neu", default))
            .IsEqualTo("/de/neu");
        _ = await Assert
            .That((await index.ValidatePermalinkAsync(new ContentPath("pages/about.de.md"), "/ueber", default)).IsValid)
            .IsTrue();
    }

    [Test]
    public async Task Alias_IsLanguageRelative_AndListedWithThePrefix()
    {
        var index = await Make([F("pages/about.md", ("aliases", "/old")), F("pages/about.de.md", ("aliases", "/alt"))]);

        await ExpectRedirect(index, "/old", "/about");
        await ExpectRedirect(index, "/de/alt", "/de/about");
        await ExpectNotFound(index, "/alt");
        var aliases = await index.GetAliasesAsync(default);
        _ = await Assert
            .That(aliases.Select(a => (a.Alias, a.Target)).ToArray())
            .IsEquivalentTo([("/de/alt", "/de/about"), ("/old", "/about")]);
    }

    [Test]
    public async Task DefaultLanguageAddressBelowAnotherPrefix_IsNotServed_AndReported()
    {
        var index = await Make([
            F("pages/de.md"),
            F("pages/pt-br/x.md"),
            F("pages/a.md", ("permalink", "/de/x"), ("aliases", "/de/alt")),
            F("pages/a.de.md"),
            F("pages/index.de.md"),
        ]);

        await ExpectNotFound(index, "/de/x");
        await ExpectNotFound(index, "/de/alt");
        await ExpectNotFound(index, "/pt-br/x");
        _ = await Assert.That((await Expect<PageRoute>(index, "/de/")).Path.Value).IsEqualTo("pages/index.de.md");
        _ = await Assert.That(await index.GetAddressAsync(new ContentPath("pages/de.md"), default)).IsNull();
        _ = await Assert.That((await Expect<PageRoute>(index, "/a")).Path.Value).IsEqualTo("pages/a.md");
        _ = await Assert
            .That(
                (await index.GetAliasesAsync(default)).Any(a =>
                    a.Alias.EndsWith("alt", StringComparison.Ordinal) && a.Target == "/a"
                )
            )
            .IsFalse();
        await ExpectWarning(index, ContentDiagnosticCodes.LanguagePrefixCollision, "pages/de.md");
        await ExpectWarning(index, ContentDiagnosticCodes.LanguagePrefixCollision, "pages/a.md");
    }

    [Test]
    public async Task ValidatePermalink_ReportsAPrefixOfAnotherLanguageForTheDefaultLanguageOnly()
    {
        var index = await Make([F("pages/a.md"), F("pages/a.de.md")]);

        var defaultResult = await index.ValidatePermalinkAsync(new ContentPath("pages/a.md"), "/de/x", default);
        var german = await index.ValidatePermalinkAsync(new ContentPath("pages/a.de.md"), "/de/x", default);

        _ = await Assert.That(defaultResult.IsValid).IsFalse();
        _ = await Assert.That(defaultResult.Code).IsEqualTo(ContentDiagnosticCodes.LanguagePrefixCollision);
        _ = await Assert.That(defaultResult.Arguments.Values["prefix"]).IsEqualTo("de");
        _ = await Assert.That(german.IsValid).IsTrue();
    }

    [Test]
    public async Task SectionFile_AppliesToItsOwnLanguageOnly()
    {
        var index = await Make([
            F("pages/docs/_index.md", ("cascade", Fm(("theme", "far")))),
            F("pages/docs/a.md"),
            F("pages/docs/a.de.md"),
        ]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/docs/a")).Metadata["theme"]).IsEqualTo("far");
        _ = await Assert.That((await Expect<PageRoute>(index, "/de/docs/a")).Metadata.ContainsKey("theme")).IsFalse();
    }

    [Test]
    public async Task SectionCascadeOfALanguage_DoesNotReachTheDefaultLanguage()
    {
        var index = await Make([
            F("pages/wip/_index.de.md", ("cascade", Fm(("draft", true)))),
            F("pages/wip/a.md"),
            F("pages/wip/a.de.md"),
        ]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/wip/a")).IsDraft).IsFalse();
        _ = await Assert.That((await Expect<PageRoute>(index, "/de/wip/a")).IsDraft).IsTrue();
    }

    [Test]
    public async Task Overviews_ArePerLanguage()
    {
        var index = await Make(
            [
                F("posts/a.md", ("title", "A")),
                F("posts/b.de.md", ("title", "B")),
                F("de/posts/c.md", ("title", "C")),
                F("posts/d.md", ("title", "D")),
            ],
            [Posts]
        );

        _ = await Assert.That(await index.GetOverviewAddressAsync("posts", default)).IsEqualTo("/posts/");
        _ = await Assert
            .That(await index.GetLocalizedOverviewAddressAsync("posts", "en", default))
            .IsEqualTo("/posts/");
        _ = await Assert
            .That(await index.GetLocalizedOverviewAddressAsync("posts", "de", default))
            .IsEqualTo("/de/posts/");
        _ = await Assert
            .That(await index.GetLocalizedOverviewAddressAsync("posts", "pt-BR", default))
            .IsEqualTo("/pt-br/posts/");
        _ = await Assert.That(await index.GetLocalizedOverviewAddressAsync("posts", "fr", default)).IsNull();
        _ = await Assert.That(await index.GetLocalizedOverviewAddressAsync("none", "de", default)).IsNull();

        var english = await index.GetListedItemsAsync("posts", null, null, 1, 10, default);
        var german = await index.GetLocalizedListedItemsAsync("posts", "de", null, null, 1, 10, default);
        var unknown = await index.GetLocalizedListedItemsAsync("posts", "fr", null, null, 1, 10, default);
        _ = await Assert
            .That(english.Paths.Select(p => p.Value).ToArray())
            .IsEquivalentTo(["posts/a.md", "posts/d.md"]);
        _ = await Assert
            .That(german.Paths.Select(p => p.Value).ToArray())
            .IsEquivalentTo(["posts/b.de.md", "de/posts/c.md"]);
        _ = await Assert.That(german.TotalCount).IsEqualTo(2);
        _ = await Assert.That(unknown.TotalCount).IsEqualTo(0);
        var overview = await Expect<SectionOverviewRoute>(index, "/de/posts/");
        _ = await Assert.That(overview.Language).IsEqualTo("de");
        _ = await Assert.That((await Expect<SectionOverviewRoute>(index, "/posts/")).Language).IsEqualTo("en");
    }

    [Test]
    public async Task Overview_ValidatesItsArguments()
    {
        var index = await Make([F("posts/a.md")], [Posts]);

        _ = await Assert
            .That(async () => await index.GetLocalizedListedItemsAsync("posts", "de", null, null, 0, 10, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedListedItemsAsync("posts", "fr", null, null, 1, 101, default))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(async () => await index.GetLocalizedListedItemsAsync("posts", null!, null, null, 1, 10, default))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task LanguageVersions_ListThePageAndItsTranslations_DraftsFlagged()
    {
        var index = await Make([
            F("pages/about.md"),
            F("pages/about.de.md", ("permalink", "/ueber")),
            F("de/pages/other.md"),
            F("pages/about.pt-br.md", ("draft", true)),
            F("pages/alone.md"),
        ]);

        foreach (var address in new[] { "/about", "/de/ueber", "/pt-br/about" })
        {
            var versions = await index.GetLanguageVersionsAsync(address, default);
            _ = await Assert
                .That(versions.Select(v => (v.Language, v.Address, v.IsDraft)).ToArray())
                .IsEquivalentTo([("en", "/about", false), ("de", "/de/ueber", false), ("pt-BR", "/pt-br/about", true)]);
        }

        var alone = await index.GetLanguageVersionsAsync("/alone", default);
        _ = await Assert.That(alone.Select(v => v.Language).ToArray()).IsEquivalentTo(["en"]);
        _ = await Assert.That((await index.GetLanguageVersionsAsync("/de/about", default)).Count).IsEqualTo(0);
        _ = await Assert.That((await index.GetLanguageVersionsAsync("/nowhere", default)).Count).IsEqualTo(0);
        _ = await Assert.That((await index.GetLanguageVersionsAsync("/", default)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Authors_ArePerLanguage_AndFallBackToTheDefaultLanguageProfile()
    {
        var index = await Make([
            F("authors/jane-doe.md", ("name", "Jane")),
            F("authors/jane-doe.de.md", ("name", "Jana")),
            F("authors/joe.md", ("name", "Joe")),
            F("authors/draft-one.md", ("name", "Draft")),
            F("authors/draft-one.de.md", ("name", "Entwurf"), ("draft", true)),
            F("pages/a.md", ("authors", new List<object?> { "jane-doe", "joe" })),
            F("pages/b.de.md", ("authors", new List<object?> { "jane-doe", "joe" })),
        ]);

        var english = await Expect<AuthorRoute>(index, "/authors/jane-doe/");
        var german = await Expect<AuthorRoute>(index, "/de/authors/jane-doe/");
        _ = await Assert.That(english.Language).IsEqualTo("en");
        _ = await Assert.That(english.Name).IsEqualTo("Jane");
        _ = await Assert.That(german.Language).IsEqualTo("de");
        _ = await Assert.That(german.Name).IsEqualTo("Jana");
        _ = await Assert.That((await Expect<AuthorRoute>(index, "/de/authors/joe/")).Name).IsEqualTo("Joe");
        await ExpectNotFound(index, "/de/authors/draft-one/");
        _ = await Assert.That((await Expect<AuthorOverviewRoute>(index, "/de/authors/")).Language).IsEqualTo("de");
        await ExpectNotFound(index, "/pt-br/authors/joe/");
        await ExpectNotFound(index, "/fr/authors/joe/");

        var germanListing = await index.GetLocalizedAuthorItemsAsync("de", "jane-doe", 1, 10, default);
        _ = await Assert
            .That(germanListing!.Items.Paths.Select(p => p.Value).ToArray())
            .IsEquivalentTo(["pages/b.de.md"]);
        _ = await Assert.That(germanListing.Author.Name).IsEqualTo("Jana");
        var defaultListing = await index.GetAuthorItemsAsync("jane-doe", 1, 10, default);
        _ = await Assert
            .That(defaultListing!.Items.Paths.Select(p => p.Value).ToArray())
            .IsEquivalentTo(["pages/a.md"]);
        _ = await Assert.That(await index.GetLocalizedAuthorItemsAsync("pt-BR", "joe", 1, 10, default)).IsNull();
        _ = await Assert.That(await index.GetLocalizedAuthorItemsAsync("fr", "joe", 1, 10, default)).IsNull();
        _ = await Assert.That(await index.GetLocalizedAuthorItemsAsync("de", "nobody", 1, 10, default)).IsNull();
        _ = await Assert
            .That((await index.GetLocalizedAuthorsAsync("de", default)).Select(a => a.Name).ToArray())
            .IsEquivalentTo(["Jana", "Joe"]);
        _ = await Assert.That((await index.GetLocalizedAuthorsAsync("fr", default)).Count).IsEqualTo(0);
        _ = await Assert.That((await index.GetAuthorsAsync(default)).Count).IsEqualTo(3);
    }

    [Test]
    public async Task Authors_AProfileOfAnotherLanguageOnly_IsNotUsedForTheDefaultLanguage()
    {
        var index = await Make([F("authors/only-de.de.md", ("name", "Nur"))]);

        await ExpectNotFound(index, "/authors/only-de/");
        _ = await Assert.That((await Expect<AuthorRoute>(index, "/de/authors/only-de/")).Name).IsEqualTo("Nur");
        await ExpectNotFound(index, "/pt-br/authors/only-de/");
    }

    [Test]
    public async Task Authors_AnAuthorWithoutPostsAndWithoutOwnProfileInALanguage_IsUnknownThere()
    {
        var index = await Make([
            F("authors/jane-doe.md", ("name", "Jane")),
            F("authors/joe.md", ("name", "Joe")),
            F("pages/a.de.md", ("authors", new List<object?> { "joe" })),
        ]);

        await ExpectNotFound(index, "/de/authors/jane-doe/");
        _ = await Assert.That((await Expect<AuthorRoute>(index, "/de/authors/joe/")).Name).IsEqualTo("Joe");
        _ = await Assert.That(await index.GetLocalizedAuthorItemsAsync("de", "jane-doe", 1, 10, default)).IsNull();
        _ = await Assert
            .That((await index.GetLocalizedAuthorsAsync("de", default)).Select(a => a.Id).ToArray())
            .IsEquivalentTo(["joe"]);
        _ = await Assert.That((await Expect<AuthorRoute>(index, "/authors/jane-doe/")).Language).IsEqualTo("en");
        _ = await Assert.That((await index.GetAuthorsAsync(default)).Count).IsEqualTo(2);
    }

    [Test]
    public async Task Authors_ALanguageWithoutAnySuchAuthor_HasNoOverview()
    {
        var index = await Make([F("authors/jane-doe.md", ("name", "Jane")), F("pages/a.de.md")]);

        await ExpectNotFound(index, "/de/authors/");
        await ExpectNotFound(index, "/pt-br/authors/");
        await ExpectNotFound(index, "/de/authors/jane-doe/");
        _ = await Assert.That((await index.GetLocalizedAuthorsAsync("de", default)).Count).IsEqualTo(0);
        _ = await Assert.That((await Expect<AuthorOverviewRoute>(index, "/authors/")).Language).IsEqualTo("en");
    }

    [Test]
    public async Task Authors_PostsWithoutOwnProfile_ServeTheDefaultLanguageProfile()
    {
        var index = await Make([
            F("authors/joe.md", ("name", "Joe")),
            F("pages/a.de.md", ("authors", new List<object?> { "joe" })),
        ]);

        _ = await Assert.That((await Expect<AuthorRoute>(index, "/de/authors/joe/")).Name).IsEqualTo("Joe");
        var listing = await index.GetLocalizedAuthorItemsAsync("de", "joe", 1, 10, default);
        _ = await Assert.That(listing!.Items.TotalCount).IsEqualTo(1);
        _ = await Assert.That(listing.Author.Name).IsEqualTo("Joe");
    }

    [Test]
    public async Task Authors_AnOwnProfileWithoutPosts_IsServedWithAnEmptyList()
    {
        var index = await Make([F("authors/joe.md", ("name", "Joe")), F("authors/joe.de.md", ("name", "Jo"))]);

        _ = await Assert.That((await Expect<AuthorRoute>(index, "/de/authors/joe/")).Name).IsEqualTo("Jo");
        _ = await Assert.That((await Expect<AuthorOverviewRoute>(index, "/de/authors/")).Language).IsEqualTo("de");
        var listing = await index.GetLocalizedAuthorItemsAsync("de", "joe", 1, 10, default);
        _ = await Assert.That(listing!.Items.TotalCount).IsEqualTo(0);
        await ExpectNotFound(index, "/pt-br/authors/joe/");
    }

    [Test]
    public async Task Authors_DraftsNeverMakeAnAuthorPageExist()
    {
        var index = await Make([
            F("authors/joe.md", ("name", "Joe")),
            F("authors/jane-doe.md", ("name", "Jane")),
            F("authors/jane-doe.de.md", ("name", "Jana"), ("draft", true)),
            F("pages/a.de.md", ("authors", new List<object?> { "joe" }), ("draft", true)),
        ]);

        await ExpectNotFound(index, "/de/authors/joe/");
        await ExpectNotFound(index, "/de/authors/jane-doe/");
        await ExpectNotFound(index, "/de/authors/");
        _ = await Assert.That((await index.GetLocalizedAuthorsAsync("de", default)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task Authors_AScheduledPostCountsOnlyOnceItIsVisible()
    {
        var index = await Make([
            F("authors/joe.md", ("name", "Joe")),
            F("pages/a.de.md", ("authors", new List<object?> { "joe" }), ("publishAt", "2027-03-01T09:00:00Z")),
        ]);
        var due = new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

        _ = await index.ReEvaluateAsync(due.AddSeconds(-1), default);
        await ExpectNotFound(index, "/de/authors/joe/");

        _ = await index.ReEvaluateAsync(due, default);
        _ = await Assert.That((await Expect<AuthorRoute>(index, "/de/authors/joe/")).Language).IsEqualTo("de");

        _ = await index.ReEvaluateAsync(due.AddHours(-1), default);
        await ExpectNotFound(index, "/de/authors/joe/");
    }

    [Test]
    public async Task Authors_TheDefaultLanguageKeepsItsRules()
    {
        var index = await Make([F("authors/joe.md", ("name", "Joe")), F("pages/a.de.md")]);

        _ = await Assert.That((await Expect<AuthorRoute>(index, "/authors/joe/")).Language).IsEqualTo("en");
        _ = await Assert.That((await index.GetLocalizedAuthorsAsync("en", default)).Count).IsEqualTo(1);
    }

    [Test]
    public async Task Terms_ArePerLanguage()
    {
        var index = await Make([
            F("pages/a.md", ("tags", new List<object?> { "net" })),
            F("pages/b.de.md", ("tags", new List<object?> { "web" })),
            F("pages/c.de.md", ("tags", new List<object?> { "net" })),
        ]);

        var german = await Expect<TermRoute>(index, "/de/tags/web/");
        _ = await Assert.That(german.Language).IsEqualTo("de");
        _ = await Assert.That((await Expect<TermRoute>(index, "/tags/net/")).Language).IsEqualTo("en");
        _ = await Assert.That((await Expect<TermOverviewRoute>(index, "/de/tags/")).Language).IsEqualTo("de");
        await ExpectNotFound(index, "/tags/web/");
        await ExpectNotFound(index, "/pt-br/tags/net/");

        var listing = await index.GetLocalizedTermItemsAsync(TermKind.Tag, "de", "net", 1, 10, default);
        _ = await Assert.That(listing!.Items.Paths.Select(p => p.Value).ToArray()).IsEquivalentTo(["pages/c.de.md"]);
        _ = await Assert
            .That(await index.GetLocalizedTermItemsAsync(TermKind.Tag, "de", "none", 1, 10, default))
            .IsNull();
        _ = await Assert
            .That(await index.GetLocalizedTermItemsAsync(TermKind.Tag, "fr", "net", 1, 10, default))
            .IsNull();
        _ = await Assert
            .That((await index.GetLocalizedTermsAsync(TermKind.Tag, "de", default)).Select(t => t.Slug).ToArray())
            .IsEquivalentTo(["net", "web"]);
        _ = await Assert
            .That((await index.GetTermsAsync(TermKind.Tag, default)).Select(t => t.Slug).ToArray())
            .IsEquivalentTo(["net"]);
        _ = await Assert.That((await index.GetTermItemsAsync(TermKind.Tag, "web", 1, 10, default))).IsNull();
        _ = await Assert.That((await index.GetLocalizedTermsAsync(TermKind.Tag, "fr", default)).Count).IsEqualTo(0);
    }

    [Test]
    public async Task PageLocalFiles_FollowThePagesOfEveryLanguageInTheSharedFolder()
    {
        var index = await Make([
            F("pages/docs/guide/index.md", ("title", "Guide")),
            F("pages/docs/guide/index.de.md", ("title", "Anleitung")),
            F("pages/docs/guide/pic.png"),
        ]);

        var english = await Expect<PageAssetRoute>(index, "/docs/guide/pic.png");
        var german = await Expect<PageAssetRoute>(index, "/de/docs/guide/pic.png");
        _ = await Assert.That(english.Language).IsEqualTo("en");
        _ = await Assert.That(german.Language).IsEqualTo("de");
        _ = await Assert.That(german.Path.Value).IsEqualTo("pages/docs/guide/pic.png");
        await ExpectNotFound(index, "/pt-br/docs/guide/pic.png");
    }

    [Test]
    public async Task PageLocalFiles_InALanguageFolder_BelongToThatLanguageOnly()
    {
        var index = await Make([
            F("pages/docs/guide/index.md"),
            F("de/pages/docs/guide/index.md"),
            F("de/pages/docs/guide/only-de.png"),
        ]);

        _ = await Assert
            .That((await Expect<PageAssetRoute>(index, "/de/docs/guide/only-de.png")).Path.Value)
            .IsEqualTo("de/pages/docs/guide/only-de.png");
        await ExpectNotFound(index, "/docs/guide/only-de.png");
    }

    [Test]
    public async Task ListOfOneLanguage_IsSingleLanguage_NothingAboutLanguagesIsLookedAt()
    {
        var index = await Make([F("pages/about.md"), F("pages/about.de.md")], null, [new("en")]);

        var page = await Expect<PageRoute>(index, "/about");
        _ = await Assert.That(page.Language).IsNull();
        _ = await Assert.That((await Expect<PageRoute>(index, "/about.de")).Path.Value).IsEqualTo("pages/about.de.md");
        await ExpectNotFound(index, "/de/about");
        _ = await Assert.That(WarningsOf(index) ?? []).IsEmpty();
    }

    [Test]
    public async Task Draft_StaysADraftInItsLanguage()
    {
        var index = await Make([F("pages/about.md"), F("pages/about.de.md", ("draft", true))]);

        _ = await Assert.That((await Expect<PageRoute>(index, "/de/about")).IsDraft).IsTrue();
        _ = await Assert.That((await Expect<PageRoute>(index, "/about")).IsDraft).IsFalse();
        _ = await Assert
            .That((await index.GetAddressAsync(new ContentPath("pages/about.de.md"), default))!.IsDraft)
            .IsTrue();
        var listed = await index.GetLocalizedListedItemsAsync("pages", "de", null, null, 1, 10, default);
        _ = await Assert.That(listed.TotalCount).IsEqualTo(0);
    }

    private async Task ExpectWarning(IContentRouteIndex index, string code, string file)
    {
        if (WarningsOf(index) is { } warnings)
        {
            _ = await Assert.That(warnings.Any(w => w.Code == code && w.File == file)).IsTrue();
        }
    }

    [Test]
    public async Task PublishAt_LocalizedMembers_FollowTheInstant()
    {
        var due = new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
        var index = await Make(
            [F("posts/a.de.md", ("publishAt", "2027-03-01T09:00:00Z"), ("tags", "news")), F("posts/b.md")],
            [Posts]
        );

        var before = await index.GetLocalizedListedItemsAsync("posts", "de", null, null, 1, 10, default);
        var termsBefore = await index.GetLocalizedTermsAsync(TermKind.Tag, "de", default);
        var versionsBefore = await index.GetLanguageVersionsAsync("/de/posts/a", default);
        var result = await index.ReEvaluateAsync(due, default);
        var after = await index.GetLocalizedListedItemsAsync("posts", "de", null, null, 1, 10, default);
        var termsAfter = await index.GetLocalizedTermsAsync(TermKind.Tag, "de", default);
        var versionsAfter = await index.GetLanguageVersionsAsync("/de/posts/a", default);

        _ = await Assert.That(before.Paths).IsEmpty();
        _ = await Assert.That(termsBefore).IsEmpty();
        _ = await Assert.That(versionsBefore.Single(v => v.Language == "de").IsDraft).IsTrue();
        _ = await Assert.That(result.Changed.Select(c => c.Path.Value)).IsEquivalentTo(["posts/a.de.md"]);
        _ = await Assert.That(after.Paths.Count).IsEqualTo(1);
        _ = await Assert.That(termsAfter.Select(t => t.Slug)).IsEquivalentTo(["news"]);
        _ = await Assert.That(versionsAfter.Single(v => v.Language == "de").IsDraft).IsFalse();
    }
}
