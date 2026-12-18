namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Counts the calls of an <see cref="IContentRouteIndex"/> and can replace what it resolves.</summary>
internal sealed class CountingRouteIndex(IContentRouteIndex inner) : IContentRouteIndex
{
    private readonly Dictionary<string, RouteResolution> _overrides = new(StringComparer.Ordinal);
    private int _calls;

    internal int Calls => Volatile.Read(ref _calls);

    /// <summary>Gets or sets a function that changes what <see cref="GetListedItemsAsync"/> answers, for races the in-memory index never produces.</summary>
    internal Func<ListedItems, ListedItems>? ChangeListed { get; set; }

    /// <summary>Makes the index answer a path with a fixed result, for results the in-memory index never produces.</summary>
    internal void Override(string path, RouteResolution resolution) => _overrides[path] = resolution;

    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _calls);
        return _overrides.TryGetValue(requestPath, out var fixedResult)
            ? ValueTask.FromResult(fixedResult)
            : inner.ResolveAsync(requestPath, ct);
    }

    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _calls);
        return inner.GetAddressAsync(path, ct);
    }

    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Interlocked.Increment(ref _calls);
        return inner.GetOverviewAddressAsync(collection, ct);
    }

    public async ValueTask<ListedItems> GetListedItemsAsync(
        string collection,
        ContentPath? folder,
        ContentSort? sort,
        int page,
        int pageSize,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var listed = await inner.GetListedItemsAsync(collection, folder, sort, page, pageSize, ct);
        return ChangeListed?.Invoke(listed) ?? listed;
    }

    public ValueTask<PermalinkValidation> ValidatePermalinkAsync(
        ContentPath path,
        string permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return inner.ValidatePermalinkAsync(path, permalink, ct);
    }

    public ValueTask<string?> GetProspectiveAddressAsync(ContentPath path, string? permalink, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetProspectiveAddressAsync(path, permalink, ct);
    }

    public ValueTask<IReadOnlyList<AddressCollision>> GetProspectiveCollisionsAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetProspectiveCollisionsAsync(path, permalink, ct);
    }

    public ValueTask<IReadOnlyList<UnmovedFile>> GetProspectiveUnmovedFilesAsync(
        ContentPath path,
        string? permalink,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetProspectiveUnmovedFilesAsync(path, permalink, ct);
    }

    public ValueTask<IReadOnlyList<AliasRoute>> GetAliasesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetAliasesAsync(ct);
    }
}
