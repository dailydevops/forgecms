namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Assets;
using NetEvolve.ForgeCMS.Preview;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>
/// Turns a request path into a decision. The lookup rules live in <see cref="IContentRouteIndex"/>; this class only
/// validates the path, handles the trailing slash, redirects and the page of an overview, and never trusts a route
/// without checking it again.
/// </summary>
internal sealed partial class RouteResolver(
    IContentRouteIndex index,
    ISiteConfigurationProvider configuration,
    ReservedPathPolicy reserved,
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

        var trailing = path.Length > 1 && path[^1] == '/';
        var address = trailing ? path.TrimEnd('/') : path;
        var resolution = await index.ResolveAsync(address, ct).ConfigureAwait(false);
        var decision = resolution switch
        {
            PageRoute { IsDraft: false } page => new Serve(new ContentTarget(page, address == "/")),
            SectionOverviewRoute overview => Overview(overview, address, query),
            PageRoute { IsDraft: true } page => new Draft(
                new Serve(new ContentTarget(page, address == "/") { IsPreview = true })
            ),
            PageAssetRoute { IsDraft: false } file when !trailing => new ServeAsset(file.Path),
            PageAssetRoute { IsDraft: true } file when !trailing => new Draft(new ServeAsset(file.Path)),
            RouteRedirect { IsDraft: false } redirect => Redirect(redirect, address, query),
            RouteRedirect { IsDraft: true } redirect => Hidden(Redirect(redirect, address, query)),
            RouteNotFound => await PagedAsync(address, query, ct).ConfigureAwait(false),
            // Drafts and drafted files look like unknown addresses.
            _ => Missing.Instance,
        };

        // A redirect already names the final address; a served page at a trailing-slash address moves to the plain one.
        var moved = trailing ? new Moved(AddressEncoder.Path(address) + AddressEncoder.Query(query)) : null;
        return decision switch
        {
            Serve when moved is not null => moved,
            Draft { Inner: Serve } when moved is not null => new Draft(moved),
            _ => decision,
        };
    }

    // A draft only reveals itself to a permitted request; a rejected redirect stays plainly not found.
    private static RouteDecision Hidden(RouteDecision decision) => decision is Missing ? decision : new Draft(decision);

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

        return new Serve(new OverviewTarget(overview, address, page, address == "/"));
    }

    private RouteDecision Redirect(RouteRedirect redirect, string address, IQueryCollection query)
    {
        var target = redirect.Target;
        if (
            !RequestPaths.IsAcceptable(target)
            || (target.Length > 1 && target[^1] == '/')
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
        var baseAddress = segmentAt == 0 ? "/" : address[..segmentAt];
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
            : new Serve(new OverviewTarget(overview, baseAddress, page, baseAddress == "/"));
    }

    private CollectionDefinition? Find(string name) =>
        configuration.Current.Collections.FirstOrDefault(c => c.Name == name);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The route index redirects '{Address}' to '{Target}', which is not a valid site address; answering 404."
    )]
    private static partial void LogRejectedRedirect(ILogger logger, string address, string target);
}
