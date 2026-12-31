namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Documents;
using NetEvolve.ForgeCMS.Localization;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Search;

/// <summary>
/// Turns a request path into a decision. The lookup rules live in <see cref="IContentRouteIndex"/>; this class only
/// validates the path, handles the trailing slash, redirects and the page of an overview, and never trusts a route
/// without checking it again.
/// </summary>
internal sealed partial class RouteResolver(
    IContentRouteIndex index,
    ISiteConfigurationProvider configuration,
    ReservedPathPolicy reserved,
    DocumentRegistry documents,
    LanguageFallback languages,
    SearchSettings search,
    ILogger<RouteResolver> logger
)
{
    internal async ValueTask<RouteDecision> ResolveAsync(string path, IQueryCollection query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!RequestPaths.IsAcceptable(path) || reserved.IsReserved(path))
        {
            return Rejected.Instance;
        }

        // The index owns the canonical form and answers the other form with a redirect. Only when it knows the path
        // not at all, slashes at the end are cut (several slashes, a paging address) and the rest is looked up once.
        var address = path;
        var resolution = await index.ResolveAsync(address, ct).ConfigureAwait(false);
        if (resolution is RouteNotFound && await TermPagedAsync(path, query, ct).ConfigureAwait(false) is { } termPage)
        {
            return termPage;
        }

        var trailing = false;
        if (resolution is RouteNotFound && path.Length > 1 && path[^1] == '/')
        {
            trailing = true;
            address = path.TrimEnd('/');
            resolution = await index.ResolveAsync(address, ct).ConfigureAwait(false);
        }

        // Real content wins. Only for the exact registered address, and only when nothing published lives there (a draft
        // does not count for the public), the document is served.
        Serve? fallback = null;
        if (!trailing && documents.Find(path) is { } document)
        {
            if (DocumentRegistry.IsFree(resolution))
            {
                // A draft may hide the document from a visitor who may preview exactly that draft; everybody else gets the document.
                fallback = new Serve(new DocumentTarget(document));
                if (resolution is RouteNotFound)
                {
                    return fallback;
                }
            }
            else
            {
                var file = LogText.Clean(Describe(resolution));
                if (documents.FirstShadow(path, file))
                {
                    if (document.Plugin is null)
                    {
                        LogShadowed(logger, LogText.Clean(path), file);
                    }
                    else
                    {
                        LogShadowedPlugin(logger, LogText.Clean(path), file, LogText.Clean(document.Plugin));
                    }
                }
            }
        }
        // The search page: real content wins, then a registered document; only an address nothing else holds is the search.
        else if (!trailing && search.IsAvailable && string.Equals(path, search.Address, StringComparison.Ordinal))
        {
            if (DocumentRegistry.IsFree(resolution))
            {
                if (SearchRequestParser.Parse(query) is { } target)
                {
                    fallback = new Serve(target with { Language = LanguageOf(configuration.Current.Language) });
                }
                else if (resolution is RouteNotFound)
                {
                    return Missing.Instance;
                }
            }
            else
            {
                var file = LogText.Clean(Describe(resolution));
                if (search.FirstShadow(file))
                {
                    LogSearchShadowed(logger, LogText.Clean(path), file);
                }
            }
        }

        if (fallback is not null && resolution is RouteNotFound)
        {
            return fallback;
        }

        var decision = resolution switch
        {
            PageRoute { IsDraft: false } page => new Serve(
                new ContentTarget(page, address == "/") { Language = LanguageOf(page.Language), ViewAddress = address }
            ),
            SectionOverviewRoute overview => Overview(overview, address, query),
            TermRoute term => new Serve(
                new TermTarget(term, 1) { Language = LanguageOf(term.Language), ViewAddress = address }
            ),
            TermOverviewRoute termOverview => new Serve(
                new TermOverviewTarget(termOverview)
                {
                    Language = LanguageOf(termOverview.Language),
                    ViewAddress = address,
                }
            ),
            AuthorRoute author => new Serve(
                new AuthorTarget(author, 1) { Language = LanguageOf(author.Language), ViewAddress = address }
            ),
            AuthorOverviewRoute authorOverview => new Serve(
                new AuthorOverviewTarget(authorOverview)
                {
                    Language = LanguageOf(authorOverview.Language),
                    ViewAddress = address,
                }
            ),
            PageRoute { IsDraft: true } page => new Draft(
                new Serve(
                    new ContentTarget(page, address == "/") { IsPreview = true, Language = LanguageOf(page.Language) }
                ),
                page.Path
            ),
            PageAssetRoute { IsDraft: false } file when !trailing => new ServeAsset(file.Path),
            PageAssetRoute { IsDraft: true } file when !trailing => new Draft(
                new ServeAsset(file.Path),
                Draft.PageBeside(file.Path)
            ),
            RouteRedirect { IsDraft: false } redirect => Redirect(redirect, address, query),
            RouteRedirect { IsDraft: true } redirect => Hidden(Redirect(redirect, address, query), redirect),
            RouteNotFound => await PagedAsync(address, query, ct).ConfigureAwait(false),
            // Drafts and drafted files look like unknown addresses.
            _ => Missing.Instance,
        };

        // Where the language of the prefix has nothing for a visitor (no content, or a draft, which counts as none), the
        // default language fills in, or nothing does; the permitted request that may see a draft still sees it.
        if (
            decision is Missing or Draft { Otherwise: null }
            && LanguageAddresses.PrefixedLanguage(configuration.Current, path) is { } language
        )
        {
            var visitor = await languages.ResolveAsync(language, path, query, ct).ConfigureAwait(false);
            if (decision is Draft hidden)
            {
                decision = visitor is Missing ? hidden : hidden with { Otherwise = visitor };
            }
            else
            {
                return visitor;
            }
        }

        // A redirect already names the final address; a served page found only after cutting slashes moves to that address.
        if (fallback is not null)
        {
            return decision switch
            {
                Draft draft => draft with { Otherwise = fallback },
                _ => fallback,
            };
        }

        var moved = trailing ? new Moved(AddressEncoder.Path(address) + AddressEncoder.Query(query)) : null;
        return decision switch
        {
            Serve when moved is not null => moved,
            Draft { Inner: Serve } draft when moved is not null => draft with { Inner = moved },
            _ => decision,
        };
    }

    /// <summary>Names the file or target that holds an address, for the warning that it hides a document.</summary>
    internal static string Describe(RouteResolution resolution) =>
        resolution switch
        {
            PageRoute page => page.Path.Value,
            PageAssetRoute file => file.Path.Value,
            RouteRedirect redirect => "an alias of " + redirect.Target,
            SectionOverviewRoute overview => "the overview of the collection " + overview.Collection,
            TermRoute term => $"the page of the {TermAddresses.Word(term.Kind)} entry '{term.Title}'",
            TermOverviewRoute termOverview => $"the overview of the {TermAddresses.Word(termOverview.Kind)}",
            AuthorRoute author => $"the page of the author '{author.Name}'",
            AuthorOverviewRoute => "the overview of the authors",
            _ => "other content",
        };

    // A draft only reveals itself to a permitted request; a rejected redirect stays plainly not found. The redirect belongs
    // to the item its target resolves to; the gate looks that up, and only for a request that may ask at all.
    private static RouteDecision Hidden(RouteDecision decision, RouteRedirect redirect) =>
        decision is Missing ? decision : new Draft(decision, null, redirect.Target);

    private RouteDecision Overview(SectionOverviewRoute overview, string address, IQueryCollection query)
    {
        var collection = Find(overview.Collection);
        var page = 1;
        if (
            collection is { PagingStyle: PagingStyle.Query }
            && query.TryGetValue(PagingAddresses.QueryParameter, out var values)
        )
        {
            if (
                values.Count != 1
                || !PageNumber.TryParse(values[0], out page)
                || !PageNumber.FitsOffset(page, collection.PageSize)
            )
            {
                return Missing.Instance;
            }

            if (page == 1)
            {
                return new Moved(
                    AddressEncoder.Path(address) + AddressEncoder.Query(query, PagingAddresses.QueryParameter)
                );
            }
        }

        return new Serve(
            new OverviewTarget(overview, address, page, address == "/")
            {
                Language = LanguageOf(overview.Language),
                ViewAddress = address,
            }
        );
    }

    // The target is checked again: a path on this site with at most one trailing slash that is no reserved path and
    // not the address itself. That the target is final (no second redirect) is guaranteed by the index.
    private RouteDecision Redirect(RouteRedirect redirect, string address, IQueryCollection query)
    {
        var target = redirect.Target;
        if (
            !RequestPaths.IsAcceptable(target)
            || target.EndsWith("//", StringComparison.Ordinal)
            || reserved.IsReserved(target)
            || target == address
        )
        {
            LogRejectedRedirect(logger, LogText.Clean(address), LogText.Clean(target));
            return Missing.Instance;
        }

        return new Moved(AddressEncoder.Path(target) + AddressEncoder.Query(query));
    }

    // The address may be a follow-up page of an overview in path style, for example /posts/page/2. A real content item at
    // such an address has already won in the index.
    private async ValueTask<RouteDecision> PagedAsync(string address, IQueryCollection query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var numberAt = address.LastIndexOf('/', StringComparison.Ordinal);
        var segmentAt = numberAt < 1 ? -1 : address.LastIndexOf('/', numberAt - 1, StringComparison.Ordinal);
        if (segmentAt < 0 || !PageNumber.TryParse(address[(numberAt + 1)..], out var page))
        {
            return Missing.Instance;
        }

        var segment = address[(segmentAt + 1)..numberAt];
        // An overview is a folder: its address ends with a slash.
        var baseAddress = segmentAt == 0 ? "/" : address[..segmentAt] + "/";
        if (
            await index.ResolveAsync(baseAddress, ct).ConfigureAwait(false) is not SectionOverviewRoute overview
            || Find(overview.Collection) is not { PagingStyle: PagingStyle.Path } collection
            || collection.PagingSegment != segment
            || !PageNumber.FitsOffset(page, collection.PageSize)
        )
        {
            return Missing.Instance;
        }

        return page == 1
            ? new Moved(AddressEncoder.Path(baseAddress) + AddressEncoder.Query(query))
            : new Serve(
                new OverviewTarget(overview, baseAddress, page, baseAddress == "/")
                {
                    Language = LanguageOf(overview.Language),
                    ViewAddress = baseAddress,
                }
            );
    }

    // A following page of a term page or an author page, /tags/dotnet/page/2/. Unlike the pages of an overview its canonical form ends with
    // a slash; the form without it moves there. Null when the address has not this shape or its base is no term page, so
    // that the generic rules answer (a draft-only term is then not found, exactly like an unknown one).
    private async ValueTask<RouteDecision?> TermPagedAsync(string path, IQueryCollection query, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var hasSlash = path.Length > 1 && path[^1] == '/';
        var plain = hasSlash ? path[..^1] : path;
        var numberAt = plain.LastIndexOf('/', StringComparison.Ordinal);
        var segmentAt = numberAt < 1 ? -1 : plain.LastIndexOf('/', numberAt - 1, StringComparison.Ordinal);
        if (
            segmentAt < 1
            || plain[(segmentAt + 1)..numberAt] != TermAddresses.PagingSegment
            || !PageNumber.TryParse(plain[(numberAt + 1)..], out var page)
        )
        {
            return null;
        }

        var baseAddress = plain[..(segmentAt + 1)];
        var found = await index.ResolveAsync(baseAddress, ct).ConfigureAwait(false);
        if (found is not (TermRoute or AuthorRoute))
        {
            return null;
        }

        if (page == 1)
        {
            return new Moved(AddressEncoder.Path(baseAddress) + AddressEncoder.Query(query));
        }

        if (!PageNumber.FitsOffset(page, CollectionDefinition.MaxPageSize))
        {
            return Missing.Instance;
        }

        return hasSlash
            ? new Serve(
                found is TermRoute term
                    ? new TermTarget(term, page) { Language = LanguageOf(term.Language), ViewAddress = baseAddress }
                    : new AuthorTarget((AuthorRoute)found, page)
                    {
                        Language = LanguageOf(((AuthorRoute)found).Language),
                        ViewAddress = baseAddress,
                    }
            )
            : new Moved(
                AddressEncoder.Path($"{baseAddress}{TermAddresses.PagingSegment}/{page}/") + AddressEncoder.Query(query)
            );
    }

    // The configured tag of the language of a route on a site with several languages, otherwise null: only on such a site the
    // language is part of the page identity (cache keys, stored files), so a single-language site stays as it was.
    private string? LanguageOf(string? tag) =>
        configuration.Current is { IsMultilingual: true } site ? LanguageAddresses.TagOf(site, tag) : null;

    private CollectionDefinition? Find(string name) =>
        configuration.Current.Collections.FirstOrDefault(c => c.Name == name);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Content at '{Address}' ({File}) hides the document registered for this address; serving the content."
    )]
    private static partial void LogShadowed(ILogger logger, string address, string file);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Content at '{Address}' ({File}) hides the document of the plugin '{Plugin}' registered for this address; serving the content."
    )]
    private static partial void LogShadowedPlugin(ILogger logger, string address, string file, string plugin);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Content at '{Address}' ({File}) hides the search page registered for this address; serving the content."
    )]
    private static partial void LogSearchShadowed(ILogger logger, string address, string file);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The route index redirects '{Address}' to '{Target}', which is not a valid site address; answering 404."
    )]
    private static partial void LogRejectedRedirect(ILogger logger, string address, string target);
}
