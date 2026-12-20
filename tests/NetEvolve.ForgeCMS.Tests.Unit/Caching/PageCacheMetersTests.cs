namespace NetEvolve.ForgeCMS.Tests.Unit.Caching;

using System.Diagnostics.Metrics;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Tests.Contracts.Metrics;

public sealed class PageCacheMetersTests : IDisposable
{
    private static readonly SiteConfiguration Site = new("Synthetic", new Uri("https://example.test/"), []);
    private static readonly SearchTarget Form = new(null, null, string.Empty);

    private sealed class Environment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";

        public string ApplicationName { get; set; } = "Test";

        public string ContentRootPath { get; set; } = "/";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class BrokenCache : HybridCache
    {
        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key,
            TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("The cache backend is down.");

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
            ValueTask.CompletedTask;
    }

    private readonly ServiceProvider _provider;
    private readonly ForgeCmsMeters _meters;

    public PageCacheMetersTests()
    {
        var services = new ServiceCollection().AddMetrics().AddLogging().AddSingleton<ForgeCmsMeters>();
        _ = services.AddHybridCache();
        _provider = services.BuildServiceProvider();
        _meters = _provider.GetRequiredService<ForgeCmsMeters>();
    }

    public void Dispose()
    {
        _meters.Dispose();
        _provider.Dispose();
    }

    private MeterCollector Listen(bool throwing = false) =>
        new(_provider.GetRequiredService<IMeterFactory>(), throwing);

    private PageCache Cache(HybridCache? cache = null, TimeSpan? duration = null) =>
        new(
            cache ?? _provider.GetRequiredService<HybridCache>(),
            Options.Create(new ForgeCmsOptions { PageCacheDuration = duration }),
            new Environment(),
            NullLogger<PageCache>.Instance,
            _meters
        );

    private static string[] Results(MeterCollector collector) =>
        [.. collector.Of("forgecms.page.cache.requests").Select(m => (string)m.Tags["result"]!)];

    [Test]
    public async Task FirstRequestIsAMiss_TheNextOneAHit(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        var cache = Cache();
        var runs = 0;
        ValueTask<byte[]> Render(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return new([(byte)Interlocked.Increment(ref runs)]);
        }

        _ = await cache.GetOrRenderAsync(Form, Site, Render, ct);
        _ = await cache.GetOrRenderAsync(Form, Site, Render, ct);

        _ = await Assert.That(runs).IsEqualTo(1);
        _ = await Assert.That(Results(collector)).IsEquivalentTo(["miss", "hit"]);
    }

    [Test]
    public async Task ConcurrentRequestsForOneKey_CountOneMissAndTheRestAsHits(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        var cache = Cache();
        using var gate = new SemaphoreSlim(0);
        async ValueTask<byte[]> Render(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            await gate.WaitAsync(token);
            return [1];
        }

        var calls = Enumerable
            .Range(0, 5)
            .Select(_ => cache.GetOrRenderAsync(Form, Site, Render, ct).AsTask())
            .ToArray();
        await Task.Delay(200, ct);
        _ = gate.Release(5);
        _ = await Task.WhenAll(calls);

        var results = Results(collector);
        _ = await Assert.That(results.Count(r => r == "miss")).IsEqualTo(1);
        _ = await Assert.That(results.Count(r => r == "hit")).IsEqualTo(4);
    }

    [Test]
    public async Task NoKey_OrADurationOfZero_IsABypass(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();

        _ = await Cache().GetOrRenderAsync(new NotFoundTarget("/x"), Site, _ => new([1]), ct);
        _ = await Cache(duration: TimeSpan.Zero).GetOrRenderAsync(Form, Site, _ => new([1]), ct);

        _ = await Assert.That(Results(collector)).IsEquivalentTo(["bypass", "bypass"]);
    }

    [Test]
    public async Task AFailingCache_RendersWithoutIt_AndCountsAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();

        var bytes = await Cache(new BrokenCache()).GetOrRenderAsync(Form, Site, _ => new([7]), ct);

        _ = await Assert.That(bytes).IsEquivalentTo(new byte[] { 7 });
        _ = await Assert.That(Results(collector)).IsEquivalentTo(["error"]);
    }

    [Test]
    public async Task AFailingRender_IsPassedOnUnchanged_AndNotCountedAsACacheError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen();
        var original = new InvalidOperationException("synthetic render failure");

        var thrown = await Assert
            .That(async () => await Cache().GetOrRenderAsync(Form, Site, _ => throw original, ct))
            .Throws<InvalidOperationException>();

        _ = await Assert.That(thrown).IsSameReferenceAs(original);
        _ = await Assert.That(Results(collector).Contains("error")).IsFalse();
    }

    [Test]
    public async Task AThrowingListener_ChangesNeitherTheBytesNorTheFlow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var collector = Listen(throwing: true);
        var cache = Cache();

        var first = await cache.GetOrRenderAsync(Form, Site, _ => new([5]), ct);
        var second = await cache.GetOrRenderAsync(Form, Site, _ => new([6]), ct);

        _ = await Assert.That(first).IsEquivalentTo(new byte[] { 5 });
        _ = await Assert.That(second).IsEquivalentTo(new byte[] { 5 });
    }
}
