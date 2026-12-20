namespace NetEvolve.ForgeCMS.Rendering;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Feeds;
using NetEvolve.ForgeCMS.Routing;

/// <summary>The head part of the page model builder: the facts every target knows and the rules that turn them into <see cref="HeadModel"/>.</summary>
internal sealed partial class PageModelBuilder
{
    private const string FeedAddress = "/feed.xml";
    private const string RssAddress = "/rss.xml";

    // Ancestors of a page in the trail: the home entry and the page itself make up the rest of the ten items.
    private const int MaxAncestors = HeadText.MaxCrumbs - 2;

    private async ValueTask<HeadModel> HeadAsync(
        SiteConfiguration site,
        string? language,
        string contentLanguage,
        string? title,
        HeadFacts facts,
        HeadModel links,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var siteName = HeadText.Clean(site.Title, HeadText.MaxTitleLength) ?? "Site";
        var pageTitle = HeadText.Clean(title, HeadText.MaxTitleLength) ?? siteName;
        return links with
        {
            Title = pageTitle,
            SiteName = siteName,
            Language = contentLanguage,
            Kind = facts.Kind,
            Term = facts.Term,
            Url = facts.Url,
            Image = HeadText.Image(site, facts.Image),
            Description = HeadText.Clean(facts.Description as string, HeadText.MaxDescriptionLength)
                ?? HeadText.Clean(facts.Summary as string, HeadText.MaxDescriptionLength),
            Published = facts.Published,
            Modified = facts.Modified,
            IsDraft = facts.IsDraft,
            Authors = [.. facts.Authors.Select(a => HeadText.Clean(a, AuthorMap.MaxNameLength)).OfType<string>()],
            Breadcrumbs = Trail(site, language, siteName, pageTitle, facts),
            Feeds = facts.Url is null ? [] : await FeedsAsync(site, siteName, ct).ConfigureAwait(false),
        };
    }

    private static List<NavigationItem> Trail(
        SiteConfiguration site,
        string? language,
        string siteName,
        string pageTitle,
        HeadFacts facts
    )
    {
        if (facts.Trail is null || Absolute(site, InLanguage(site, language, "/")) is not { } home)
        {
            return [];
        }

        List<NavigationItem> crumbs = [new(siteName, home)];
        for (var i = 0; i < facts.Trail.Count && crumbs.Count < HeadText.MaxCrumbs; i++)
        {
            // The last entry is the page itself: it always has a title.
            var name = HeadText.Clean(facts.Trail[i].Title, HeadText.MaxTitleLength);
            if (name is not null || i == facts.Trail.Count - 1)
            {
                crumbs.Add(new NavigationItem(name ?? pageTitle, facts.Trail[i].Url));
            }
        }

        return crumbs;
    }

    // The two site-wide feeds, unless real content holds the address (it wins over a generated document).
    private async ValueTask<List<FeedLink>> FeedsAsync(SiteConfiguration site, string siteName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<FeedLink> feeds = [];
        foreach (var (address, format) in new[] { (FeedAddress, FeedFormat.Atom), (RssAddress, FeedFormat.Rss) })
        {
            if (
                AbsoluteOrNull(site, address) is { } url
                && DocumentRegistry.IsFree(await index.ResolveAsync(address, ct).ConfigureAwait(false))
            )
            {
                feeds.Add(new FeedLink(siteName, url, format));
            }
        }

        return feeds;
    }

    // The overviews above a page: the collection overview, then every folder of the address of the page that is a section
    // overview. Only section overviews count: their title comes from a section file, whose change clears the page cache of
    // every page below it (PageCacheKeys.SectionFiles).
    private async ValueTask<List<NavigationItem>> AncestorsAsync(
        SiteConfiguration site,
        string? language,
        string collection,
        string served,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var home = InLanguage(site, language, "/");
        var self = served.Length > 1 ? served.TrimEnd('/') : served;
        var candidates = new List<string>();
        var root = language is null
            ? await index.GetOverviewAddressAsync(collection, ct).ConfigureAwait(false)
            : await index.GetLocalizedOverviewAddressAsync(collection, language, ct).ConfigureAwait(false);
        if (root is not null)
        {
            candidates.Add(root);
        }

        var segments = self.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var depth = 1; depth < segments.Length; depth++)
        {
            candidates.Add("/" + string.Join('/', segments.Take(depth)) + "/");
        }

        List<NavigationItem> found = [];
        foreach (var candidate in candidates.Distinct(StringComparer.Ordinal))
        {
            if (found.Count >= MaxAncestors)
            {
                break;
            }

            if (candidate == home || candidate.TrimEnd('/') == self || AbsoluteOrNull(site, candidate) is not { } url)
            {
                continue;
            }

            if (await index.ResolveAsync(candidate, ct).ConfigureAwait(false) is SectionOverviewRoute overview)
            {
                found.Add(new NavigationItem(overview.Title, url));
            }
        }

        return found;
    }

    private static Uri? AbsoluteOrNull(SiteConfiguration site, string address) =>
        FeedAddresses.Absolute(site, address) is { } text ? new Uri(text, UriKind.Absolute) : null;

    // The address of page n of a listing, as the links of the listing are built: a path segment or the query parameter.
    private static Uri? PagedUrl(SiteConfiguration site, PagingStyle style, string segment, string address, int page)
    {
        if (page == 1)
        {
            return AbsoluteOrNull(site, address);
        }

        return style == PagingStyle.Query
            ? AbsoluteOrNull(site, address) is { } first
                ? new Uri($"{first.AbsoluteUri}?{PagingAddresses.QueryParameter}={page}", UriKind.Absolute)
                : null
            : AbsoluteOrNull(site, $"{address.TrimEnd('/')}/{segment}/{page}");
    }

    private static IReadOnlyList<NavigationItem>? Crumbs(params (string Title, Uri? Url)[] items) =>
        items.All(i => i.Url is not null) ? [.. items.Select(i => new NavigationItem(i.Title, i.Url!))] : null;
}
