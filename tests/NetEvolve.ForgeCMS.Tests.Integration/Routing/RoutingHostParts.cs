namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Contracts.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Routing.Theme;

/// <summary>The in-memory pieces of a test host, built from the seed pages.</summary>
internal sealed class RoutingHostParts
{
    private CountingContentStore? _countingStore;
    private CountingRouteIndex? _countingIndex;

    internal RoutingHostParts(IReadOnlyList<CollectionDefinition> collections, IReadOnlyList<SeedPage> pages)
    {
        Counter = new RenderCounter();
        Logs = new LogCapture();
        Configuration = new FixedConfiguration(
            new SiteConfiguration("Synthetic Site", new Uri("https://example.test/"), collections, null, "en-US")
        );
        Store = new InMemoryContentStore(
            collections.Where(c => c.UrlPattern.Value.Contains("{slug}", StringComparison.Ordinal)).Select(c => c.Name)
        );
        Index = new InMemoryContentRouteIndex(
            collections.Select(c => new RouteSeedSource(c.Name, c.Folder, c.UrlPattern.Value)),
            pages.Select(p => new RouteSeedFile(p.Path, FrontMatter(p), p.Body))
        );
        Items =
        [
            .. pages
                .Where(p =>
                    p.Path.EndsWith(".md", StringComparison.Ordinal)
                    && !p.Path.EndsWith("_index.md", StringComparison.Ordinal)
                    // The files of the folder authors are profiles; the store holds content.
                    && !p.Path.StartsWith("authors/", StringComparison.Ordinal)
                )
                .Select(p => new ContentItem
                {
                    Id = new ContentId(Guid.Parse((string)FrontMatter(p)["id"]!)),
                    Collection = collections
                        .First(c => p.Path.StartsWith(c.Folder + "/", StringComparison.Ordinal))
                        .Name,
                    Path = new ContentPath(p.Path),
                    Title = p.Title,
                    Date = p.Date,
                    Draft = p.FrontMatter?.GetValueOrDefault("draft") is true,
                    Body = p.Body,
                    Metadata = FrontMatter(p),
                }),
        ];
    }

    internal RenderCounter Counter { get; }

    internal LogCapture Logs { get; }

    internal FixedConfiguration Configuration { get; }

    internal InMemoryContentStore Store { get; }

    internal InMemoryContentRouteIndex Index { get; }

    internal CountingContentStore CountingStore => _countingStore ??= new CountingContentStore(Store);

    internal CountingRouteIndex CountingIndex => _countingIndex ??= new CountingRouteIndex(Index);

    internal IReadOnlyList<ContentItem> Items { get; }

    // The id is derived from the path so that the index and the store agree on it.
    internal static Dictionary<string, object?> FrontMatter(SeedPage page)
    {
        var meta = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["title"] = page.Title,
            ["id"] = new Guid(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(page.Path))[..16]
            ).ToString(),
        };
        if (page.Date is { } date)
        {
            // The index sorts the overview by the date of the item, as the store does.
            meta["date"] = date.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        }

        foreach (var (key, value) in page.FrontMatter ?? new Dictionary<string, object?>())
        {
            meta[key] = value;
        }

        return meta;
    }
}
