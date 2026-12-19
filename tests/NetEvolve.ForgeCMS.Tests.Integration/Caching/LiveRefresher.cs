namespace NetEvolve.ForgeCMS.Tests.Integration.Caching;

using NetEvolve.ForgeCMS.Abstractions.Caching;

/// <summary>The background service of the plugin, reduced to its refresh step.</summary>
public sealed class LiveRefresher(LiveData data, ISiteCacheInvalidator invalidator)
{
    public Task RefreshAsync(string value, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        data.Value = value;
        return invalidator.InvalidateAllAsync(ct);
    }
}
