namespace NetEvolve.ForgeCMS.Tests.Integration.Export;

using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Routing;

/// <summary>Wraps an index; <see cref="BeforeAddress"/> and <see cref="BeforeResolve"/> may throw.</summary>
internal sealed class WrappedIndex(IContentRouteIndex inner) : IContentRouteIndex
{
    internal Action<ContentPath>? BeforeAddress { get; set; }

    internal Action<string>? BeforeResolve { get; set; }

    public ValueTask<RouteResolution> ResolveAsync(string requestPath, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        BeforeResolve?.Invoke(requestPath);
        return inner.ResolveAsync(requestPath, ct);
    }

    public ValueTask<ContentAddress?> GetAddressAsync(ContentPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        BeforeAddress?.Invoke(path);
        return inner.GetAddressAsync(path, ct);
    }

    public ValueTask<string?> GetOverviewAddressAsync(string collection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return inner.GetOverviewAddressAsync(collection, ct);
    }
}
