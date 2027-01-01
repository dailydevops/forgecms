namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Abstractions.Storage;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Diagnostics;
using NetEvolve.ForgeCMS.Export;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;

public sealed class MetricsServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);

    private readonly TempDirectory _work = new();

    public void Dispose() => _work.Dispose();

    private string ContentRoot => Path.Combine(_work.Path, "app");

    private sealed class FakeEnvironment(string contentRoot) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class FixedProvider(params string[] directories) : IProtectedDirectoryProvider
    {
        public IReadOnlyCollection<string> GetProtectedDirectories() => directories;
    }

    private ServiceProvider NewProvider(ForgeCmsOptions options, params IProtectedDirectoryProvider[] others)
    {
        _ = Directory.CreateDirectory(ContentRoot);
        var services = new ServiceCollection();
        _ = services
            .AddSingleton<IHostEnvironment>(new FakeEnvironment(ContentRoot))
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton(Options.Create(options));
        foreach (var other in others)
        {
            _ = services.AddSingleton(other);
        }

        return services.BuildServiceProvider();
    }

    private (MetricsService Service, IMetricsStore Store, PageViewRecorder Recorder, FakeTimeProvider Time) NewService(
        string? directory,
        Action<ForgeCmsOptions>? configure = null,
        params IProtectedDirectoryProvider[] others
    )
    {
        var options = new ForgeCmsOptions();
        options.Metrics.DataDirectory = directory;
        configure?.Invoke(options);
        var time = new FakeTimeProvider(Now);
        IMetricsStore store = string.IsNullOrWhiteSpace(directory)
            ? new InMemoryMetricsStore()
            : new FileMetricsStore(Options.Create(options), time, NullLogger<FileMetricsStore>.Instance);
        var recorder = new PageViewRecorder(store, time, NullLogger<PageViewRecorder>.Instance);
        var service = new MetricsService(Options.Create(options), store, recorder, time, NewProvider(options, others));
        return (service, store, recorder, time);
    }

    private static string NewOutside() =>
        Path.Combine(Path.GetTempPath(), "forgecms-metrics-outside-" + Guid.NewGuid().ToString("N"));

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(121)]
    public async Task Start_WithAnInvalidRetention_Fails_WithOrWithoutADirectory(int months, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var without = NewService(null, o => o.Metrics.RetentionMonths = months).Service;
        var with = NewService(Path.Combine(NewOutside(), "m"), o => o.Metrics.RetentionMonths = months).Service;

        _ = await Assert.That(async () => await without.StartAsync(default)).Throws<InvalidOperationException>();
        _ = await Assert.That(async () => await with.StartAsync(default)).Throws<InvalidOperationException>();
    }

    [Test]
    [Arguments(null)]
    [Arguments(1)]
    [Arguments(120)]
    public async Task Start_WithAValidRetention_Passes(int? months, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var service = NewService(null, o => o.Metrics.RetentionMonths = months).Service;

        await service.StartAsync(default);
        await service.StopAsync(default);
    }

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("  ")]
    public async Task Start_WithoutADirectory_UsesTheInMemoryStoreAndCreatesNothing(
        string? directory,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var (service, store, _, _) = NewService(directory);

        await service.StartAsync(default);
        await service.StopAsync(default);

        _ = await Assert.That(store).IsTypeOf<InMemoryMetricsStore>();
    }

    [Test]
    public async Task Start_WithAFreshDirectory_CreatesItAndPassesTheCheck(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = Path.Combine(NewOutside(), "metrics");
        try
        {
            var service = NewService(directory).Service;

            await service.StartAsync(default);
            await service.StopAsync(default);

            _ = await Assert.That(Directory.Exists(directory)).IsTrue();
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(directory)!, true);
        }
    }

    [Test]
    public async Task Start_InsideTheContentRoot_ContainingIt_OrInTheWebRoot_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        foreach (
            var directory in new[]
            {
                Path.Combine(ContentRoot, "metrics"),
                _work.Path,
                Path.Combine(ContentRoot, "wwwroot", "metrics"),
            }
        )
        {
            var service = NewService(directory).Service;

            _ = await Assert.That(async () => await service.StartAsync(default)).Throws<ArgumentException>();
        }
    }

    [Test]
    public async Task Start_InsideTheStaticOnDemandDirectory_OrAStoreDirectory_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var cache = NewOutside();
        var store = NewOutside();
        var inCache = NewService(Path.Combine(cache, "m"), o => o.StaticOnDemand.Directory = cache).Service;
        var inStore = NewService(Path.Combine(store, "m"), null, new FixedProvider(store)).Service;

        _ = await Assert.That(async () => await inCache.StartAsync(default)).Throws<ArgumentException>();
        _ = await Assert.That(async () => await inStore.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_InsideOrAboveTheAuditDirectory_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var audit = Path.Combine(NewOutside(), "audit");
        var inside = NewService(Path.Combine(audit, "m"), o => o.Audit.DataDirectory = audit).Service;
        var same = NewService(audit, o => o.Audit.DataDirectory = audit).Service;
        var above = NewService(Path.GetDirectoryName(audit), o => o.Audit.DataDirectory = audit).Service;

        _ = await Assert.That(async () => await inside.StartAsync(default)).Throws<ArgumentException>();
        _ = await Assert.That(async () => await same.StartAsync(default)).Throws<ArgumentException>();
        _ = await Assert.That(async () => await above.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_ThroughASymbolicLink_Fails(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var real = Directory.CreateDirectory(Path.Combine(_work.Path, "real")).FullName;
        var link = Path.Combine(_work.Path, "link");
        _ = Directory.CreateSymbolicLink(link, real);
        var service = NewService(Path.Combine(link, "m")).Service;

        _ = await Assert.That(async () => await service.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task OtherTargets_InsideAboveOrEqualToTheMetricsDirectory_AreRefusedByTheSharedCheck(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var metrics = Path.Combine(NewOutside(), "metrics");
        var options = new ForgeCmsOptions();
        options.Metrics.DataDirectory = metrics;
        var provider = NewProvider(options, new FixedProvider());

        foreach (var target in new[] { Path.Combine(metrics, "site"), metrics, Path.GetDirectoryName(metrics)! })
        {
            _ = await Assert
                .That(() =>
                    OutputDirectoryGuard.Validate(
                        target,
                        "output directory",
                        "The export",
                        provider.GetRequiredService<IConfiguration>(),
                        provider.GetRequiredService<IHostEnvironment>(),
                        provider,
                        "directory"
                    )
                )
                .Throws<ArgumentException>();
        }
    }

    [Test]
    public async Task AuditDirectory_InsideTheMetricsDirectory_IsRefused(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var metrics = Path.Combine(NewOutside(), "metrics");
        var options = new ForgeCmsOptions();
        options.Metrics.DataDirectory = metrics;
        options.Audit.DataDirectory = Path.Combine(metrics, "audit");
        var provider = NewProvider(options);
        var startup = new AuditStartup(
            Options.Create(options),
            new FileAuditStore(Options.Create(options), TimeProvider.System, NullLogger<FileAuditStore>.Instance),
            provider
        );

        _ = await Assert.That(async () => await startup.StartAsync(default)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Stop_FlushesThePendingViews_ToTheFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = Path.Combine(NewOutside(), "metrics");
        try
        {
            var (service, _, recorder, _) = NewService(directory);
            await service.StartAsync(default);
            recorder.Record("/a");

            await service.StopAsync(default);

            var text = await File.ReadAllTextAsync(Path.Combine(directory, "metrics-2031-05.json"), ct);
            _ = await Assert.That(text).Contains("\"/a\":1");
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(directory)!, true);
        }
    }

    [Test]
    public async Task Timer_FlushesEverySixtySeconds(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (service, store, recorder, time) = NewService(null);
        await service.StartAsync(default);
        recorder.Record("/a");

        time.Advance(MetricsService.FlushInterval);
        var report = new MetricsReport([], false);
        for (var i = 0; i < 200 && report.Days.Count == 0; i++)
        {
            await Task.Delay(10, ct);
            report = await store.ReadAsync(
                new MetricsQuery(new DateOnly(2031, 5, 6), new DateOnly(2031, 5, 6)),
                default
            );
        }

        await service.StopAsync(default);
        _ = await Assert.That(report.Days.Single().PageViews["/a"]).IsEqualTo(1L);
    }

    [Test]
    public async Task AddForgeMetrics_WithADirectory_RegistersTheFileStore_AndTheStateFlag(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = Path.Combine(NewOutside(), "m");
        var services = new ServiceCollection().AddLogging();
        _ = services.Configure<ForgeCmsOptions>(o => o.Metrics.DataDirectory = directory).AddForgeMetrics();
        await using var provider = services.BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<IMetricsStore>()).IsTypeOf<FileMetricsStore>();
        _ = await Assert.That(provider.GetRequiredService<MetricsStorageState>().IsPersistent).IsTrue();
    }

    [Test]
    public async Task AddForgeMetrics_PassesTheRealSink_ADamagedFileAtStartIsInTheCollector(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = Path.Combine(NewOutside(), "m");
        _ = Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(
            Path.Combine(directory, "metrics-2031-04.json.damaged-20310401T000000000Z"),
            "x",
            ct
        );
        var services = new ServiceCollection().AddLogging().AddForgeDiagnostics();
        _ = services.Configure<ForgeCmsOptions>(o => o.Metrics.DataDirectory = directory).AddForgeMetrics();
        await using var provider = services.BuildServiceProvider();

        ((FileMetricsStore)provider.GetRequiredService<IMetricsStore>()).Initialize(directory);

        var entry = provider.GetRequiredService<ContentDiagnosticsCollector>().GetEntries().Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.MetricsFileDamaged);
        _ = await Assert.That(entry.SourcePath).IsEqualTo("metrics-2031-04.json");
    }

    [Test]
    public async Task AddForgeMetrics_WithoutADirectory_IsNotPersistent_AndAHostStoreWins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var host = new InMemoryMetricsStore();
        await using var none = new ServiceCollection().AddLogging().AddForgeMetrics().BuildServiceProvider();
        await using var hostWins = new ServiceCollection()
            .AddLogging()
            .Configure<ForgeCmsOptions>(o => o.Metrics.DataDirectory = Path.Combine(NewOutside(), "m"))
            .AddSingleton<IMetricsStore>(host)
            .AddForgeMetrics()
            .BuildServiceProvider();

        _ = await Assert.That(none.GetRequiredService<MetricsStorageState>().IsPersistent).IsFalse();
        _ = await Assert.That(hostWins.GetRequiredService<IMetricsStore>()).IsSameReferenceAs(host);
        _ = await Assert.That(hostWins.GetRequiredService<MetricsStorageState>().IsPersistent).IsFalse();
    }

    [Test]
    public async Task AddForgeMetrics_WithAStoreOfTheHost_IsPersistent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var provider = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IMetricsStore>(new HostStore())
            .AddForgeMetrics()
            .BuildServiceProvider();

        _ = await Assert.That(provider.GetRequiredService<MetricsStorageState>().IsPersistent).IsTrue();
    }

    private sealed class HostStore : IMetricsStore
    {
        public ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Test]
    public async Task Service_IsSynchronouslyDisposable_SoAContainerCanBeDisposedWithDispose(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(typeof(IDisposable).IsAssignableFrom(typeof(MetricsService))).IsTrue();
        _ = await Assert.That(typeof(IAsyncDisposable).IsAssignableFrom(typeof(MetricsService))).IsFalse();
    }
}
