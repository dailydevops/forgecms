namespace NetEvolve.ForgeCMS.Rendering;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.ReadingAids;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Taxonomy;

/// <summary>
/// Builds the slot model tree of a page: <see cref="SiteLayoutModel"/> with the page, list or not-found slot as its content
/// and the menus of the places collections are listed in. Everything shown comes from content, front matter or
/// configuration and is rendered as encoded text; only the sanitized Markdown fragment is markup.
/// </summary>
internal sealed partial class PageModelBuilder(
    IContentStore store,
    IContentRouteIndex index,
    ISiteConfigurationProvider configuration,
    IMarkdownRenderer markdown,
    DirectiveRegistry directives,
    IOptions<ForgeCmsOptions> options,
    ReadingAidsComputer readingAids,
    ILogger<PageModelBuilder> logger,
    ShownTerms shownTerms,
    SearchPage? search = null
)
{
    private static readonly Dictionary<string, Type> ContentSlots = new(StringComparer.Ordinal)
    {
        [nameof(PageLayout)] = typeof(PageLayout),
        [nameof(PostLayout)] = typeof(PostLayout),
    };

    internal async ValueTask<SiteLayoutModel> BuildAsync(
        RenderTarget target,
        CancellationToken ct,
        RenderWarnings? warnings = null,
        bool withSearch = true
    )
    {
        ct.ThrowIfCancellationRequested();
        var site = configuration.Current;
        var preview = target is ContentTarget { IsPreview: true };
        // Null on a site without several languages: then no call below differs from what it always was.
        var language = AddressLanguage(target, site);
        var (title, isStart, content, facts) = await PartsAsync(target, site, language, warnings, ct)
            .ConfigureAwait(false);
        var (header, footer, sidebar) = await MenusAsync(site, language, ct).ConfigureAwait(false);

        var (links, switcher) =
            target is ContentTarget { IsPreview: false } shown && language is not null
                ? await LinksAsync(shown, site, facts.Own, ct).ConfigureAwait(false)
                : (new HeadModel(), null);
        var contentLanguage = ContentLanguage(target, site, language);
        var head = await HeadAsync(site, language, contentLanguage, title, facts, links, ct).ConfigureAwait(false);
        return new SiteLayoutModel(
            PageTitles.Plain(title, isStart),
            site.Title,
            contentLanguage,
            content,
            new HeaderModel(site.Title, header),
            new SidebarModel(sidebar),
            new FooterModel(site.Title, footer)
        )
        {
            IsPreview = preview,
            Head = head,
            LanguageSwitcher = switcher,
            // Null when the search is off, shadowed or has no results component, and where the output leaves the process.
            Search =
                withSearch && search is not null
                    ? await search
                        .FormAsync(target is SearchTarget searched ? searched.Text : string.Empty, ct)
                        .ConfigureAwait(false)
                    : null,
        };
    }

    // The title, the content slot and the head facts of the page the target stands for.
    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content, HeadFacts Head)> PartsAsync(
        RenderTarget target,
        SiteConfiguration site,
        string? language,
        RenderWarnings? warnings,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var expander = new FragmentExpander(directives, logger, ContentLanguage(target, site, language), warnings);
        return target switch
        {
            ContentTarget c => await ContentAsync(c, site, language, expander, warnings, ct).ConfigureAwait(false),
            OverviewTarget o => await OverviewAsync(o, site, language, expander, ct).ConfigureAwait(false),
            TermTarget t => await TermPageAsync(t, site, language, ct).ConfigureAwait(false),
            TermOverviewTarget t => await TermOverviewAsync(t, site, language, ct).ConfigureAwait(false),
            AuthorTarget t => await AuthorPageAsync(t, site, language, ct).ConfigureAwait(false),
            AuthorOverviewTarget => await AuthorOverviewAsync(site, language, ct).ConfigureAwait(false),
            NotFoundTarget n => (
                null,
                false,
                Slot(typeof(NotFound), new NotFoundModel(n.RequestedPath)),
                new HeadFacts(HeadPageKind.NotFound)
            ),
            SearchTarget s when search is not null => (
                "Search",
                false,
                Slot(typeof(SearchResults), await search.ResultsAsync(s, ct).ConfigureAwait(false)),
                new HeadFacts(HeadPageKind.Search)
            ),
            _ => throw new ArgumentException("Unknown render target.", nameof(target)),
        };
    }

    // The language of the address: the configured tag the resolver put on the target; a not-found page follows its path.
    private static string? AddressLanguage(RenderTarget target, SiteConfiguration site) =>
        !site.IsMultilingual ? null
        : target is NotFoundTarget notFound
            ? (LanguageAddresses.PrefixedLanguage(site, notFound.RequestedPath)?.Tag ?? site.Language)
        : target.Language ?? site.Language;

    // What the content is written in: that of the address, except for a fallback page, which shows the default language.
    private static string ContentLanguage(RenderTarget target, SiteConfiguration site, string? language) =>
        language is null || target is ContentTarget { IsFallback: true } || IsDefault(site, language)
            ? site.Language
            : language;

    private static bool IsDefault(SiteConfiguration site, string language) =>
        string.Equals(language, site.Language, StringComparison.OrdinalIgnoreCase);

    // An address of the given language: the prefix of a language other than the default is added, nothing else changes.
    private static string InLanguage(SiteConfiguration site, string? language, string address) =>
        language is null || IsDefault(site, language) ? address : LanguageAddresses.Prefixed(language, address);

    // The canonical address and the alternates for the head, and the switcher: only languages that have a published
    // version, never a draft; a fallback page is no alternate of its own, so it names the versions of the default page.
    private async ValueTask<(HeadModel Head, LanguageSwitcherModel? Switcher)> LinksAsync(
        ContentTarget target,
        SiteConfiguration site,
        ContentAddress? own,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (own is null or { IsDraft: true })
        {
            return (new HeadModel(), null);
        }

        var versions = (await index.GetLanguageVersionsAsync(own.Address, ct).ConfigureAwait(false))
            .Where(v => !v.IsDraft)
            .ToList();
        var current = target.IsFallback ? site.Language : target.Language ?? site.Language;
        List<AlternateLink> alternates = [];
        List<LanguageLink> links = [];
        if (versions.Count > 1)
        {
            foreach (var version in versions)
            {
                alternates.Add(new AlternateLink(version.Language, Absolute(site, version.Address)));
                links.Add(
                    new LanguageLink(
                        version.Language,
                        site.FindLanguage(version.Language)?.Name ?? version.Language,
                        Relative(AddressEncoder.Path(version.Address)),
                        string.Equals(version.Language, current, StringComparison.OrdinalIgnoreCase)
                    )
                );
            }

            if (
                versions.FirstOrDefault(v =>
                    string.Equals(v.Language, site.Language, StringComparison.OrdinalIgnoreCase)
                ) is
                { } original
            )
            {
                alternates.Add(new AlternateLink("x-default", Absolute(site, original.Address)));
            }
        }

        return (
            new HeadModel { CanonicalUrl = Absolute(site, own.Address), Alternates = alternates },
            links.Count > 1 ? new LanguageSwitcherModel(links) : null
        );
    }

    private static Uri Absolute(SiteConfiguration site, string address) =>
        new(AbsoluteUrls.Resolve(site, address), UriKind.Absolute);

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content, HeadFacts Head)> ContentAsync(
        ContentTarget target,
        SiteConfiguration site,
        string? addressLanguage,
        FragmentExpander expander,
        RenderWarnings? warnings,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var route = target.Route;
        var item = await store.GetAsync(route.Path, ct).ConfigureAwait(false);
        if (item is null || (item.Draft && !target.IsPreview))
        {
            throw new ContentNotFoundException("The content item is not available.");
        }

        var html = await markdown.RenderAsync(item, ct).ConfigureAwait(false);
        var body = expander.Expand(html);
        var collection = site.Collections.FirstOrDefault(c => c.Name == route.Collection);
        var slot = ContentSlot(route, collection, warnings);
        var isPost = slot == typeof(PostLayout);
        var language = site.IsMultilingual ? ContentLanguage(target, site, target.Language) : null;
        var own = TermMap.Build([new TermSource(item.Path, item.Title, item.Date, item.Metadata)]);
        var aids = await readingAids
            .ComputeAsync(
                new ReadingAidRequest(
                    item,
                    route.Metadata,
                    html,
                    isPost,
                    target.IsPreview,
                    collection,
                    route.Collection,
                    language,
                    [.. own.Terms(TermKind.Tag).Take(ReadingAidLimits.RelatedTags).Select(t => t.Slug)],
                    warnings
                ),
                ct
            )
            .ConfigureAwait(false);
        var (address, served, url) = await ServedAsync(target, site, route, ct).ConfigureAwait(false);
        ForgeModel model = isPost
            ? await PostAsync(item, body, site, language, own, aids, url, ct).ConfigureAwait(false)
            : new PageModel(item.Title, body) { Toc = aids.Toc };
        return (
            item.Title,
            target.IsStart,
            Slot(slot, model),
            await ContentFactsAsync(target, item, site, addressLanguage, route, isPost, model, address, served, url, ct)
                .ConfigureAwait(false)
        );
    }

    // The address a content page is served at: the index entry, the served address (a fallback page is served under the
    // prefix of the requested language) and its absolute form. The head and the comments slot share it.
    private async ValueTask<(ContentAddress? Own, string? Served, Uri? Url)> ServedAsync(
        ContentTarget target,
        SiteConfiguration site,
        PageRoute route,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var own = target.IsPreview ? null : await index.GetAddressAsync(route.Path, ct).ConfigureAwait(false);
        var served = own is { IsDraft: false }
            ? target.IsFallback
                ? InLanguage(site, target.Language, own.Address)
                : own.Address
            : null;
        return (own, served, served is null ? null : AbsoluteOrNull(site, served));
    }

    // The head facts of a content page. A preview has no public address, so it gets no address, trail or feed link; a page
    // whose address the index does not confirm (or only as a draft) is treated the same way.
    private async ValueTask<HeadFacts> ContentFactsAsync(
        ContentTarget target,
        ContentItem item,
        SiteConfiguration site,
        string? addressLanguage,
        PageRoute route,
        bool isPost,
        ForgeModel model,
        ContentAddress? own,
        string? served,
        Uri? url,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        IReadOnlyList<NavigationItem>? trail = null;
        if (url is not null && !target.IsStart)
        {
            trail =
            [
                .. await AncestorsAsync(site, addressLanguage, route.Collection, served!, ct).ConfigureAwait(false),
                new NavigationItem(item.Title, url),
            ];
        }

        return new HeadFacts(
            target.IsStart ? HeadPageKind.Home
            : isPost ? HeadPageKind.Article
            : HeadPageKind.Page
        )
        {
            Own = own,
            Url = url,
            Trail = trail,
            Description = item.Metadata.GetValueOrDefault("description"),
            Summary = item.Metadata.GetValueOrDefault("summary"),
            Image = item.Metadata.GetValueOrDefault("image"),
            Published = item.Date,
            Modified = FeedAddresses.Updated(item.Metadata),
            Authors = model is PostModel post ? [.. post.Authors.Select(a => a.Name)] : [],
            IsDraft = target.IsPreview,
        };
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content, HeadFacts Head)> OverviewAsync(
        OverviewTarget target,
        SiteConfiguration site,
        string? language,
        FragmentExpander expander,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var route = target.Route;
        var collection = site.Collections.FirstOrDefault(c => c.Name == route.Collection);
        var pageSize = collection?.PageSize ?? CollectionDefinition.DefaultPageSize;

        // The index owns the visibility rules: it names the publicly listed items of this page and how many there are
        // over all pages, so hidden items count for neither the page size nor the page count.
        var listed = language is null
            ? await index
                .GetListedItemsAsync(route.Collection, route.Folder, collection?.Sort, target.Page, pageSize, ct)
                .ConfigureAwait(false)
            : await index
                .GetLocalizedListedItemsAsync(
                    route.Collection,
                    language,
                    route.Folder,
                    collection?.Sort,
                    target.Page,
                    pageSize,
                    ct
                )
                .ConfigureAwait(false);
        var pageCount = Math.Max(1, (int)Math.Ceiling(listed.TotalCount / (double)pageSize));
        if (target.Page > pageCount)
        {
            throw new ContentNotFoundException("The page is beyond the last page.");
        }

        var cards = await CardsAsync(listed.Paths, site, language, route.Collection, ct).ConfigureAwait(false);

        RenderFragment? intro = null;
        if (route.Section is { Body: var introBody } && !string.IsNullOrWhiteSpace(introBody))
        {
            intro = expander.Expand(await markdown.RenderAsync(introBody, ct).ConfigureAwait(false));
        }

        var style = collection?.PagingStyle ?? PagingStyle.Path;
        var segment = collection?.PagingSegment ?? "page";
        var model = new PostListModel(
            route.Title,
            cards,
            target.Page,
            pageCount,
            target.Page > 1 ? Relative(PagingAddresses.Page(style, segment, target.Address, target.Page - 1)) : null,
            target.Page < pageCount
                ? Relative(PagingAddresses.Page(style, segment, target.Address, target.Page + 1))
                : null,
            intro
        );
        var baseUrl = AbsoluteOrNull(site, target.Address);
        return (
            route.Title,
            target.IsStart,
            Slot(typeof(PostList), model),
            new HeadFacts(target.IsStart ? HeadPageKind.Home : HeadPageKind.Overview)
            {
                Url = PagedUrl(site, style, segment, target.Address, target.Page),
                Trail = target.IsStart || baseUrl is null ? null : Crumbs((route.Title, baseUrl)),
                Description = route.Section?.FrontMatter.GetValueOrDefault("description"),
            }
        );
    }

    private async ValueTask<List<PostCardModel>> CardsAsync(
        IReadOnlyList<ContentPath> paths,
        SiteConfiguration site,
        string? language,
        string? collection,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var cards = new List<PostCardModel>(paths.Count);
        // Title, date, summary and address of a publicly listed post come from a collection snapshot that is already
        // built (a first request never builds one); any other path is read from the store.
        var members = readingAids.BuiltMembers(paths, site.Collections, collection, language);
        foreach (var path in paths)
        {
            if (members.TryGetValue(path, out var member))
            {
                cards.Add(new PostCardModel(member.Url, member.Title, member.Date, member.Summary));
                continue;
            }

            // An item removed or hidden since the index answered (the watcher has not caught up yet) is skipped; the
            // total stays as the index gave it, so such a page can be short until the next rebuild.
            var item = await store.GetAsync(path, ct).ConfigureAwait(false);
            var address = item is null ? null : await index.GetAddressAsync(path, ct).ConfigureAwait(false);
            if (item is null || address is null || address.IsDraft)
            {
                LogUnlinked(logger, LogText.Clean(path.Value));
                continue;
            }

            cards.Add(
                new PostCardModel(
                    new Uri(AddressEncoder.Path(address.Address), UriKind.Relative),
                    item.Title,
                    item.Date,
                    item.Metadata.TryGetValue("summary", out var summary) && summary is string text
                        ? text
                        : string.Empty
                )
            );
        }

        return cards;
    }

    // The tags and categories of a post that have a page: the index decides, so a term only drafts carry gets no link.
    // The terms are read with the same rules as indexing (see TermMap); a rejected term is left out.
    private async ValueTask<PostModel> PostAsync(
        ContentItem item,
        RenderFragment body,
        SiteConfiguration site,
        string? language,
        TermMap own,
        ReadingAidResult aids,
        Uri? url,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var related = await CardsAsync(aids.Related, site, language, item.Collection, ct).ConfigureAwait(false);
        return new PostModel(item.Title, item.Date, body)
        {
            Tags = await ItemsAsync(own, TermKind.Tag, site, language, ct).ConfigureAwait(false),
            Categories = await ItemsAsync(own, TermKind.Category, site, language, ct).ConfigureAwait(false),
            Authors = await AuthorsOfAsync(item, site, language, ct).ConfigureAwait(false),
            Comments = url is null ? null : new CommentsModel(url, item.Title, language ?? site.Language),
            Aids = new ReadingAidsModel
            {
                Toc = aids.Toc,
                ReadingTime = aids.ReadingTime,
                RelatedPosts = related.Count == 0 ? null : new RelatedPostsModel(related),
                Series = aids.Series,
                Navigation = aids.Navigation,
            },
        };
    }

    private static string TermOverviewTitle(TermKind kind) => kind == TermKind.Tag ? "Tags" : "Categories";

    private async ValueTask<List<TermItem>> ItemsAsync(
        TermMap own,
        TermKind kind,
        SiteConfiguration site,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var items = new List<TermItem>();
        foreach (var term in own.Terms(kind))
        {
            var listing = language is null
                ? await index.GetTermItemsAsync(kind, term.Slug, 1, 1, ct).ConfigureAwait(false)
                : await index.GetLocalizedTermItemsAsync(kind, language, term.Slug, 1, 1, ct).ConfigureAwait(false);
            // Also a term left out here: it appears once the index lists it.
            shownTerms.Add(language, kind, term.Slug, listing?.Items.TotalCount ?? 0);
            if (listing is not null)
            {
                items.Add(
                    new TermItem(
                        term.Name,
                        Relative(AddressEncoder.Path(InLanguage(site, language, TermAddresses.Term(kind, term.Slug)))),
                        listing.Items.TotalCount
                    )
                );
            }
        }

        return items;
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content, HeadFacts Head)> TermPageAsync(
        TermTarget target,
        SiteConfiguration site,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var route = target.Route;
        var pageSize = TermPageSize.Of(options.Value);
        var listing = (
            language is null
                ? await index.GetTermItemsAsync(route.Kind, route.Slug, target.Page, pageSize, ct).ConfigureAwait(false)
                : await index
                    .GetLocalizedTermItemsAsync(route.Kind, language, route.Slug, target.Page, pageSize, ct)
                    .ConfigureAwait(false)
        ) ?? throw new ContentNotFoundException("The term has no published item.");
        var pageCount = Math.Max(1, (int)Math.Ceiling(listing.Items.TotalCount / (double)pageSize));
        if (target.Page > pageCount)
        {
            throw new ContentNotFoundException("The page is beyond the last page.");
        }

        string Address(int page) =>
            AddressEncoder.Path(
                InLanguage(
                    site,
                    language,
                    page == 1
                        ? TermAddresses.Term(route.Kind, route.Slug)
                        : TermAddresses.Page(route.Kind, route.Slug, page)
                )
            );

        var cards = await CardsAsync(listing.Items.Paths, site, language, null, ct).ConfigureAwait(false);
        var model = new PostListModel(
            listing.Title,
            cards,
            target.Page,
            pageCount,
            target.Page > 1 ? Relative(Address(target.Page - 1)) : null,
            target.Page < pageCount ? Relative(Address(target.Page + 1)) : null
        );
        var termUrl = AbsoluteOrNull(site, InLanguage(site, language, TermAddresses.Term(route.Kind, route.Slug)));
        return (
            listing.Title,
            false,
            Slot(typeof(PostList), model),
            new HeadFacts(HeadPageKind.TermPage)
            {
                Term = route.Kind,
                Url =
                    target.Page == 1
                        ? termUrl
                        : AbsoluteOrNull(
                            site,
                            InLanguage(site, language, TermAddresses.Page(route.Kind, route.Slug, target.Page))
                        ),
                Trail = Crumbs(
                    (
                        TermOverviewTitle(route.Kind),
                        AbsoluteOrNull(site, InLanguage(site, language, TermAddresses.Overview(route.Kind)))
                    ),
                    (listing.Title, termUrl)
                ),
            }
        );
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content, HeadFacts Head)> TermOverviewAsync(
        TermOverviewTarget target,
        SiteConfiguration site,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var kind = target.Route.Kind;
        var terms = language is null
            ? await index.GetTermsAsync(kind, ct).ConfigureAwait(false)
            : await index.GetLocalizedTermsAsync(kind, language, ct).ConfigureAwait(false);
        var title = TermOverviewTitle(kind);
        var model = new TermOverviewModel(
            title,
            kind,
            [
                .. terms.Select(t => new TermItem(
                    t.Name,
                    Relative(AddressEncoder.Path(InLanguage(site, language, TermAddresses.Term(kind, t.Slug)))),
                    t.Count
                )),
            ]
        );
        var overviewUrl = AbsoluteOrNull(site, InLanguage(site, language, TermAddresses.Overview(kind)));
        return (
            title,
            false,
            Slot(typeof(TermOverview), model),
            new HeadFacts(HeadPageKind.TermOverview)
            {
                Term = kind,
                Url = overviewUrl,
                Trail = Crumbs((title, overviewUrl)),
            }
        );
    }

    private async ValueTask<(NavigationModel Header, NavigationModel Footer, NavigationModel Sidebar)> MenusAsync(
        SiteConfiguration site,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        List<NavigationItem> header = [];
        List<NavigationItem> footer = [];
        List<NavigationItem> sidebar = [];
        foreach (var collection in site.Collections.Where(c => c.Listed != ListingPlaces.None))
        {
            var entry = await EntryAsync(collection, language, ct).ConfigureAwait(false);
            if (entry is null)
            {
                continue;
            }

            if (collection.Listed.HasFlag(ListingPlaces.Header))
            {
                header.Add(entry);
            }

            if (collection.Listed.HasFlag(ListingPlaces.Footer))
            {
                footer.Add(entry);
            }

            if (collection.Listed.HasFlag(ListingPlaces.Sidebar))
            {
                sidebar.Add(entry);
            }
        }

        return (new NavigationModel(header), new NavigationModel(footer), new NavigationModel(sidebar));
    }

    // The entry links the overview of the collection and carries the overview title. A collection that currently
    // serves nothing at its overview address gets no entry, so the menu never links a dead address.
    private async ValueTask<NavigationItem?> EntryAsync(
        CollectionDefinition collection,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var address = language is null
            ? await index.GetOverviewAddressAsync(collection.Name, ct).ConfigureAwait(false)
            : await index.GetLocalizedOverviewAddressAsync(collection.Name, language, ct).ConfigureAwait(false);
        var title = address is null
            ? null
            : await index.ResolveAsync(address, ct).ConfigureAwait(false) switch
            {
                SectionOverviewRoute overview => overview.Title,
                PageRoute { IsDraft: false } page => (await store.GetAsync(page.Path, ct).ConfigureAwait(false))?.Title,
                _ => null,
            };
        if (address is null || title is null)
        {
            LogNoMenuEntry(logger, LogText.Clean(collection.Name));
            return null;
        }

        return new NavigationItem(
            string.IsNullOrWhiteSpace(title) ? collection.Name : title,
            Relative(AddressEncoder.Path(address))
        );
    }

    // Closed list: the slot comes from a fixed name table, never from a type lookup by name.
    private Type ContentSlot(PageRoute route, CollectionDefinition? collection, RenderWarnings? warnings)
    {
        if (route.Metadata.TryGetValue("slot", out var value))
        {
            if (value is string name && ContentSlots.TryGetValue(name, out var slot))
            {
                return slot;
            }

            LogUnknownSlot(logger, LogText.Clean(value?.ToString()), LogText.Clean(route.Path.Value));
            warnings?.Add(
                ContentDiagnosticCodes.UnknownSlot,
                $"The slot '{value}' is not one of PageLayout and PostLayout; PageLayout is used.",
                ContentDiagnosticArguments.Of(("kind", "page"), ("slot", value?.ToString() ?? string.Empty))
            );
            return typeof(PageLayout);
        }

        if (collection is not null && ContentSlots.TryGetValue(collection.DefaultSlot, out var fallback))
        {
            return fallback;
        }

        LogUnknownSlot(logger, LogText.Clean(collection?.DefaultSlot), LogText.Clean(route.Path.Value));
        warnings?.Add(
            ContentDiagnosticCodes.UnknownSlot,
            $"The default slot '{collection?.DefaultSlot}' of the collection is not one of PageLayout and PostLayout; PageLayout is used.",
            ContentDiagnosticArguments.Of(("kind", "collection"), ("slot", collection?.DefaultSlot ?? string.Empty))
        );
        return typeof(PageLayout);
    }

    private static Uri Relative(string address) => new(address, UriKind.Relative);

    private static RenderFragment Slot(Type slot, ForgeModel model) => new SlotCall(slot, model).Render;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The slot '{Slot}' of '{Path}' is not one of PageLayout and PostLayout; PageLayout is used."
    )]
    private static partial void LogUnknownSlot(ILogger logger, string? slot, string path);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The collection '{Collection}' serves nothing at its overview address and gets no menu entry."
    )]
    private static partial void LogNoMenuEntry(ILogger logger, string collection);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "'{Path}' is no longer available or has no public address and is left out of the overview."
    )]
    private static partial void LogUnlinked(ILogger logger, string path);
}
