namespace NetEvolve.ForgeCMS.Tests.Unit.Settings;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Settings;
using NetEvolve.ForgeCMS.StaticOnDemand;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.Pulse.Extensibility;

/// <summary>A settings change of another instance, replayed as <see cref="SiteConfigurationChanged"/> on this one.</summary>
public class RemoteSettingsChangeTests
{
    // Reads the settings at the moment the pages are cleared: a page rendered from then on must not see the old values.
    private sealed class ProbeCache : HybridCache
    {
        public Func<CancellationToken, ValueTask>? OnRemove { get; set; }

        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key,
            TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => factory(state, cancellationToken);

        public override ValueTask SetAsync<T>(
            string key,
            T value,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => ValueTask.CompletedTask;

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) =>
            OnRemove?.Invoke(cancellationToken) ?? ValueTask.CompletedTask;
    }

    private static ServiceProvider Instance(Action<IServiceCollection> configure)
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddSingleton<ISiteConfigurationProvider>(new FakeSiteConfigurationProvider());
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = builder.AddSiteSettings<SampleSettings>("sample");
        configure(services);
        return services.BuildServiceProvider();
    }

    [Test]
    [Arguments("ForgeCacheInvalidator")]
    [Arguments("StaticPageInvalidator")]
    public async Task ReplayedChange_ClearsPages_OnlyWithNewSettingsVisible(string handlerName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = Directory.CreateTempSubdirectory("forgecms-remote-settings-");
        try
        {
            var probe = new ProbeCache();
            await using var writer = Instance(_ => { });
            await using var reader = Instance(s =>
            {
                _ = s.AddSingleton(writer.GetRequiredService<ISiteSettingsStore>());
                _ = s.AddSingleton<HybridCache>(probe);
                // Frozen, so that the time to live cannot expire and hide a missing invalidation.
                _ = s.AddSingleton<TimeProvider>(new FakeTimeProvider());
            });
            reader.GetRequiredService<StaticPageStore>().Initialize(directory.FullName);
            var settings = reader.GetRequiredService<ISiteSettings<SampleSettings>>();
            _ = await Assert.That((await settings.GetAsync(ct)).Count).IsEqualTo(3);
            var saved = await writer
                .GetRequiredService<ISiteSettings>()
                .SaveAsync("sample", new Dictionary<string, string?> { ["Title"] = "Site", ["Count"] = "4" }, ct);
            _ = await Assert.That(saved.IsValid).IsTrue();
            var seen = new List<int>();
            probe.OnRemove = async token => seen.Add((await settings.GetAsync(token)).Count);
            var handler = reader
                .GetServices<IEventHandler<SiteConfigurationChanged>>()
                .Single(h => h.GetType().Name == handlerName);

            await handler.HandleAsync(
                new SiteConfigurationChanged { Kind = ChangeKind.Updated, IsReplayed = true },
                ct
            );

            _ = await Assert.That(seen).IsNotEmpty();
            _ = await Assert.That(seen.Distinct()).IsEquivalentTo([4]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
