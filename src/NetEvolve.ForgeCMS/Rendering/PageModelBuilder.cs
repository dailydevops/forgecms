namespace NetEvolve.ForgeCMS.Rendering;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Markdown;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Markdown.Directives;
using NetEvolve.ForgeCMS.Routing;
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
    ILogger<PageModelBuilder> logger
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
        RenderWarnings? warnings = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var site = configuration.Current;
        var expander = new FragmentExpander(directives, logger, warnings);
        var preview = target is ContentTarget { IsPreview: true };
        var (title, isStart, content) = target switch
        {
            ContentTarget c => await ContentAsync(c, site, expander, warnings, ct).ConfigureAwait(false),
            OverviewTarget o => await OverviewAsync(o, site, expander, ct).ConfigureAwait(false),
            TermTarget t => await TermPageAsync(t, ct).ConfigureAwait(false),
            TermOverviewTarget t => await TermOverviewAsync(t, ct).ConfigureAwait(false),
            AuthorTarget t => await AuthorPageAsync(t, ct).ConfigureAwait(false),
            AuthorOverviewTarget t => await AuthorOverviewAsync(t, ct).ConfigureAwait(false),
            NotFoundTarget n => (null, false, Slot(typeof(NotFound), new NotFoundModel(n.RequestedPath))),
            _ => throw new ArgumentException("Unknown render target.", nameof(target)),
        };

        var (header, footer, sidebar) = await MenusAsync(site, ct).ConfigureAwait(false);
        return new SiteLayoutModel(
            PageTitles.Plain(title, isStart),
            site.Title,
            site.Language,
            content,
            new HeaderModel(site.Title, header),
            new SidebarModel(sidebar),
            new FooterModel(site.Title, footer)
        )
        {
            IsPreview = preview,
        };
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content)> ContentAsync(
        ContentTarget target,
        SiteConfiguration site,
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

        var body = expander.Expand(await markdown.RenderAsync(item, ct).ConfigureAwait(false));
        var slot = ContentSlot(route, site.Collections.FirstOrDefault(c => c.Name == route.Collection), warnings);
        ForgeModel model =
            slot == typeof(PostLayout)
                ? await PostAsync(item, body, route.Language, ct).ConfigureAwait(false)
                : new PageModel(item.Title, body);
        return (item.Title, target.IsStart, Slot(slot, model));
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content)> OverviewAsync(
        OverviewTarget target,
        SiteConfiguration site,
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
        var listed = await index
            .GetListedItemsAsync(route.Collection, route.Folder, collection?.Sort, target.Page, pageSize, ct)
            .ConfigureAwait(false);
        var pageCount = Math.Max(1, (int)Math.Ceiling(listed.TotalCount / (double)pageSize));
        if (target.Page > pageCount)
        {
            throw new ContentNotFoundException("The page is beyond the last page.");
        }

        var cards = await CardsAsync(listed.Paths, ct).ConfigureAwait(false);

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
        return (route.Title, target.IsStart, Slot(typeof(PostList), model));
    }

    private async ValueTask<List<PostCardModel>> CardsAsync(IReadOnlyList<ContentPath> paths, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var cards = new List<PostCardModel>(paths.Count);
        foreach (var path in paths)
        {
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
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var own = TermMap.Build([new TermSource(item.Path, item.Title, item.Date, item.Metadata)]);
        return new PostModel(item.Title, item.Date, body)
        {
            Tags = await ItemsAsync(own, TermKind.Tag, ct).ConfigureAwait(false),
            Categories = await ItemsAsync(own, TermKind.Category, ct).ConfigureAwait(false),
            Authors = await AuthorsOfAsync(item, language, ct).ConfigureAwait(false),
        };
    }

    private async ValueTask<List<TermItem>> ItemsAsync(TermMap own, TermKind kind, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var items = new List<TermItem>();
        foreach (var term in own.Terms(kind))
        {
            var listing = await index.GetTermItemsAsync(kind, term.Slug, 1, 1, ct).ConfigureAwait(false);
            if (listing is not null)
            {
                items.Add(
                    new TermItem(
                        term.Name,
                        Relative(AddressEncoder.Path(TermAddresses.Term(kind, term.Slug))),
                        listing.Items.TotalCount
                    )
                );
            }
        }

        return items;
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content)> TermPageAsync(
        TermTarget target,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var route = target.Route;
        var pageSize = TermPageSize.Of(options.Value);
        var listing = await index
            .GetTermItemsAsync(route.Kind, route.Slug, target.Page, pageSize, ct)
            .ConfigureAwait(false)
            ?? throw new ContentNotFoundException("The term has no published item.");
        var pageCount = Math.Max(1, (int)Math.Ceiling(listing.Items.TotalCount / (double)pageSize));
        if (target.Page > pageCount)
        {
            throw new ContentNotFoundException("The page is beyond the last page.");
        }

        string Address(int page) =>
            AddressEncoder.Path(
                page == 1
                    ? TermAddresses.Term(route.Kind, route.Slug)
                    : TermAddresses.Page(route.Kind, route.Slug, page)
            );

        var cards = await CardsAsync(listing.Items.Paths, ct).ConfigureAwait(false);
        var model = new PostListModel(
            listing.Title,
            cards,
            target.Page,
            pageCount,
            target.Page > 1 ? Relative(Address(target.Page - 1)) : null,
            target.Page < pageCount ? Relative(Address(target.Page + 1)) : null
        );
        return (listing.Title, false, Slot(typeof(PostList), model));
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content)> TermOverviewAsync(
        TermOverviewTarget target,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var kind = target.Route.Kind;
        var terms = await index.GetTermsAsync(kind, ct).ConfigureAwait(false);
        var title = kind == TermKind.Tag ? "Tags" : "Categories";
        var model = new TermOverviewModel(
            title,
            kind,
            [
                .. terms.Select(t => new TermItem(
                    t.Name,
                    Relative(AddressEncoder.Path(TermAddresses.Term(kind, t.Slug))),
                    t.Count
                )),
            ]
        );
        return (title, false, Slot(typeof(TermOverview), model));
    }

    private async ValueTask<(NavigationModel Header, NavigationModel Footer, NavigationModel Sidebar)> MenusAsync(
        SiteConfiguration site,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        List<NavigationItem> header = [];
        List<NavigationItem> footer = [];
        List<NavigationItem> sidebar = [];
        foreach (var collection in site.Collections.Where(c => c.Listed != ListingPlaces.None))
        {
            var entry = await EntryAsync(collection, ct).ConfigureAwait(false);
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
    private async ValueTask<NavigationItem?> EntryAsync(CollectionDefinition collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var address = await index.GetOverviewAddressAsync(collection.Name, ct).ConfigureAwait(false);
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

    private static RenderFragment Slot(Type slot, ForgeModel model) =>
        builder =>
        {
            builder.OpenComponent<ForgeTemplate>(0);
            builder.AddAttribute(1, nameof(ForgeTemplate.Slot), slot);
            builder.AddAttribute(2, nameof(ForgeTemplate.Model), model);
            builder.CloseComponent();
        };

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
