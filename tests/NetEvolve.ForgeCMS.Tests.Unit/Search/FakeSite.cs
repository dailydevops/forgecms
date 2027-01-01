namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using System.Reflection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;

/// <summary>A route index and a content store over a dictionary; only the members the search uses are implemented.</summary>
public class FakeSite : DispatchProxy
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, FakeItem> _items = new(StringComparer.Ordinal);

    internal string? StartPage { get; set; }

    internal int Listings { get; private set; }

    internal Func<CancellationToken, Task>? BeforeListing { get; set; }

    internal bool FailListing { get; set; }

    internal static (IContentRouteIndex Routes, FakeSite Site) Create()
    {
        var proxy = Create<IContentRouteIndex, FakeSite>();
        return (proxy, (FakeSite)(object)proxy);
    }

    internal FakeItem Put(FakeItem item)
    {
        lock (_gate)
        {
            _items[item.Path] = item;
            _view = null;
        }

        return item;
    }

    internal void Delete(string path)
    {
        lock (_gate)
        {
            _ = _items.Remove(path);
            _view = null;
        }
    }

    // For a change of a field of an item that is already there.
    internal void Touch()
    {
        lock (_gate)
        {
            _view = null;
        }
    }

    internal FakeItem? Find(string path)
    {
        lock (_gate)
        {
            return _items.GetValueOrDefault(path);
        }
    }

    internal IContentStore Store => new FakeStore(this);

    // Sorted lists per collection and the address map, rebuilt after a change (the 50,000 item test needs this).
    private sealed record View(Dictionary<string, List<ContentPath>> Listed, Dictionary<string, FakeItem> ByAddress);

    private View? _view;

    private View Current()
    {
        lock (_gate)
        {
            if (_view is { } view)
            {
                return view;
            }

            var ordered = _items.Values.OrderBy(i => i.Path, StringComparer.Ordinal).ToList();
            var byAddress = new Dictionary<string, FakeItem>(StringComparer.Ordinal);
            foreach (var item in ordered)
            {
                _ = byAddress.TryAdd(item.Address, item);
            }

            _view = new View(
                ordered
                    .Where(i => !i.Draft && !i.Hidden && byAddress[i.Address] == i) // a lost claim is not listed
                    .GroupBy(i => i.Collection)
                    .ToDictionary(g => g.Key, g => g.Select(i => new ContentPath(i.Path)).ToList()),
                byAddress
            );
            return _view;
        }
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        ArgumentNullException.ThrowIfNull(args);
        switch (targetMethod.Name)
        {
            case nameof(IContentRouteIndex.GetAddressAsync):
            {
                var item = Find(((ContentPath)args[0]!).Value);
                return new ValueTask<ContentAddress?>(
                    item is null ? null : new ContentAddress(item.Address, item.Draft || item.Hidden)
                );
            }

            case nameof(IContentRouteIndex.ResolveAsync):
            {
                var address = (string)args[0]!;
                var item =
                    address == "/" && StartPage is { } start
                        ? Find(start)
                        : Current().ByAddress.GetValueOrDefault(address);
                RouteResolution result = item is null
                    ? RouteNotFound.Instance
                    : new PageRoute(
                        new ContentPath(item.Path),
                        ContentId.New(),
                        item.Collection,
                        new Dictionary<string, object?>(),
                        item.Draft || item.Hidden,
                        null
                    )
                    {
                        Language = item.Language,
                    };
                return new ValueTask<RouteResolution>(result);
            }

            case nameof(IContentRouteIndex.GetListedItemsAsync):
                return new ValueTask<ListedItems>(
                    ListAsync((string)args[0]!, (int)args[3]!, (int)args[4]!, (CancellationToken)args[5]!)
                );
            default:
                throw new NotSupportedException(targetMethod.Name);
        }
    }

    private async Task<ListedItems> ListAsync(string collection, int page, int size, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Listings++;
        if (BeforeListing is { } before)
        {
            await before(ct);
        }

        if (FailListing)
        {
            throw new InvalidOperationException("listing failed");
        }

        var all = Current().Listed.GetValueOrDefault(collection) ?? [];
        return new ListedItems([.. all.Skip((page - 1) * size).Take(size)], all.Count);
    }

    private sealed class FakeStore(FakeSite site) : IContentStore
    {
        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var item = site.Find(path.Value);
            if (item is null)
            {
                return new((ContentItem?)null);
            }

            if (item.Broken)
            {
                throw new IOException("unreadable");
            }

            return new(
                new ContentItem
                {
                    Id = ContentId.New(),
                    Collection = item.Collection,
                    Path = path,
                    Title = item.Title,
                    Body = item.Body,
                    Draft = item.Draft,
                    Date = new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero),
                    Metadata = new Dictionary<string, object?> { ["tags"] = item.Tags.Cast<object?>().ToList() },
                }
            );
        }

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            throw new NotSupportedException();

        public ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        ) => throw new NotSupportedException();

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
