namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Watching;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Content;

public class ContentRootWatcherRegistrationTests
{
    private static ServiceCollection Services(
        Action<FlatFileOptions>? configure,
        IEnumerable<KeyValuePair<string, string?>>? settings = null,
        string root = "."
    )
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(settings ?? []).Build()
        );
        _ = services.AddLogging();
        _ = services
            .AddForgeCms()
            .UseTempAuditDirectory()
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = root;
                configure?.Invoke(o);
            });
        return services;
    }

    // The watcher is registered through a typed factory (Func<IServiceProvider, ContentRootWatcher>),
    // so its implementation type is the factory's result type.
    private static bool HasWatcher(IServiceCollection services) =>
        services.Any(d =>
            d.ServiceType == typeof(IHostedService)
            && (
                d.ImplementationType == typeof(ContentRootWatcher)
                || d.ImplementationFactory is Func<IServiceProvider, ContentRootWatcher>
            )
        );

    [Test]
    public async Task Default_RegistersTheWatcher(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(HasWatcher(Services(null))).IsTrue();
    }

    [Test]
    public async Task WatchForChangesFalse_InCode_RegistersNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        _ = await Assert.That(HasWatcher(Services(o => o.WatchForChanges = false))).IsFalse();
    }

    [Test]
    public async Task WatchForChangesFalse_InConfiguration_RegistersNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var services = Services(null, [new("ForgeCms:WatchForChanges", "false")]);

        _ = await Assert.That(HasWatcher(services)).IsFalse();
    }

    [Test]
    public async Task UnrelatedHostedService_IsNotCountedAsTheWatcher(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var services = Services(o => o.WatchForChanges = false);
        _ = services.AddHostedService(_ => new UnrelatedHostedService());

        _ = await Assert.That(HasWatcher(services)).IsFalse();
    }

    [Test]
    public async Task RegisteredWatcher_StartsAndStopsOnTheDefaultMechanism(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var fixture = new FlatFileFixture();
        await using var provider = Services(null, root: fixture.Root).BuildServiceProvider();

        var watcher = provider.GetServices<IHostedService>().OfType<ContentRootWatcher>().Single();
        await watcher.StartAsync(ct);
        await watcher.StopAsync(ct);

        _ = await Assert.That(watcher).IsNotNull();
    }

    private sealed class UnrelatedHostedService : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
