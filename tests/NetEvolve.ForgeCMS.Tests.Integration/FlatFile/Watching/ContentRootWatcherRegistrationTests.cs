namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.FlatFile.Watching;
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
            .AddFlatFileStore(o =>
            {
                o.ContentRoot = root;
                configure?.Invoke(o);
            });
        return services;
    }

    private static bool HasWatcher(IServiceCollection services) =>
        services.Any(d => d.ServiceType == typeof(IHostedService));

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
}
