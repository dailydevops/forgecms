namespace NetEvolve.ForgeCMS.Tests.Unit.Routing;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Search;

public class RouteResolverTests
{
    private static readonly DocumentDefinition Feed = new(
        "/feed.xml",
        DocumentContentType.Xml,
        typeof(SearchResults),
        (_, _) => throw new NotSupportedException()
    );

    private sealed class Templates : IForgeTemplateResolver
    {
        public Type? Resolve(Type slot) => slot;
    }

    private sealed class Site(SiteConfiguration current) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } = current;
    }

    private sealed class Logger<T> : Microsoft.Extensions.Logging.ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Messages.Add(formatter(state, exception));
    }

    private sealed class Setup
    {
        public StubRouteIndex Index { get; } = new();

        public Logger<RouteResolver> Log { get; } = new();

        public RouteResolver Resolver { get; }

        public Setup(PagingStyle style = PagingStyle.Path, bool multilingual = false, bool search = true)
        {
            var collections = new[]
            {
                new CollectionDefinition(
                    "posts",
                    "posts",
                    new UrlPattern("/posts/{slug}"),
                    null,
                    "PostLayout",
                    ListingPlaces.Header,
                    2,
                    style,
                    "page"
                ),
            };
            var configuration = new Site(
                multilingual
                    ? new SiteConfiguration(
                        "T",
                        new Uri("https://example.test/"),
                        collections,
                        null,
                        "en",
                        [new SiteLanguage("en"), new SiteLanguage("de")],
                        MissingTranslationMode.Fallback
                    )
                    : new SiteConfiguration("T", new Uri("https://example.test/"), collections)
            );
            var options = new ForgeCmsOptions();
            options.ReservedPrefixes.Add("/api");
            options.Search.Enabled = search;
            var reserved = new ReservedPathPolicy(Options.Create(options), NullLogger<ReservedPathPolicy>.Instance);
            var documents = new DocumentOptions();
            documents.Definitions.Add(Feed);
            Resolver = new RouteResolver(
                Index,
                configuration,
                reserved,
                new DocumentRegistry(Options.Create(documents), reserved),
                new LanguageFallback(Index, configuration),
                new SearchSettings(Options.Create(options), new Templates()),
                Log
            );
        }

        public Task<RouteDecision> Resolve(string path, string query = "", CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Resolver
                .ResolveAsync(
                    path,
                    new QueryCollection(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query)),
                    ct
                )
                .AsTask();
        }
    }

    private static PageRoute Page(string path, bool draft = false, string? language = null) =>
        new(
            new ContentPath(path),
            new ContentId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
            "pages",
            new Dictionary<string, object?>(),
            draft,
            null
        )
        {
            Language = language,
        };

    private static SectionOverviewRoute Overview() => new("posts", new ContentPath("posts"), "Posts", null);

    private static async Task<T> Served<T>(RouteDecision decision)
        where T : RenderTarget
    {
        var serve = await Assert.That(decision).IsTypeOf<Serve>();
        var target = await Assert.That(serve!.Target).IsTypeOf<T>();
        return target!;
    }

    private static async Task<string> MovedTo(RouteDecision decision)
    {
        var moved = await Assert.That(decision).IsTypeOf<Moved>();
        return moved!.Location;
    }

    [Test]
    [Arguments("")]
    [Arguments("about")]
    [Arguments("//evil.example")]
    [Arguments("/a\\b")]
    [Arguments("/a\nb")]
    [Arguments("/api")]
    [Arguments("/API/orders")]
    [Arguments("/media/x.png")]
    public async Task UnacceptableOrReservedPath_IsRejectedWithoutAskingTheIndex(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();

        _ = await Assert.That(await setup.Resolve(path, ct: ct)).IsTypeOf<Rejected>();
        _ = await Assert.That(setup.Index.Asked).IsEmpty();
    }

    [Test]
    public async Task PublishedPage_IsServedWithItsAddressAndStartFlag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/about"] = Page("pages/about.md");
        setup.Index.Routes["/"] = Page("pages/index.md");

        var about = await Served<ContentTarget>(await setup.Resolve("/about", ct: ct));
        var start = await Served<ContentTarget>(await setup.Resolve("/", ct: ct));

        _ = await Assert.That(about.IsStart).IsFalse();
        _ = await Assert.That(about.IsPreview).IsFalse();
        _ = await Assert.That(about.ViewAddress).IsEqualTo("/about");
        _ = await Assert.That(about.Language).IsNull();
        _ = await Assert.That(start.IsStart).IsTrue();
    }

    [Test]
    public async Task TrailingSlashes_MoveToTheAddressOfTheContentKeepingTheQuery(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/a b"] = Page("pages/a.md");

        _ = await Assert.That(await MovedTo(await setup.Resolve("/a b//", "?x=1", ct: ct))).IsEqualTo("/a%20b?x=1");
        _ = await Assert.That(await setup.Resolve("/nothing/", ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    public async Task DraftPage_IsAPreviewOnlyDecisionForExactlyItsFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/wip"] = Page("pages/wip.md", draft: true);

        var draft = (await setup.Resolve("/wip", ct: ct)) as Draft;

        _ = await Assert.That(draft).IsNotNull();
        _ = await Assert.That(draft!.Item).IsEqualTo(new ContentPath("pages/wip.md"));
        _ = await Assert.That(draft.Otherwise).IsNull();
        var target = (ContentTarget)((Serve)draft.Inner).Target;
        _ = await Assert.That(target.IsPreview).IsTrue();
        _ = await Assert.That(target.ViewAddress).IsNull();
        var moved = (await setup.Resolve("/wip/", ct: ct)) as Draft;
        _ = await Assert.That(moved!.Inner).IsTypeOf<Moved>();
    }

    [Test]
    public async Task PageAsset_IsServedOnlyAtItsExactAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/p/a.png"] = new PageAssetRoute(new AssetPath("pages/p/a.png"), false);
        setup.Index.Routes["/p/d.png"] = new PageAssetRoute(new AssetPath("pages/p/d.png"), true);

        var file = (await setup.Resolve("/p/a.png", ct: ct)) as ServeAsset;
        var draft = (await setup.Resolve("/p/d.png", ct: ct)) as Draft;

        _ = await Assert.That(file!.Path.Value).IsEqualTo("pages/p/a.png");
        _ = await Assert.That(draft!.Item).IsEqualTo(new ContentPath("pages/p/index.md"));
        _ = await Assert.That(((ServeAsset)draft.Inner).Path.Value).IsEqualTo("pages/p/d.png");
        _ = await Assert.That(await setup.Resolve("/p/a.png/", ct: ct)).IsTypeOf<Missing>();
        _ = await Assert.That(await setup.Resolve("/p/d.png/", ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    [Arguments("//evil.example")]
    [Arguments("https://evil.example/")]
    [Arguments("/new//")]
    [Arguments("/api/x")]
    [Arguments("/old")]
    [Arguments("/a\\b")]
    public async Task Redirect_ToATargetThatIsNotValidOnTheSite_IsMissingAndLogged(string target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/old"] = new RouteRedirect(target, false);

        _ = await Assert.That(await setup.Resolve("/old", ct: ct)).IsTypeOf<Missing>();
        _ = await Assert.That(setup.Log.Messages).HasSingleItem();
    }

    [Test]
    public async Task Redirect_MovesToTheEncodedTargetAndDraftRedirectsStayHidden(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/old"] = new RouteRedirect("/new/caf\u00e9", false);
        setup.Index.Routes["/old-draft"] = new RouteRedirect("/new", true);
        setup.Index.Routes["/bad-draft"] = new RouteRedirect("//evil.example", true);

        _ = await Assert
            .That(await MovedTo(await setup.Resolve("/old", "?a=1", ct: ct)))
            .IsEqualTo("/new/caf%C3%A9?a=1");
        var hidden = (await setup.Resolve("/old-draft", ct: ct)) as Draft;
        _ = await Assert.That(hidden!.Item).IsNull();
        _ = await Assert.That(hidden.ViaAddress).IsEqualTo("/new");
        _ = await Assert.That(((Moved)hidden.Inner).Location).IsEqualTo("/new");
        _ = await Assert.That(await setup.Resolve("/bad-draft", ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    public async Task Overview_PagedByPath_ServesLaterPagesAndMovesPageOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/posts/"] = Overview();

        var first = await Served<OverviewTarget>(await setup.Resolve("/posts/", ct: ct));
        var second = await Served<OverviewTarget>(await setup.Resolve("/posts/page/2", ct: ct));

        _ = await Assert.That(first.Page).IsEqualTo(1);
        _ = await Assert.That(second.Page).IsEqualTo(2);
        _ = await Assert.That(second.Address).IsEqualTo("/posts/");
        _ = await Assert.That(second.ViewAddress).IsEqualTo("/posts/");
        _ = await Assert.That(second.IsStart).IsFalse();
        _ = await Assert
            .That(await MovedTo(await setup.Resolve("/posts/page/1", "?x=1", ct: ct)))
            .IsEqualTo("/posts/?x=1");
        _ = await Assert.That(await MovedTo(await setup.Resolve("/posts/page/3/", ct: ct))).IsEqualTo("/posts/page/3");
    }

    [Test]
    [Arguments("/posts/page/0")]
    [Arguments("/posts/page/02")]
    [Arguments("/posts/page/x")]
    [Arguments("/posts/other/2")]
    [Arguments("/posts/page/2000000000")]
    [Arguments("/other/page/2")]
    [Arguments("/2")]
    public async Task Overview_PagedByPath_UnknownFollowUpAddressesAreMissing(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/posts/"] = Overview();

        _ = await Assert.That(await setup.Resolve(path, ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    public async Task Overview_AtTheRoot_PagesFromTheRoot(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/"] = Overview();

        var second = await Served<OverviewTarget>(await setup.Resolve("/page/2", ct: ct));

        _ = await Assert.That(second.Address).IsEqualTo("/");
        _ = await Assert.That(second.IsStart).IsTrue();
    }

    [Test]
    public async Task Overview_PagedByPath_IgnoresAQueryStyleCollection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup(PagingStyle.Query);
        setup.Index.Routes["/posts/"] = Overview();

        _ = await Assert.That(await setup.Resolve("/posts/page/2", ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    public async Task Overview_PagedByQuery_ReadsTheParameter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup(PagingStyle.Query);
        setup.Index.Routes["/posts/"] = Overview();

        var second = await Served<OverviewTarget>(await setup.Resolve("/posts/", "?page=2", ct: ct));

        _ = await Assert.That(second.Page).IsEqualTo(2);
        _ = await Assert
            .That(await MovedTo(await setup.Resolve("/posts/", "?page=1&x=2", ct: ct)))
            .IsEqualTo("/posts/?x=2");
        _ = await Assert.That(await setup.Resolve("/posts/", "?page=0", ct: ct)).IsTypeOf<Missing>();
        _ = await Assert.That(await setup.Resolve("/posts/", "?page=2&page=3", ct: ct)).IsTypeOf<Missing>();
        _ = await Assert.That(await setup.Resolve("/posts/", "?page=2000000000", ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    public async Task Overview_PagedByPath_IgnoresTheQueryParameter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/posts/"] = Overview();

        var target = await Served<OverviewTarget>(await setup.Resolve("/posts/", "?page=5", ct: ct));

        _ = await Assert.That(target.Page).IsEqualTo(1);
    }

    [Test]
    public async Task TermAndAuthorPages_AreServedAndPagedWithATrailingSlash(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();
        setup.Index.Routes["/tags/net/"] = new TermRoute(TermKind.Tag, "net", "Net");
        setup.Index.Routes["/authors/ann/"] = new AuthorRoute("ann", "Ann");
        setup.Index.Routes["/tags/"] = new TermOverviewRoute(TermKind.Tag);
        setup.Index.Routes["/authors/"] = new AuthorOverviewRoute();

        _ = await Assert.That((await Served<TermTarget>(await setup.Resolve("/tags/net/", ct: ct))).Page).IsEqualTo(1);
        _ = await Assert
            .That((await Served<AuthorTarget>(await setup.Resolve("/authors/ann/", ct: ct))).Page)
            .IsEqualTo(1);
        _ = await Assert
            .That((await Served<TermOverviewTarget>(await setup.Resolve("/tags/", ct: ct))).ViewAddress)
            .IsEqualTo("/tags/");
        _ = await Assert
            .That((await Served<AuthorOverviewTarget>(await setup.Resolve("/authors/", ct: ct))).ViewAddress)
            .IsEqualTo("/authors/");
        var term = await Served<TermTarget>(await setup.Resolve("/tags/net/page/3/", ct: ct));
        var author = await Served<AuthorTarget>(await setup.Resolve("/authors/ann/page/3/", ct: ct));
        _ = await Assert.That(term.Page).IsEqualTo(3);
        _ = await Assert.That(term.ViewAddress).IsEqualTo("/tags/net/");
        _ = await Assert.That(author.Page).IsEqualTo(3);
        _ = await Assert.That(author.ViewAddress).IsEqualTo("/authors/ann/");
        _ = await Assert
            .That(await MovedTo(await setup.Resolve("/tags/net/page/3", ct: ct)))
            .IsEqualTo("/tags/net/page/3/");
        _ = await Assert
            .That(await MovedTo(await setup.Resolve("/tags/net/page/1/", "?x=1", ct: ct)))
            .IsEqualTo("/tags/net/?x=1");
        _ = await Assert.That(await setup.Resolve("/tags/net/page/2000000000/", ct: ct)).IsTypeOf<Missing>();
        _ = await Assert.That(await setup.Resolve("/tags/none/page/2/", ct: ct)).IsTypeOf<Missing>();
        _ = await Assert.That(await setup.Resolve("/tags/net/other/2/", ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    public async Task Document_IsServedOnlyWhenNothingPublishedHoldsTheAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();

        var free = await Served<DocumentTarget>(await setup.Resolve("/feed.xml", ct: ct));

        _ = await Assert.That(free.Document).IsEqualTo(Feed);
        _ = await Assert.That(await setup.Resolve("/feed.xml/", ct: ct)).IsTypeOf<Missing>();

        setup.Index.Routes["/feed.xml"] = Page("pages/feed.md", draft: true);
        var hidden = (await setup.Resolve("/feed.xml", ct: ct)) as Draft;
        _ = await Assert.That(((Serve)hidden!.Otherwise!).Target).IsTypeOf<DocumentTarget>();

        setup.Index.Routes["/feed.xml"] = Page("pages/feed.md");
        _ = await Served<ContentTarget>(await setup.Resolve("/feed.xml", ct: ct));
        _ = await Served<ContentTarget>(await setup.Resolve("/feed.xml", ct: ct));
        _ = await Assert.That(setup.Log.Messages).HasSingleItem();
        _ = await Assert.That(setup.Log.Messages[0]).Contains("pages/feed.md");
    }

    [Test]
    public async Task Search_AnswersOnlyAtItsAddressWhenNothingElseHoldsIt(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup();

        var search = await Served<SearchTarget>(await setup.Resolve("/search", "?q=abc", ct: ct));

        _ = await Assert.That(search.Text).IsEqualTo("ABC");
        _ = await Assert.That(await setup.Resolve("/search", "?q=a&q=b", ct: ct)).IsTypeOf<Missing>();
        _ = await Assert.That(await setup.Resolve("/search/", "?q=abc", ct: ct)).IsTypeOf<Missing>();

        setup.Index.Routes["/search"] = Page("pages/search.md");
        _ = await Served<ContentTarget>(await setup.Resolve("/search", "?q=abc", ct: ct));
        _ = await Served<ContentTarget>(await setup.Resolve("/search", "?q=abc", ct: ct));
        _ = await Assert.That(setup.Log.Messages).HasSingleItem();

        setup.Index.Routes["/search"] = Page("pages/search.md", draft: true);
        var hidden = (await setup.Resolve("/search", "?q=abc", ct: ct)) as Draft;
        _ = await Assert.That(((Serve)hidden!.Otherwise!).Target).IsTypeOf<SearchTarget>();
    }

    [Test]
    public async Task Search_SwitchedOff_IsMissing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup(search: false);

        _ = await Assert.That(await setup.Resolve("/search", "?q=abc", ct: ct)).IsTypeOf<Missing>();
    }

    [Test]
    public async Task Multilingual_CarriesTheConfiguredTagAndFallsBackUnderThePrefix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var setup = new Setup(multilingual: true);
        setup.Index.Routes["/about"] = Page("pages/about.md", language: "en");

        var original = await Served<ContentTarget>(await setup.Resolve("/about", ct: ct));
        var fallback = await Served<ContentTarget>(await setup.Resolve("/de/about", ct: ct));

        _ = await Assert.That(original.Language).IsEqualTo("en");
        _ = await Assert.That(fallback.Language).IsEqualTo("de");
        _ = await Assert.That(fallback.IsFallback).IsTrue();
        _ = await Assert
            .That((await Served<SearchTarget>(await setup.Resolve("/search", "?q=abc", ct: ct))).Language)
            .IsEqualTo("en");

        setup.Index.Routes["/de/about"] = Page("de/pages/about.md", draft: true, language: "de");
        var hidden = (await setup.Resolve("/de/about", ct: ct)) as Draft;
        _ = await Assert.That(hidden!.Otherwise).IsTypeOf<Serve>();

        setup.Index.Routes["/de/only"] = Page("de/pages/only.md", draft: true, language: "de");
        var only = (await setup.Resolve("/de/only", ct: ct)) as Draft;
        _ = await Assert.That(only!.Otherwise).IsNull();
    }

    [Test]
    public async Task Describe_NamesFilesAliasesAndAuthors()
    {
        _ = await Assert.That(RouteResolver.Describe(Page("pages/a.md"))).IsEqualTo("pages/a.md");
        _ = await Assert
            .That(RouteResolver.Describe(new PageAssetRoute(new AssetPath("pages/a/b.png"), false)))
            .IsEqualTo("pages/a/b.png");
        _ = await Assert
            .That(RouteResolver.Describe(new AuthorRoute("ann", "Ann")))
            .IsEqualTo("the page of the author 'Ann'");
        _ = await Assert
            .That(RouteResolver.Describe(new AuthorOverviewRoute()))
            .IsEqualTo("the overview of the authors");
    }
}
