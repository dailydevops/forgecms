namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Contracts.Metrics;

/// <summary>Runs the <see cref="IMetricsStore"/> contract against the in-memory store of the core package.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryMetricsStoreTests : MetricsStoreContractTests
{
    /// <inheritdoc/>
    protected override IMetricsStore CreateStore() => new InMemoryMetricsStore();

    [Test]
    public async Task Add_BeyondMaxDays_DropsTheOldestDays()
    {
        var store = new InMemoryMetricsStore();
        var start = new DateOnly(2030, 1, 1);
        for (var i = 0; i <= MetricsLimits.MaxDays; i++)
        {
            await store.AddAsync(new MetricsBatch(start.AddDays(i), new Dictionary<string, long>(), 1, 0), default);
        }

        var report = await store.ReadAsync(new MetricsQuery(start, start.AddDays(MetricsLimits.MaxDays - 1)), default);

        _ = await Assert.That(report.Days.Count).IsEqualTo(MetricsLimits.MaxDays - 1);
        _ = await Assert.That(report.Days[0].Day).IsEqualTo(start.AddDays(1));
    }

    [Test]
    public async Task AddForgeMetrics_RegistersTheInMemoryStoreAsDefault()
    {
        var services = new ServiceCollection().AddForgeMetrics();
        await using var provider = services.BuildServiceProvider();

        var store = provider.GetRequiredService<IMetricsStore>();

        _ = await Assert.That(store).IsTypeOf<InMemoryMetricsStore>();
        _ = await Assert.That(provider.GetRequiredService<IMetricsStore>()).IsSameReferenceAs(store);
    }

    [Test]
    public async Task AddForgeMetrics_HostStoreWins_BeforeOrAfter()
    {
        var host = new InMemoryMetricsStore();
        await using var before = new ServiceCollection()
            .AddSingleton<IMetricsStore>(host)
            .AddForgeMetrics()
            .BuildServiceProvider();
        await using var after = new ServiceCollection()
            .AddForgeMetrics()
            .AddSingleton<IMetricsStore>(host)
            .BuildServiceProvider();

        _ = await Assert.That(before.GetRequiredService<IMetricsStore>()).IsSameReferenceAs(host);
        _ = await Assert.That(after.GetRequiredService<IMetricsStore>()).IsSameReferenceAs(host);
    }

    [Test]
    public async Task AddForgeCms_RegistersAMetricsStore()
    {
        await using var provider = new ServiceCollection().AddLogging().AddForgeCms().Services.BuildServiceProvider();

        _ = await Assert.That(provider.GetService<IMetricsStore>()).IsNotNull();
    }
}
