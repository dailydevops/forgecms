namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Plugins.Dashboard;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;

internal sealed class RecordingMetricsStore : IMetricsStore
{
    public List<MetricsQuery> Queries { get; } = [];

    public MetricsReport Report { get; set; } = new([], false);

    public bool Fail { get; set; }

    public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The dashboard must never write.");

    public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken)
    {
        Queries.Add(query);
        return Fail ? throw new InvalidOperationException("secret-store-detail") : ValueTask.FromResult(Report);
    }
}

internal sealed class RecordingContentStore(bool fail = false) : IContentStore
{
    public InMemoryContentStore Inner { get; } = new();

    public List<ContentQuery> Queries { get; } = [];

    public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) => Inner.GetAsync(path, ct);

    public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct)
    {
        Queries.Add(query);
        return fail ? throw new InvalidOperationException("secret-content-detail") : Inner.QueryAsync(query, ct);
    }

    public ValueTask<ContentItem> SaveAsync(ContentItem item, ContentVersion? expectedVersion, CancellationToken ct) =>
        throw new InvalidOperationException("The dashboard must never write.");

    public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
        throw new InvalidOperationException("The dashboard must never write.");
}

internal sealed class RecordingAssetStore(bool fail = false) : IAssetStore
{
    public InMemoryAssetStore Inner { get; } = new();

    public List<AssetQuery> Queries { get; } = [];

    public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct) => Inner.GetAsync(path, ct);

    public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct)
    {
        Queries.Add(query);
        return fail ? throw new InvalidOperationException("secret-asset-detail") : Inner.ListAsync(query, ct);
    }

    public ValueTask<AssetInfo> SaveAsync(
        AssetPath path,
        Stream content,
        string contentType,
        AssetVersion? expectedVersion,
        CancellationToken ct
    ) => throw new InvalidOperationException("The dashboard must never write.");

    public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct) =>
        throw new InvalidOperationException("The dashboard must never write.");
}

/// <summary>The services the dashboard page needs, with a fixed UTC day and doubles that record every read.</summary>
internal sealed class DashboardHost : IDisposable
{
    public static readonly DateOnly Today = new(2031, 5, 30);

    public DashboardHost(bool persistent = true, bool failContent = false, bool failAssets = false)
    {
        Metrics = new RecordingMetricsStore();
        Content = new RecordingContentStore(failContent);
        Assets = new RecordingAssetStore(failAssets);
        Collector = new RuntimeMeterCollector("test.runtime", "test.hosting");
        Collector.Start();
        _ = Context
            .Services.AddLocalization()
            .AddSingleton<IMetricsStore>(Metrics)
            .AddSingleton<IContentStore>(Content)
            .AddSingleton<IAssetStore>(Assets)
            .AddSingleton<ISiteConfigurationProvider, FakeSiteConfigurationProvider>()
            .AddSingleton<TimeProvider>(
                new FakeTimeProvider(new DateTimeOffset(Today.ToDateTime(new TimeOnly(13, 14, 15)), TimeSpan.Zero))
            )
            .AddSingleton(new MetricsStorageState(persistent))
            .AddSingleton(Collector);
    }

    public BunitContext Context { get; } = new();

    public RecordingMetricsStore Metrics { get; }

    public RecordingContentStore Content { get; }

    public RecordingAssetStore Assets { get; }

    public RuntimeMeterCollector Collector { get; }

    public IRenderedComponent<DashboardPage> Render() => Context.Render<DashboardPage>();

    public void Dispose()
    {
        Collector.Dispose();
        Context.Dispose();
    }

    public static MetricsDay Day(
        int dayOfMonth,
        long searches = 0,
        long withoutResults = 0,
        params (string Key, long Views)[] views
    ) =>
        new(
            new DateOnly(2031, 5, dayOfMonth),
            views.ToDictionary(v => v.Key, v => v.Views, StringComparer.Ordinal),
            searches,
            withoutResults
        );
}
