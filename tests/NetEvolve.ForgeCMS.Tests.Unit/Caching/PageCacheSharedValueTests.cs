namespace NetEvolve.ForgeCMS.Tests.Unit.Caching;

using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Caching;
using NetEvolve.ForgeCMS.Rendering;

public sealed class PageCacheSharedValueTests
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

    private sealed class SecondLevel : IDistributedCache
    {
        private readonly ConcurrentDictionary<string, byte[]> _entries = new(StringComparer.Ordinal);

        // The second level is written in the background.
        public TaskCompletionSource Written { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public byte[]? Get(string key) => _entries.GetValueOrDefault(key);

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromResult(Get(key));

        public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
        {
            _entries[key] = value;
            _ = Written.TrySetResult();
        }

        public Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default
        )
        {
            token.ThrowIfCancellationRequested();
            Set(key, value, options);
            return Task.CompletedTask;
        }

        public void Refresh(string key) { }

        public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

        public void Remove(string key) => _ = _entries.TryRemove(key, out _);

        public Task RemoveAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Remove(key);
            return Task.CompletedTask;
        }
    }

    // The registration of the core, so the cache is wired as in a site.
    private static ServiceProvider Host(IDistributedCache? secondLevel = null)
    {
        var services = new ServiceCollection().AddLogging();
        _ = services.AddSingleton<IHostEnvironment>(new Environment());
        _ = services.AddOptions<ForgeCmsOptions>();
        if (secondLevel is not null)
        {
            _ = services.AddSingleton(secondLevel);
        }

        _ = services.AddHybridCache();
        _ = services.AddForgeCaching();
        return services.BuildServiceProvider();
    }

    [Test]
    [Arguments(16)]
    [Arguments(2 * 1024 * 1024)]
    public async Task Hits_ShareTheCachedBytesWithoutACopy(int length, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = Host();
        var cache = provider.GetRequiredService<PageCache>();
        var renders = 0;
        ValueTask<byte[]> Render(CancellationToken renderCt)
        {
            renderCt.ThrowIfCancellationRequested();
            renders++;
            return new(new byte[length]);
        }

        _ = await cache.GetOrRenderAsync(Form, Site, Render, ct);
        var first = await cache.GetOrRenderAsync(Form, Site, Render, ct);
        var second = await cache.GetOrRenderAsync(Form, Site, Render, ct);

        _ = await Assert.That(renders).IsEqualTo(1);
        _ = await Assert.That(first.Length).IsEqualTo(length);
        // Equal memory means the same array, offset and length.
        _ = await Assert.That(first.Equals(second)).IsTrue();
    }

    [Test]
    public async Task RendererReusingItsBuffer_DoesNotChangeTheCachedPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = Host();
        var cache = provider.GetRequiredService<PageCache>();
        byte[] buffer = [1, 2, 3];

        _ = await cache.GetOrRenderAsync(Form, Site, _ => new(buffer), ct);
        buffer[0] = 9;
        var hit = await cache.GetOrRenderAsync(Form, Site, _ => new(buffer), ct);

        _ = await Assert.That(hit.ToArray()).IsEquivalentTo(new byte[] { 1, 2, 3 });
    }

    [Test]
    public async Task SecondLevel_ServesThePageToAnotherHostWithoutRendering(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var secondLevel = new SecondLevel();
        using var writer = Host(secondLevel);
        using var reader = Host(secondLevel);
        byte[] page = [1, 2, 3];

        _ = await writer.GetRequiredService<PageCache>().GetOrRenderAsync(Form, Site, _ => new(page), ct);
        await secondLevel.Written.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        var read = await reader
            .GetRequiredService<PageCache>()
            .GetOrRenderAsync(Form, Site, _ => throw new InvalidOperationException("must not render"), ct);

        _ = await Assert.That(read.ToArray()).IsEquivalentTo(page);
    }
}
