namespace NetEvolve.ForgeCMS.Tests.Unit.Plugins.Dashboard;

using System.Diagnostics.Metrics;
using System.Globalization;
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

/// <summary>The services the dashboard page needs, with a fixed UTC day and doubles that record every read.</summary>
internal sealed class DashboardHost : IDisposable
{
    public static readonly DateOnly Today = new(2031, 5, 30);

    private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _previousUiCulture = CultureInfo.CurrentUICulture;

    // language: the page language ("en" or "de"), pinned as culture so the tests do not depend on the LANG of the machine.
    public DashboardHost(
        bool persistent = true,
        bool failContent = false,
        bool failAssets = false,
        string language = "en"
    )
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(language);
        Metrics = new RecordingMetricsStore();
        Content = new RecordingContentStore(failContent);
        Assets = new RecordingAssetStore(failAssets);
        Runtime = new Meter("test.runtime." + Guid.NewGuid());
        Hosting = new Meter("test.hosting." + Guid.NewGuid());
        Collector = new RuntimeMeterCollector(Runtime.Name, Hosting.Name);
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

    /// <summary>The meters the collector listens to; instruments added before <see cref="Render"/> are collected.</summary>
    public Meter Runtime { get; }

    public Meter Hosting { get; }

    /// <summary>Publishes fixed technical figures through the test meters.</summary>
    public void FeedTechnicalFigures()
    {
        _ = Runtime.CreateObservableUpDownCounter("dotnet.process.memory.working_set", () => 268435456L + 524288L);
        _ = Runtime.CreateObservableCounter("dotnet.gc.heap.total_allocated", () => 3221225472L);
        _ = Runtime.CreateObservableCounter("dotnet.gc.collections", () =>
            new[]
            {
                new Measurement<long>(1234, new KeyValuePair<string, object?>("gc.heap.generation", "gen0")),
                new Measurement<long>(56, new KeyValuePair<string, object?>("gc.heap.generation", "gen1")),
                new Measurement<long>(7, new KeyValuePair<string, object?>("gc.heap.generation", "gen2")),
            }
        );
        _ = Runtime.CreateObservableUpDownCounter("dotnet.thread_pool.thread.count", () => 12L);
        _ = Runtime.CreateObservableUpDownCounter("dotnet.thread_pool.queue.length", () => 0L);
        var duration = Hosting.CreateHistogram<double>("http.server.request.duration", "s");
        duration.Record(0.0125);
        duration.Record(0.0375);
    }

    public IRenderedComponent<DashboardPage> Render() => Context.Render<DashboardPage>();

    public void Dispose()
    {
        Collector.Dispose();
        Runtime.Dispose();
        Hosting.Dispose();
        Context.Dispose();
        CultureInfo.CurrentCulture = _previousCulture;
        CultureInfo.CurrentUICulture = _previousUiCulture;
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
