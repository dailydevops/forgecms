namespace NetEvolve.ForgeCMS.Rendering;

using Microsoft.AspNetCore.Components;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Routing;
using NetEvolve.ForgeCMS.Taxonomy;

/// <summary>The author part of the page model builder: author pages, the overview and the authors of a post.</summary>
internal sealed partial class PageModelBuilder
{
    // The authors of a post that have a page: the index decides, so an unknown identifier, a draft profile and a profile
    // whose address real content owns give no entry. Identifiers are read with the same rules as indexing (AuthorMap).
    private async ValueTask<List<AuthorProfile>> AuthorsOfAsync(
        ContentItem item,
        SiteConfiguration site,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var ids = AuthorMap.Identifiers(item.Metadata);
        var profiles = new List<AuthorProfile>();
        if (ids.Count == 0)
        {
            return profiles;
        }

        var known = language is null
            ? await index.GetAuthorsAsync(ct).ConfigureAwait(false)
            : await index.GetLocalizedAuthorsAsync(language, ct).ConfigureAwait(false);
        foreach (var id in ids)
        {
            if (known.FirstOrDefault(a => a.Id == id) is { } author && Profile(author, site, language) is { } profile)
            {
                profiles.Add(profile);
            }
        }

        return profiles;
    }

    // The index hands out checked data; a profile it should not have made is left out rather than failing the page.
    private static AuthorProfile? Profile(AuthorSummary author, SiteConfiguration site, string? language)
    {
        try
        {
            return new AuthorProfile(
                author.Name,
                Relative(AddressEncoder.Path(InLanguage(site, language, AuthorAddresses.Author(author.Id)))),
                author.Bio,
                author.Avatar,
                author.Links
            );
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content, HeadFacts Head)> AuthorPageAsync(
        AuthorTarget target,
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
                ? await index.GetAuthorItemsAsync(route.Id, target.Page, pageSize, ct).ConfigureAwait(false)
                : await index
                    .GetLocalizedAuthorItemsAsync(language, route.Id, target.Page, pageSize, ct)
                    .ConfigureAwait(false)
        ) ?? throw new ContentNotFoundException("The author has no page.");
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
                    page == 1 ? AuthorAddresses.Author(route.Id) : AuthorAddresses.Page(route.Id, page)
                )
            );

        var profile = Profile(listing.Author, site, language)
            ?? throw new ContentNotFoundException("The author has no usable profile.");
        var cards = await CardsAsync(listing.Items.Paths, ct).ConfigureAwait(false);
        var model = new AuthorPageModel(
            profile,
            new PostListModel(
                listing.Author.Name,
                cards,
                target.Page,
                pageCount,
                target.Page > 1 ? Relative(Address(target.Page - 1)) : null,
                target.Page < pageCount ? Relative(Address(target.Page + 1)) : null
            )
        );
        var authorUrl = AbsoluteOrNull(site, InLanguage(site, language, AuthorAddresses.Author(route.Id)));
        return (
            listing.Author.Name,
            false,
            Slot(typeof(AuthorPage), model),
            new HeadFacts(HeadPageKind.Author)
            {
                Url =
                    target.Page == 1
                        ? authorUrl
                        : AbsoluteOrNull(site, InLanguage(site, language, AuthorAddresses.Page(route.Id, target.Page))),
                Trail = Crumbs(
                    ("Authors", AbsoluteOrNull(site, InLanguage(site, language, AuthorAddresses.Overview))),
                    (listing.Author.Name, authorUrl)
                ),
                Image = listing.Author.Avatar?.OriginalString,
            }
        );
    }

    private async ValueTask<(string? Title, bool IsStart, RenderFragment Content, HeadFacts Head)> AuthorOverviewAsync(
        SiteConfiguration site,
        string? language,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var authors = language is null
            ? await index.GetAuthorsAsync(ct).ConfigureAwait(false)
            : await index.GetLocalizedAuthorsAsync(language, ct).ConfigureAwait(false);
        List<(string Name, Uri Url, int Count)> items =
        [
            .. authors.Select(a =>
                (
                    a.Name,
                    Relative(AddressEncoder.Path(InLanguage(site, language, AuthorAddresses.Author(a.Id)))),
                    a.Count
                )
            ),
        ];
        RenderFragment content = builder =>
        {
            builder.OpenComponent<AuthorOverviewList>(0);
            builder.AddAttribute(1, nameof(AuthorOverviewList.Items), (IReadOnlyList<(string, Uri, int)>)items);
            builder.CloseComponent();
        };
        var overviewUrl = AbsoluteOrNull(site, InLanguage(site, language, AuthorAddresses.Overview));
        return (
            "Authors",
            false,
            content,
            new HeadFacts(HeadPageKind.AuthorOverview) { Url = overviewUrl, Trail = Crumbs(("Authors", overviewUrl)) }
        );
    }
}
