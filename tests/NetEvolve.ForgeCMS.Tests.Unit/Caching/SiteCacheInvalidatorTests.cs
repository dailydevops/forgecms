namespace NetEvolve.ForgeCMS.Tests.Unit.Caching;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.StaticOnDemand;

public class SiteCacheInvalidatorTests
{
    private static readonly byte[] Html = [1, 2, 3];

    private sealed class RecordingCache(HybridCache inner, StaticPageStore store) : HybridCache
    {
        internal int Removes { get; private set; }

        internal bool Fail { get; set; }

        internal int StoreCountAtRemove { get; private set; } = -1;

        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key,
            TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => inner.GetOrCreateAsync(key, state, factory, options, tags, cancellationToken);

        public override ValueTask SetAsync<T>(
            string key,
            T value,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => inner.SetAsync(key, value, options, tags, cancellationToken);

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            inner.RemoveAsync(key, cancellationToken);

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Removes++;
            StoreCountAtRemove = store.Count;
            return Fail
                ? throw new InvalidOperationException("The cache backend is down.")
                : inner.RemoveByTagAsync(tag, cancellationToken);
        }
    }

    private sealed class ListLogger : ILogger<SiteCacheInvalidator>
    {
        internal List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            lock (Entries)
            {
                Entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }

    private sealed class Fixture : IDisposable
    {
        internal Fixture(bool activeStore = false)
        {
            Directory = System.IO.Directory.CreateTempSubdirectory("forgecms-sci-").FullName;
            Store = new StaticPageStore(
                Options.Create(new ForgeCmsOptions()),
                Microsoft.Extensions.Logging.Abstractions.NullLogger<StaticPageStore>.Instance
            );
            if (activeStore)
            {
                Store.Initialize(Path.Combine(Directory, "store"));
            }

            var services = new ServiceCollection();
            _ = services.AddHybridCache();
            Real = services.BuildServiceProvider().GetRequiredService<HybridCache>();
            Cache = new RecordingCache(Real, Store);
            Service = new SiteCacheInvalidator(Store, Cache, Time, Log);
        }

        internal string Directory { get; }

        internal StaticPageStore Store { get; }

        internal HybridCache Real { get; }

        internal RecordingCache Cache { get; }

        internal FakeTimeProvider Time { get; } = new();

        internal ListLogger Log { get; } = new();

        internal SiteCacheInvalidator Service { get; }

        internal int Renders { get; private set; }

        internal async Task<int> RenderAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _ = await Real.GetOrCreateAsync(
                "forge:page:x",
                this,
                static (f, _) =>
                {
                    f.Renders++;
                    return ValueTask.FromResult(1);
                },
                tags: [PageCacheKeys.All],
                cancellationToken: ct
            );
            return Renders;
        }

        public void Dispose()
        {
            Service.Dispose();
            System.IO.Directory.Delete(Directory, true);
        }
    }

    [Test]
    public async Task InvalidateAll_RendersTheCachedPageAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture();
        _ = await f.RenderAsync(ct);
        _ = await Assert.That(await f.RenderAsync(ct)).IsEqualTo(1);

        await f.Service.InvalidateAllAsync(ct);

        _ = await Assert.That(await f.RenderAsync(ct)).IsEqualTo(2);
    }

    [Test]
    public async Task InvalidateAll_DropsTheStaticFilesBeforeThePageCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture(activeStore: true);
        await f.Store.TryWriteAsync("c", "/about", Html, f.Store.Generation, ct);
        _ = await Assert.That(f.Store.Count).IsEqualTo(1);

        await f.Service.InvalidateAllAsync(ct);

        _ = await Assert.That(f.Store.Count).IsEqualTo(0);
        _ = await Assert.That(f.Cache.StoreCountAtRemove).IsEqualTo(0);
        _ = await Assert.That(await f.Store.TryReadAsync("c", "/about", ct)).IsNull();
    }

    [Test]
    public async Task InvalidateAll_InactiveStaticStore_StillClearsThePageCache(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture(activeStore: false);
        _ = await Assert.That(f.Store.IsActive).IsFalse();
        _ = await f.RenderAsync(ct);

        await f.Service.InvalidateAllAsync(ct);

        _ = await Assert.That(f.Cache.Removes).IsEqualTo(1);
        _ = await Assert.That(await f.RenderAsync(ct)).IsEqualTo(2);
    }

    [Test]
    public async Task InvalidateAll_Burst_CausesTwoClearsAndALaterCallClearsAtOnce(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture();

        for (var i = 0; i < 100; i++)
        {
            await f.Service.InvalidateAllAsync(ct);
        }

        _ = await Assert.That(f.Cache.Removes).IsEqualTo(1);

        f.Time.Advance(SiteCacheInvalidator.LockTime - TimeSpan.FromSeconds(1));
        _ = await Assert.That(f.Cache.Removes).IsEqualTo(1);

        f.Time.Advance(TimeSpan.FromSeconds(1));
        _ = await Assert.That(f.Cache.Removes).IsEqualTo(2);
        _ = await Assert
            .That(f.Log.Entries.Select(e => e.Message))
            .Contains(m => m.Contains("(99 merged calls)", StringComparison.Ordinal));

        // A quiet lock time after the delayed clear, then nothing more happens and a single call clears at once.
        f.Time.Advance(SiteCacheInvalidator.LockTime * 3);
        _ = await Assert.That(f.Cache.Removes).IsEqualTo(2);
        await f.Service.InvalidateAllAsync(ct);
        _ = await Assert.That(f.Cache.Removes).IsEqualTo(3);
    }

    [Test]
    public async Task InvalidateAll_CallInsideTheLockTimeAfterTheDelayedClear_IsMergedAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture();
        await f.Service.InvalidateAllAsync(ct);
        await f.Service.InvalidateAllAsync(ct);
        f.Time.Advance(SiteCacheInvalidator.LockTime);
        _ = await Assert.That(f.Cache.Removes).IsEqualTo(2);

        await f.Service.InvalidateAllAsync(ct);
        _ = await Assert.That(f.Cache.Removes).IsEqualTo(2);

        f.Time.Advance(SiteCacheInvalidator.LockTime);
        _ = await Assert.That(f.Cache.Removes).IsEqualTo(3);
    }

    [Test]
    public async Task InvalidateAll_Concurrent_CausesTwoClears(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture();

        await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => Task.Run(() => f.Service.InvalidateAllAsync(ct), ct)));
        f.Time.Advance(SiteCacheInvalidator.LockTime);

        _ = await Assert.That(f.Cache.Removes).IsEqualTo(2);
    }

    [Test]
    public async Task InvalidateAll_FailingCache_IsLoggedAndNotThrown(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture();
        f.Cache.Fail = true;

        await f.Service.InvalidateAllAsync(ct);
        await f.Service.InvalidateAllAsync(ct);
        f.Time.Advance(SiteCacheInvalidator.LockTime);

        _ = await Assert.That(f.Cache.Removes).IsEqualTo(2);
        _ = await Assert.That(f.Log.Entries.Count(e => e.Level == LogLevel.Error)).IsEqualTo(2);
    }

    [Test]
    public async Task InvalidateAll_CancelledToken_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await f.Service.InvalidateAllAsync(cts.Token))
            .Throws<OperationCanceledException>();

        _ = await Assert.That(f.Cache.Removes).IsEqualTo(0);
    }

    [Test]
    public async Task Dispose_WithADelayedClearPending_DropsItAndLaterCallsDoNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var f = new Fixture();
        await f.Service.InvalidateAllAsync(ct);
        await f.Service.InvalidateAllAsync(ct);

        f.Service.Dispose();
        f.Time.Advance(SiteCacheInvalidator.LockTime * 2);
        await f.Service.InvalidateAllAsync(ct);

        _ = await Assert.That(f.Cache.Removes).IsEqualTo(1);
    }
}
