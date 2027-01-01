namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;

/// <summary>The core says clearly when <c>RetentionMonths</c> is set but a store of the host does not get it.</summary>
public sealed class RetentionWarningTests : IDisposable
{
    private readonly TempDirectory _work = new();
    private readonly ListLoggerProvider _logs = new();

    public void Dispose()
    {
        _logs.Dispose();
        _work.Dispose();
    }

    [Test]
    [Arguments(true, 3, 1)]
    [Arguments(true, null, 0)]
    [Arguments(false, 3, 0)]
    public async Task Audit_WarnsOnlyForAStoreOfTheHostWithRetention(
        bool foreign,
        int? months,
        int warnings,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var options = new ForgeCmsOptions();
        options.Audit.DataDirectory = Path.Combine(_work.Path, "audit");
        options.Audit.RetentionMonths = months;
        IAuditStore store = foreign ? new ForeignAuditStore() : new InMemoryAuditStore();

        await new AuditStartup(Options.Create(options), store, NewProvider(options)).StartAsync(ct);

        _ = await Assert.That(Warnings()).IsEqualTo(warnings);
    }

    [Test]
    [Arguments(true, 3, 1)]
    [Arguments(true, null, 0)]
    [Arguments(false, 3, 0)]
    public async Task Metrics_WarnsOnlyForAStoreOfTheHostWithRetention(
        bool foreign,
        int? months,
        int warnings,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var options = new ForgeCmsOptions();
        options.Metrics.RetentionMonths = months;
        IMetricsStore store = foreign ? new ForeignMetricsStore() : new InMemoryMetricsStore();
        using var recorder = new PageViewRecorder(store, TimeProvider.System, NullLogger<PageViewRecorder>.Instance);
        using var service = new MetricsService(
            Options.Create(options),
            store,
            recorder,
            TimeProvider.System,
            NewProvider(options)
        );

        await service.StartAsync(ct);

        _ = await Assert.That(Warnings()).IsEqualTo(warnings);
    }

    private int Warnings() =>
        _logs.Entries.Count(e =>
            e.Level == LogLevel.Warning && e.Message.Contains("RetentionMonths", StringComparison.Ordinal)
        );

    private ServiceProvider NewProvider(ForgeCmsOptions options) =>
        new ServiceCollection()
            .AddLogging(b => b.AddProvider(_logs))
            .AddSingleton<IHostEnvironment>(
                new FakeEnvironment
                {
                    ContentRootPath = Directory.CreateDirectory(Path.Combine(_work.Path, "app")).FullName,
                }
            )
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton(Options.Create(options))
            .BuildServiceProvider();

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class ForeignAuditStore : IAuditStore
    {
        public ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new AuditPage([], false));
    }

    private sealed class ForeignMetricsStore : IMetricsStore
    {
        public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new MetricsReport([], false));
    }
}
