namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

/// <summary>A <see cref="HybridCache"/> that fails on demand: page entries on read, tag removal on invalidation.</summary>
internal sealed class FaultyHybridCache(HybridCache inner) : HybridCache
{
    /// <summary>Creates a faulty cache around a fresh in-memory <see cref="HybridCache"/>.</summary>
    internal static FaultyHybridCache Create(bool failPages = false, bool failRemove = false)
    {
        var services = new ServiceCollection();
        _ = services.AddHybridCache();
        var inner = services.BuildServiceProvider().GetRequiredService<HybridCache>();
        return new FaultyHybridCache(inner) { FailPages = failPages, FailRemove = failRemove };
    }

    internal bool FailPages { get; set; }

    internal bool FailRemove { get; set; }

    public override ValueTask<T> GetOrCreateAsync<TState, T>(
        string key,
        TState state,
        Func<TState, CancellationToken, ValueTask<T>> factory,
        HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(key);
        return FailPages && key.StartsWith("forge:page:", StringComparison.Ordinal)
            ? throw new InvalidOperationException("The cache backend is down.")
            : inner.GetOrCreateAsync(key, state, factory, options, tags, cancellationToken);
    }

    public override ValueTask SetAsync<T>(
        string key,
        T value,
        HybridCacheEntryOptions? options = null,
        IEnumerable<string>? tags = null,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        return inner.SetAsync(key, value, options, tags, cancellationToken);
    }

    public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return inner.RemoveAsync(key, cancellationToken);
    }

    public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return FailRemove
            ? throw new InvalidOperationException("The cache backend is down.")
            : inner.RemoveByTagAsync(tag, cancellationToken);
    }
}
